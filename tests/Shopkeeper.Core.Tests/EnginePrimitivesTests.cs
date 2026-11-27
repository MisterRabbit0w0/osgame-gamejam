using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class EnginePrimitivesTests
{
    private static string LocateDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "items.json")))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository data/ directory.");
    }

    private static GameDataRepository LoadRepo() =>
        GameDataRepository.LoadFromDirectory(LocateDataDir());

    private static void MarkCompleted(StoryState story, string eventId, int day)
    {
        story.CompletedVisitDay[eventId] = day;
        story.EventRecords[eventId] = new StoryEventRecord
        {
            EventId = eventId,
            CompletedDay = day,
            LastTriggeredDay = day,
            IsCompleted = true,
            TriggerCount = 1
        };
    }

    [Fact]
    public void PortraitRules_AppendsOwnerNeutralBeforeFallbackAndRejectsLegacyExpressions()
    {
        Assert.True(DialoguePortraitRules.IsAllowedExpression("serious"));
        Assert.True(DialoguePortraitRules.IsAllowedExpression("surprised"));
        Assert.True(DialoguePortraitRules.IsAllowedExpression("neutral"));
        Assert.True(DialoguePortraitRules.IsAllowedExpression("somber"));

        Assert.False(DialoguePortraitRules.IsAllowedExpression("glad"));
        Assert.False(DialoguePortraitRules.IsAllowedExpression("hesitate"));
        Assert.False(DialoguePortraitRules.IsAllowedExpression("ldle"));
        Assert.False(DialoguePortraitRules.IsAllowedExpression("sad"));

        // Non-neutral expression must try primary owner's `_neutral` before falling back to another character.
        var candidates = DialoguePortraitRules.GetCandidatePortraitKeys("t4", "somber", "t3");
        Assert.Equal(
            new[] { "t4_somber", "t4", "t4_neutral", "t3_somber", "t3", "t3_neutral" },
            candidates);

        // Neutral expression deduplicates cleanly.
        var neutralCandidates = DialoguePortraitRules.GetCandidatePortraitKeys("t4", "neutral", "t3");
        Assert.Equal(
            new[] { "t4_neutral", "t4", "t3_neutral", "t3" },
            neutralCandidates);
    }

    [Fact]
    public void AtClosing_SchedulesAfterLastCustomer_ExcludesCustomersServed_AndResumesAfterSaveReload()
    {
        var repo = LoadRepo();
        repo.Dialogues["test_closing_dlg"] = new DialogueGraphDef
        {
            Id = "test_closing_dlg",
            EntryNodeId = "n1",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["n1"] = new()
                {
                    Id = "n1",
                    Speaker = "王婶",
                    PortraitKey = "town_aunt",
                    Text = "打烊前顺道递张条子。",
                    NextNodeId = "n2"
                },
                ["n2"] = new()
                {
                    Id = "n2",
                    Speaker = "阿林",
                    PortraitKey = "town_aunt",
                    Text = "多谢王婶。",
                    OnEnterActions = new List<DialogueActionDef>
                    {
                        new() { Type = DialogueActionType.SetFlag, Target = "test_closing_done", Amount = 1 }
                    }
                }
            }
        };
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_closing_evt",
            StoryArcId = "main",
            CustomerId = "town_aunt_wang",
            DialogueId = "test_closing_dlg",
            AtClosing = true,
            Priority = 100,
            Time = new StoryTimeTriggerDef { Day = 1, Repeatable = false },
            Lock = new StoryPrerequisiteLockDef { ForbiddenFlags = new() { "test_closing_done" } }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.OpenShopForToday();

        // Must NOT appear in daytime queue.
        Assert.DoesNotContain(session.State.TodayQueue, v => v.ScheduledEventId == "test_closing_evt");
        int daytimeCount = session.State.TodayQueue.Count;

        // Serve all daytime customers.
        for (int i = 0; i < daytimeCount; i++)
        {
            var visit = session.State.CurrentVisit!;
            if (visit.Kind == VisitKind.StoryDialogue)
            {
                while (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit == visit)
                {
                    if (session.ActiveDialogue!.Choices.Count > 0)
                        session.SelectDialogueChoice(session.ActiveDialogue.Choices.Count - 1);
                    else
                        session.AdvanceDialogue();
                }
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }

        // Now inside AtClosing scene (still CustomerServe, VisitId d1_closing, CustomersServed == daytimeCount).
        Assert.Equal(GamePhase.CustomerServe, session.State.Phase);
        Assert.Equal("d1_closing", session.State.CurrentVisit?.VisitId);
        Assert.Equal("test_closing_evt", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("n1", session.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal(daytimeCount, session.State.TodayLedger.CustomersServed);

        // Save mid-closing and reload into a fresh session.
        var json = SaveManager.Serialize(session.State);
        var reloaded = SaveManager.Deserialize(json);
        Assert.NotNull(reloaded);
        var restoredSession = new GameSession(repo);
        restoredSession.LoadState(reloaded!);

        Assert.Equal(GamePhase.CustomerServe, restoredSession.State.Phase);
        Assert.Equal("d1_closing", restoredSession.State.CurrentVisit?.VisitId);
        Assert.Equal("n1", restoredSession.ActiveDialogue?.CurrentNode.Id);

        // Complete closing dialogue -> enters ClosingSettlement without incrementing CustomersServed.
        restoredSession.AdvanceDialogue();
        Assert.Equal("n2", restoredSession.ActiveDialogue?.CurrentNode.Id);
        restoredSession.AdvanceDialogue();

        Assert.Equal(GamePhase.ClosingSettlement, restoredSession.State.Phase);
        Assert.True(restoredSession.State.Story.HasFlag("test_closing_done"));
        Assert.Equal(daytimeCount, restoredSession.State.TodayLedger.CustomersServed);
    }

    [Fact]
    public void DaysAfterEvent_MatchesExactDayOnly_AndIsProtectedByIsLastChanceToday()
    {
        var repo = LoadRepo();
        repo.Dialogues["test_exact_dlg"] = new DialogueGraphDef
        {
            Id = "test_exact_dlg",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new() { Id = "start", Speaker = "张叔", PortraitKey = "town_uncle", Text = "正好隔一天来。" }
            }
        };

        var parentEvt = new ScheduledStoryVisitDef
        {
            Id = "test_exact_parent",
            StoryArcId = "main",
            CustomerId = "town_aunt_wang",
            DialogueId = "test_exact_dlg",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 5, Repeatable = false }
        };
        var exactEvt = new ScheduledStoryVisitDef
        {
            Id = "test_exact_child",
            StoryArcId = "main",
            CustomerId = "town_uncle_zhang",
            DialogueId = "test_exact_dlg",
            Priority = 60, // Low priority, not explicitly urgent or slot-pinned
            Urgent = false,
            Time = new StoryTimeTriggerDef
            {
                MinDay = 1,
                MaxDay = 20,
                Repeatable = false,
                DaysAfterEvent = new Dictionary<string, int>(StringComparer.Ordinal) { ["test_exact_parent"] = 2 }
            }
        };
        repo.ScheduledVisits.Add(parentEvt);
        repo.ScheduledVisits.Add(exactEvt);

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);

        // IsLastChanceToday must return true when DaysAfterEvent is set, making it urgent under maxStoryPerDay crowding.
        Assert.True(StoryProcessor.IsLastChanceToday(exactEvt.GetEffectiveTimeTrigger(), exactEvt.GetEffectiveLock(), currentDay: 5, repo));
        Assert.True(story.IsEventUrgent(exactEvt, exactEvt.GetEffectiveTimeTrigger(), exactEvt.GetEffectiveLock(), currentDay: 5, repo));

        var state = new GameState { Day = 4 };
        MarkCompleted(state.Story, "test_exact_parent", 3);

        // Day 4 (3 + 1 != 3 + 2): ineligible
        Assert.DoesNotContain(story.PlanDailyStoryVisits(state, repo, quota: 6), p => p.Event.Id == "test_exact_child");

        // Day 5 (3 + 2 == 5): eligible AND survives even when 2 higher-priority urgent visits fill maxStoryPerDay=2
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_filler_urgent_1",
            StoryArcId = "main",
            CustomerId = "customer_oldman",
            DialogueId = "test_exact_dlg",
            Priority = 110,
            Urgent = true,
            Time = new StoryTimeTriggerDef { Day = 5, Repeatable = false }
        });
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_filler_urgent_2",
            StoryArcId = "main",
            CustomerId = "customer_reader_chen",
            DialogueId = "test_exact_dlg",
            Priority = 105,
            Urgent = true,
            Time = new StoryTimeTriggerDef { Day = 5, Repeatable = false }
        });

        state.Day = 5;
        var day5Planned = story.PlanDailyStoryVisits(state, repo, quota: 6);
        Assert.Contains(day5Planned, p => p.Event.Id == "test_exact_child");

        // Day 6 (3 + 3 != 3 + 2): ineligible
        state.Day = 6;
        Assert.DoesNotContain(story.PlanDailyStoryVisits(state, repo, quota: 6), p => p.Event.Id == "test_exact_child");

        // Validator catches temporally impossible DaysAfterEvent (parent maxDay=5 + delay=2 = 7 < minDay=10).
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_impossible_exact",
            StoryArcId = "main",
            CustomerId = "town_uncle_zhang",
            DialogueId = "test_exact_dlg",
            Time = new StoryTimeTriggerDef
            {
                MinDay = 10,
                MaxDay = 12,
                DaysAfterEvent = new Dictionary<string, int>(StringComparer.Ordinal) { ["test_exact_parent"] = 2 }
            }
        });
        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("test_impossible_exact") && e.Contains("temporally impossible"));
    }

    [Fact]
    public void StartCommission_DialogueAction_GatesCashAndInputs_Executes_AndDrainsPendingDeliveries()
    {
        var repo = LoadRepo();
        // comm_cloth_shoes: inputs = 1x cloth_bundle (2x1), fee = 14, unlockedByDefault = true
        repo.Dialogues["test_comm_dlg"] = new DialogueGraphDef
        {
            Id = "test_comm_dlg",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "王婶",
                    PortraitKey = "town_aunt",
                    Text = "要现在把粗布交去纳布鞋吗？",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new()
                        {
                            Text = "托林婆婆做布鞋",
                            Actions = new List<DialogueActionDef>
                            {
                                new() { Type = DialogueActionType.StartCommission, Target = "comm_cloth_shoes", Amount = 1 }
                            }
                        },
                        new() { Text = "先等等" }
                    }
                }
            }
        };

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        var notes = new List<string>();
        var active = session.Narrative.StartDialogue("test_comm_dlg", session.State, repo, notes);
        Assert.NotNull(active);

        // 1. Missing input (cloth_bundle) -> choice 0 unavailable
        session.State.Cash = 100;
        session.Narrative.RefreshChoices(active!, session.State, repo);
        Assert.False(active!.Choices[0].IsAvailable);

        // 2. Has input, insufficient cash (< 14) -> choice 0 unavailable with cash hint
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "cloth_bundle", out _, 0, 0).Success);
        session.State.Cash = 10;
        session.Narrative.RefreshChoices(active, session.State, repo);
        Assert.False(active.Choices[0].IsAvailable);
        Assert.Contains("14", active.Choices[0].UnavailableReason ?? "");

        // 3. Fill remaining 28 cells (cloth_bundle takes 2x1 at (0,0)..(1,0)), queue pending 2x1 item, give cash
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                if (y == 0 && x < 2) continue;
                Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out _, x, y).Success);
            }
        }
        session.State.PendingDeliveryItemIds.Add("flashlight"); // 2x1, cannot fit until cloth_bundle is consumed
        session.State.Cash = 50;

        session.Narrative.RefreshChoices(active, session.State, repo);
        Assert.True(active.Choices[0].IsAvailable);

        // Execute via StoryProcessor.ExecuteActions -> starts commission AND drains pending delivery into freed 2x1 space
        session.Story.ExecuteActions(active.CurrentNode.Choices[0].Actions, session.State, repo, notes);

        Assert.Equal(36, session.State.Cash);
        Assert.Contains(session.State.ActiveCommissions, c => c.RecipeId == "comm_cloth_shoes" && !c.Claimed);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "cloth_bundle"));
        Assert.Empty(session.State.PendingDeliveryItemIds);
        Assert.Contains(session.State.WarehouseItems, w => w.ItemId == "flashlight");
    }

    [Fact]
    public void StoryTradeOnly_ExcludesItemFromOrdinaryBuyerAndSellerPools()
    {
        var repo = LoadRepo();
        repo.Items["story_token"] = new ItemDef
        {
            Id = "story_token",
            Name = "剧情信物糖",
            Category = ItemCategory.Food,
            BuyPrice = 1,
            SellPrice = 2,
            GridWidth = 1,
            GridHeight = 1,
            IsMemorial = false,
            StoryTradeOnly = true
        };
        foreach (var cust in repo.Customers.Values.Where(c => !c.IsStoryCharacter))
        {
            cust.BuyPoolItemIds.Add("story_token");
            cust.SellPoolItemIds.Add("story_token");
        }

        foreach (int seed in new[] { 101, 202, 303, 1995, 2026 })
        {
            var session = new GameSession(repo);
            session.StartNewGame(seed);
            Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "story_token", out _).Success);

            for (int day = 1; day <= 6; day++)
            {
                session.State.Day = day;
                var queue = session.Scheduler.BuildDailyQueue(session.State, repo);
                foreach (var visit in queue)
                {
                    if (visit.Kind is VisitKind.TradeBuyFromShop or VisitKind.TradeSellToShop)
                    {
                        Assert.NotEqual("story_token", visit.RequestItemId);
                        Assert.NotEqual("story_token", visit.OfferItemId);
                    }
                }
            }
        }
    }

    [Fact]
    public void Day6_TwoUrgentEvents_DoNotDropSq1OldmanVisit3_KeepingVisit5Reachable()
    {
        var repo = LoadRepo();
        repo.Dialogues["test_day6_urgent_dlg"] = new DialogueGraphDef
        {
            Id = "test_day6_urgent_dlg",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new() { Id = "start", Speaker = "张叔", PortraitKey = "town_uncle", Text = "紧急事件占位。" }
            }
        };
        // Simulate a pinned urgent Day 6 event (like SQ3 Day 6 follow-up) alongside sq2_neighbor_radio_ready.
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_day6_pinned_urgent",
            StoryArcId = "sq3",
            CustomerId = "town_uncle_zhang",
            DialogueId = "test_day6_urgent_dlg",
            Priority = 110,
            Urgent = true,
            Time = new StoryTimeTriggerDef { Day = 6, CustomerSlot = 2, Repeatable = false }
        });

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 6, Cash = 200 };
        MarkCompleted(state.Story, "sq1_oldman_even_visit", 2);
        state.Story.SetFlag("sq1_visit_1", 1);
        MarkCompleted(state.Story, "sq1_oldman_visit_2", 4);
        state.Story.SetFlag("sq1_visit_2", 1);
        state.Story.SetFlag("sq2_met", 1);
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "working_radio", out _).Success);

        // Day 6 quota = 6 -> maxStoryPerDay = 2. Both test_day6_pinned_urgent and sq2_neighbor_radio_ready are urgent;
        // tightened maxDay=6 on sq1_oldman_visit_3 makes IsLastChanceToday=true so it ALSO schedules on Day 6!
        var day6Planned = story.PlanDailyStoryVisits(state, repo, quota: repo.Config.GetQuotaForDay(6));
        Assert.Contains(day6Planned, p => p.Event.Id == "test_day6_pinned_urgent");
        Assert.Contains(day6Planned, p => p.Event.Id == "sq2_neighbor_radio_ready");
        Assert.Contains(day6Planned, p => p.Event.Id == "sq1_oldman_visit_3");

        // Completing visit 3 on Day 6 -> visit 4 on Day 8 -> visit 5 stays reachable on Day 10.
        MarkCompleted(state.Story, "sq1_oldman_visit_3", 6);
        state.Story.SetFlag("sq1_visit_3", 1);
        state.Day = 8;
        Assert.Contains(story.PlanDailyStoryVisits(state, repo, quota: repo.Config.GetQuotaForDay(8)), p => p.Event.Id == "sq1_oldman_visit_4");

        MarkCompleted(state.Story, "sq1_oldman_visit_4", 8);
        state.Story.SetFlag("sq1_visit_4", 1);
        state.Day = 10;
        Assert.Contains(story.PlanDailyStoryVisits(state, repo, quota: repo.Config.GetQuotaForDay(10)), p => p.Event.Id == "sq1_oldman_visit_5");
    }
}
