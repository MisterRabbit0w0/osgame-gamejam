using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class HardeningCoverageTests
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

    private static GameSession CreateSession(int seed = 1995)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(seed);
        return session;
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"shopkeeper_hardening_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void TryDrainPendingDeliveries_DrainsOnlyFittingItemsAndRaisesNotification()
    {
        var session = CreateSession();
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        // Fill 46 of 48 cells, leaving exactly 1x2 free at (5,6)..(5,7).
        int h = session.State.WarehouseHeight;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < session.State.WarehouseWidth; x++)
            {
                if (x == 5 && y >= h - 2) continue;
                Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "enamel_mug", out _, x, y).Success);
            }
        }

        // Queue a 2x2 item (cannot fit) and a 1x2 item (fits in 1x2 vertical gap).
        session.State.PendingDeliveryItemIds.Add("working_radio");
        session.State.PendingDeliveryItemIds.Add("flashlight");

        var notifications = new List<SessionNotification>();
        session.NotificationRaised += notifications.Add;

        int drained = session.TryDrainPendingDeliveries();

        Assert.Equal(1, drained);
        Assert.Single(session.State.PendingDeliveryItemIds);
        Assert.Equal("working_radio", session.State.PendingDeliveryItemIds[0]);
        Assert.Contains(session.State.WarehouseItems, w => w.ItemId == "flashlight" && w.X == 5 && w.Y == h - 2);
        Assert.Single(notifications);
        Assert.Equal(SessionNotificationKind.Info, notifications[0].Kind);
        Assert.Contains("手电筒", notifications[0].Text);

        // Calling again with no space left for 2x2 returns 0 and emits no notification.
        int drainedAgain = session.TryDrainPendingDeliveries();
        Assert.Equal(0, drainedAgain);
        Assert.Single(notifications);
    }

    [Fact]
    public void DrainPendingDeliveries_RoutesMemorialsToVaultAndLeavesNonFittingTradables()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var state = new GameState { Day = 6, WarehouseWidth = 6, WarehouseHeight = 5 };

        // Fill all 30 cells.
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _, x, y).Success);
            }
        }

        state.PendingDeliveryItemIds.Add("memorial_snow_globe");
        state.PendingDeliveryItemIds.Add("thermos");

        var drained = eco.DrainPendingDeliveries(state, repo);

        Assert.Empty(drained);
        Assert.Contains(state.MemorialItems, m => m.ItemId == "memorial_snow_globe");
        Assert.Single(state.PendingDeliveryItemIds);
        Assert.Equal("thermos", state.PendingDeliveryItemIds[0]);
    }

    [Fact]
    public void ApplyClosingSettlement_DistinguishesSolventBoundaryFromBankruptcy()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        int utility = repo.Config.DailyUtilityCost; // 25
        int threshold = repo.Config.BankruptcyThreshold; // 0

        // Exact solvent boundary: Cash == utility -> EndingCash == 0 >= threshold -> solvent (false)
        var solventState = new GameState
        {
            Day = 3,
            Cash = threshold + utility,
            TodayLedger = new DailyLedger { Day = 3, StartingCash = threshold + utility }
        };
        bool solventBankrupt = eco.ApplyClosingSettlement(solventState, repo);
        Assert.False(solventBankrupt);
        Assert.Equal(threshold, solventState.Cash);
        Assert.Equal(utility, solventState.TodayLedger.UtilityCost);
        Assert.Equal(threshold, solventState.TodayLedger.EndingCash);
        Assert.Single(solventState.LedgerHistory);

        // Bankruptcy edge: Cash == threshold + utility - 1 -> EndingCash == -1 < threshold -> bankrupt (true)
        var bankruptState = new GameState
        {
            Day = 4,
            Cash = threshold + utility - 1,
            TodayLedger = new DailyLedger { Day = 4, StartingCash = threshold + utility - 1 }
        };
        bool isBankrupt = eco.ApplyClosingSettlement(bankruptState, repo);
        Assert.True(isBankrupt);
        Assert.Equal(threshold - 1, bankruptState.Cash);
        Assert.Equal(utility, bankruptState.TodayLedger.UtilityCost);
        Assert.Equal(threshold - 1, bankruptState.TodayLedger.EndingCash);
        Assert.Single(bankruptState.LedgerHistory);
    }

    [Fact]
    public void StoryProcessor_IsMailAvailableAndOnMailRead_HandleDeliveryAndIdempotency()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 5 };

        var testMail = new MailDef
        {
            Id = "test_hardening_mail",
            Time = new StoryTimeTriggerDef { MinDay = 5, MinDaysAfterFlag = new() { ["test_prereq_flag"] = 1 } },
            Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "test_prereq_flag" } },
            Sender = "张叔",
            Title = "来信测试",
            Body = "测试内容。"
        };

        // Mail delivery is temporarily disabled -> IsMailAvailable stays false and GetAvailableMails stays empty
        Assert.False(story.IsMailAvailable(testMail, state, repo));
        state.Story.SetFlag("test_prereq_flag", 1, 4);
        Assert.False(story.IsMailAvailable(testMail, state, repo));
        Assert.Empty(story.GetAvailableMails(state, repo));

        // OnMailRead still records ReadMailIds and DeliveredMailDays idempotently on StoryState
        story.OnMailRead(testMail, state);
        Assert.Contains("test_hardening_mail", state.Story.ReadMailIds);
        Assert.Equal(5, state.Story.DeliveredMailDays["test_hardening_mail"]);

        // Second read is idempotent
        story.OnMailRead(testMail, state);
        Assert.Single(state.Story.ReadMailIds, id => id == "test_hardening_mail");
    }

    [Fact]
    public void StoryProcessor_IsLastChanceTodayAndValidateConditionExpression_CheckBoundsAndSyntax()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        var evenOnly = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 6, EvenDaysOnly = true };
        var emptyLock = new StoryPrerequisiteLockDef();
        Assert.False(StoryProcessor.IsLastChanceToday(evenOnly, emptyLock, currentDay: 4, repo));
        Assert.True(StoryProcessor.IsLastChanceToday(evenOnly, emptyLock, currentDay: 6, repo));

        // Day 12 has 'color_tv' paper topic; no later day up to 15 has 'color_tv' -> last chance today on Day 12
        var topicLock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { "color_tv" } };
        var openWindow = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 15 };
        Assert.True(StoryProcessor.IsLastChanceToday(openWindow, topicLock, currentDay: 12, repo));
        Assert.False(StoryProcessor.IsLastChanceToday(openWindow, topicLock, currentDay: 11, repo));

        var condCtx = new ConditionValidationContext
        {
            Repo = repo,
            KnownEventIds = repo.ScheduledVisits.Select(v => v.Id).ToHashSet(StringComparer.Ordinal),
            KnownMailIds = repo.Mails.Keys.ToHashSet(StringComparer.Ordinal),
            ProducedFlags = new HashSet<string>(StringComparer.Ordinal) { "sq1_stage_1", "sq1_completed" },
            ProducedUnlocks = new HashSet<string>(StringComparer.Ordinal),
            KnownPaperTopics = repo.Papers.Values.SelectMany(p => p.TopicTags).ToHashSet(StringComparer.Ordinal),
            CheckProducedFlags = true
        };

        Assert.Empty(StoryProcessor.ValidateConditionExpression("sq1_stage_1 & !sq1_completed", "valid_test", condCtx));
        Assert.Empty(StoryProcessor.ValidateConditionExpression("item:wooden_toy>=1", "valid_item", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("var:main_opening_stance==profit", "removed_var", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("(sq1_stage_1", "unbalanced_paren", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("nonexistent_flag_xyz", "unknown_flag", condCtx));
        Assert.NotEmpty(StoryProcessor.ValidateConditionExpression("item:nonexistent_item_xyz", "unknown_item", condCtx));
    }

    [Fact]
    public void SaveManager_Deserialize_NormalizesNullCollectionsOnceAndPreservesState()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        const string sparseV5StateJson = """
            {
              "Day": 5,
              "Phase": "MorningBriefing",
              "Cash": 180,
              "WarehouseItems": null,
              "PendingDeliveryItemIds": null,
              "MemorialItems": null,
              "Story": null,
              "TodayVisitedCustomerIds": null,
              "TodayTriggeredEventIds": null
            }
            """;

        var state = SaveManager.Deserialize(sparseV5StateJson, repo);
        Assert.NotNull(state);
        Assert.Equal(5, state!.Day);
        Assert.Equal(180, state.Cash);
        Assert.Equal(repo.Config.WarehouseWidth, state.WarehouseWidth);
        Assert.Equal(repo.Config.WarehouseHeight, state.WarehouseHeight);
        Assert.NotNull(state.WarehouseItems);
        Assert.NotNull(state.PendingDeliveryItemIds);
        Assert.NotNull(state.MemorialItems);
        Assert.NotNull(state.Story);
        Assert.NotNull(state.TodayVisitedCustomerIds);
        Assert.NotNull(state.TodayTriggeredEventIds);
    }

    [Fact]
    public void StoryProcessor_MailDeliveryDayLookup_IsPureReadWithoutSideEffects()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 5 };

        // mail_father_day1 is eligible on Day 5, but has NOT been synced into DeliveredMailDays yet.
        Assert.Empty(state.Story.DeliveredMailDays);

        // Evaluating condition expressions must NEVER mutate DeliveredMailDays.
        Assert.False(story.EvaluateConditionExpression("mail_delivered:mail_father_day1", state, repo));
        Assert.Empty(state.Story.DeliveredMailDays);

        // SyncDeliveredMails is disabled and leaves DeliveredMailDays untouched; explicit state stamp is observed purely.
        Assert.Equal(0, story.SyncDeliveredMails(state, repo));
        Assert.Empty(state.Story.DeliveredMailDays);
        state.Story.DeliveredMailDays["mail_father_day1"] = 5;
        Assert.True(story.EvaluateConditionExpression("mail_delivered:mail_father_day1", state, repo));
    }

    [Fact]
    public void StoryConditionEvaluator_SingleAstParse_CoversPrecedenceAllAtomKindsAndStructuredErrors()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var evaluator = new StoryConditionEvaluator(eco);
        var state = new GameState { Day = 7, Cash = 150 };
        state.Story.SetFlag("a", 1);
        state.Story.SetFlag("c", 1);
        state.Story.SetFlag("sq4_toy_sales", 3);
        state.Story.NeighborHelpCount = 2;
        state.Story.SonPerspective = 1;
        state.Story.RecordEventVisit("main_day1_opening", 1, completed: true);
        state.Story.Unlock("comm_snack_order");
        state.Story.ReadMailIds.Add("mail_father_day1");
        state.Story.DeliveredMailDays["mail_father_day1"] = 1;
        state.Story.TodayTopics.Add("city_bus");
        eco.AddMemorial(state, "memorial_snow_globe");
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "wooden_toy", out _).Success);

        // Precedence: ! binds tighter than &, which binds tighter than |
        var prec = StoryConditionEvaluator.Parse("a | b & !c");
        Assert.True(prec.IsSuccess);
        var orNode = Assert.IsType<OrExpr>(prec.Root);
        Assert.Equal(new FlagExpr("a"), orNode.Left);
        var andNode = Assert.IsType<AndExpr>(orNode.Right);
        Assert.Equal(new FlagExpr("b"), andNode.Left);
        Assert.Equal(new NotExpr(new FlagExpr("c")), andNode.Right);

        // Parentheses override precedence
        var grouped = StoryConditionEvaluator.Parse("(a | b) & !c");
        Assert.True(grouped.IsSuccess);
        Assert.IsType<AndExpr>(grouped.Root);
        Assert.True(evaluator.Evaluate("a | b & !c", state, repo));
        Assert.False(evaluator.Evaluate("(a | b) & !c", state, repo));

        // All active atom kinds & comparisons evaluate accurately via the single AST
        Assert.True(evaluator.Evaluate("day>=7 && cash==150 && perspective>0 && help!=1", state, repo));
        Assert.True(evaluator.Evaluate("sq4_toy_sales>=3 && sq4_toy_sales<=3 && sq4_toy_sales<4", state, repo));
        Assert.True(evaluator.Evaluate("item:wooden_toy && item:wooden_toy>=1 && item:enamel_mug==0", state, repo));
        Assert.True(evaluator.Evaluate("event:main_day1_opening & unlocked:comm_snack_order & mail_read:mail_father_day1 & mail_delivered:mail_father_day1 & topic:city_bus & memorial:memorial_snow_globe", state, repo));

        // Structured parse errors fail closed at runtime
        foreach (var bad in new[] { "()", "(a", "a)", "a &&", "day", "day==abc", "var:x==1", "event:", "item:wooden_toy>=abc" })
        {
            var res = StoryConditionEvaluator.Parse(bad);
            Assert.False(res.IsSuccess, $"Expected parse failure for '{bad}'.");
            Assert.NotEmpty(res.Errors);
            Assert.False(evaluator.Evaluate(bad, state, repo), $"Expected fail-closed false for '{bad}'.");
        }
    }

    [Fact]
    public void StoryProcessor_GenericFlagCounterMilestone_AndExplicitPerspectiveCondition_WorkDataDriven()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.FlagCounterMilestones.Add(new FlagCounterMilestoneDef
        {
            CounterFlag = "custom_tea_cups",
            Threshold = 2,
            GrantFlag = "custom_tea_milestone",
            NeighborHelpBonus = 1,
            ToastMessage = "已奉茶 {custom_tea_cups} 杯"
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        var notes = new List<SessionNotification>();

        session.State.Story.AddFlag("custom_tea_cups", 1, 1);
        session.Story.EvaluateMilestones(session.State, repo, notes);
        Assert.False(session.State.Story.HasFlag("custom_tea_milestone"));
        Assert.Equal(0, session.State.Story.NeighborHelpCount);
        Assert.Equal(0, session.State.Story.SonPerspective);

        session.State.Story.AddFlag("custom_tea_cups", 1, 1);
        session.Story.EvaluateMilestones(session.State, repo, notes);
        Assert.True(session.State.Story.HasFlag("custom_tea_milestone"));
        Assert.Equal(1, session.State.Story.NeighborHelpCount);
        Assert.Equal(0, session.State.Story.SonPerspective); // "day>=7 || (day>=5 && help>=5)" does not fire prematurely on Day 1 with help=1
        Assert.Contains(notes, n => n.Kind == SessionNotificationKind.Milestone && n.Text == "已奉茶 2 杯");

        // Idempotent re-evaluation does not double-grant NeighborHelpCount or toast
        notes.Clear();
        session.Story.EvaluateMilestones(session.State, repo, notes);
        Assert.Equal(1, session.State.Story.NeighborHelpCount);
        Assert.Empty(notes);

        // Explicit data-driven perspective condition "(day>=5 && help>=5)" fires immediately before Day 7
        session.State.Day = 5;
        session.State.Story.NeighborHelpCount = 5;
        session.Story.EvaluateMilestones(session.State, repo, notes);
        Assert.Equal(1, session.State.Story.SonPerspective);

        // Validator rejects bad generic milestones, empty perspective condition, and operators in Lock flags
        var badRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        badRepo.StoryRules.FlagCounterMilestones.Add(new FlagCounterMilestoneDef
        {
            CounterFlag = "never_produced_counter",
            Threshold = 0,
            GrantFlag = "bad_ms_flag"
        });
        badRepo.StoryRules.PerspectiveMilestones.Add(new PerspectiveMilestoneDef
        {
            TargetPerspective = 4,
            Condition = ""
        });
        badRepo.ScheduledVisits[0].Lock.RequiredFlags.Add("!main_opening_done");

        var errors = GameDataValidator.Validate(badRepo);
        Assert.Contains(errors, e => e.Contains("never_produced_counter"));
        Assert.Contains(errors, e => e.Contains("non-positive threshold"));
        Assert.Contains(errors, e => e.Contains("missing a condition expression"));
        Assert.Contains(errors, e => e.Contains("!main_opening_done") && e.Contains("plain flag name"));
    }

    [Fact]
    public void CommitMutation_EvaluatesMilestonesBeforeMails_AndEmitsTypedChangesAndNotifications()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.FlagCounterMilestones.Add(new FlagCounterMilestoneDef
        {
            CounterFlag = "order_test_counter",
            Threshold = 1,
            GrantFlag = "order_test_milestone_granted",
            ToastMessage = "里程碑达成！"
        });
        repo.Mails["mail_depends_on_milestone"] = new MailDef
        {
            Id = "mail_depends_on_milestone",
            Time = new StoryTimeTriggerDef { MinDay = 1 },
            Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "order_test_milestone_granted" } },
            Sender = "系统",
            Title = "里程碑回信",
            Body = "里程碑刚达成即寄达。"
        };
        repo.Dialogues["order_test_dlg"] = new DialogueGraphDef
        {
            Id = "order_test_dlg",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "王婶",
                    Text = "触发计数器。",
                    Choices = new()
                    {
                        new()
                        {
                            Text = "记一笔",
                            Actions = new() { new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "order_test_counter", Amount = 1 } }
                        }
                    }
                }
            }
        };

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Phase = GamePhase.CustomerServe;
        session.State.DayQuota = 2;
        session.State.TodayLedger.CustomersServed = 0;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "order_v1",
            QueueSlot = 1,
            CustomerId = "town_aunt_wang",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "order_test_dlg"
        };
        session.LoadState(session.State);

        var receivedChanges = new List<SessionChangeKind>();
        var receivedNotes = new List<SessionNotification>();
        session.StateChanged += receivedChanges.Add;
        session.NotificationRaised += receivedNotes.Add;

        session.SelectDialogueChoice(0);

        // Single mutation evaluates milestone and emits structured notifications while keeping mail delivery disabled.
        Assert.True(session.State.Story.HasFlag("order_test_milestone_granted"));
        Assert.Empty(session.State.Story.DeliveredMailDays);
        Assert.Contains(receivedNotes, n => n.Kind == SessionNotificationKind.Milestone && n.Text == "里程碑达成！");
        Assert.DoesNotContain(receivedNotes, n => n.Kind == SessionNotificationKind.MailDelivered);
        Assert.Contains(receivedChanges, c => c.HasFlag(SessionChangeKind.Notifications));
    }

    [Fact]
    public void GetAvailableMails_IsStrictlyPureReadWithoutMutatingDeliveredMailDays()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 5 };

        Assert.Empty(state.Story.DeliveredMailDays);
        var available = story.GetAvailableMails(state, repo);
        Assert.Empty(available);

        // Pure read query MUST NOT mutate DeliveredMailDays!
        Assert.Empty(state.Story.DeliveredMailDays);
    }

    [Fact]
    public void PriorityAndUrgency_PriorityAloneDoesNotMakeEventUrgent_AndCustomerSlotMinusOneFiresStrictlyLast()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Clear();

        // High priority (150) but Urgent=false, multi-day window, unpinned -> MUST NOT be urgent!
        var highPrioNonUrgent = new ScheduledStoryVisitDef
        {
            Id = "high_prio_not_urgent",
            CustomerId = "customer_oldman",
            DialogueId = "sq1_day2",
            Priority = 150,
            Urgent = false,
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }
        };
        var urgentA = new ScheduledStoryVisitDef
        {
            Id = "urgent_a",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Priority = 50,
            Urgent = true,
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }
        };
        var urgentB = new ScheduledStoryVisitDef
        {
            Id = "urgent_b",
            CustomerId = "town_uncle_zhang",
            DialogueId = "main_day9_midgame",
            Priority = 40,
            Urgent = true,
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }
        };
        var pinnedLast = new ScheduledStoryVisitDef
        {
            Id = "pinned_last_slot",
            CustomerId = "customer_yangyi",
            DialogueId = "sq4_yy_day1",
            Priority = 10,
            Urgent = false,
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10, CustomerSlot = -1 }
        };

        repo.ScheduledVisits.AddRange([highPrioNonUrgent, urgentA, urgentB, pinnedLast]);
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5; // quota = 5, maxStoryPerDay = 2

        Assert.False(session.Story.IsEventUrgent(highPrioNonUrgent, highPrioNonUrgent.Time, highPrioNonUrgent.Lock, 5, repo));
        Assert.True(session.Story.IsEventUrgent(urgentA, urgentA.Time, urgentA.Lock, 5, repo));
        Assert.True(session.Story.IsEventUrgent(pinnedLast, pinnedLast.Time, pinnedLast.Lock, 5, repo));

        session.OpenShopForToday();
        var visits = new List<CustomerVisit>();
        while (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit is { } v)
        {
            visits.Add(v);
            if (v.Kind == VisitKind.StoryDialogue)
            {
                while (session.State.Phase == GamePhase.CustomerServe && ReferenceEquals(session.State.CurrentVisit, v))
                {
                    if (session.ActiveDialogue!.Choices.Count > 0)
                        session.SelectDialogueChoice(session.ActiveDialogue.Choices.Last(c => c.IsAvailable).Index);
                    else
                        session.AdvanceDialogue();
                }
            }
            else
            {
                session.DeclineCurrentTrade();
                while (session.IsInPostTradeDialogue) session.AdvancePostTradeDialogue();
            }
        }

        Assert.Equal(5, visits.Count);
        Assert.Contains(visits, v => v.ScheduledEventId == "urgent_a");
        Assert.Contains(visits, v => v.ScheduledEventId == "urgent_b");
        // High-priority non-urgent event is deferred once maxStoryPerDay=2 is saturated (NOT treated as urgent!).
        Assert.DoesNotContain(visits, v => v.ScheduledEventId == "high_prio_not_urgent");
        // CustomerSlot == -1 fires strictly on the final regular slot (#5) without being crowded out or firing early!
        Assert.Equal("pinned_last_slot", visits[4].ScheduledEventId);
        Assert.Equal(5, visits[4].QueueSlot);
    }

    [Fact]
    public void PityDayLastOrdinarySlot_ForcesMatchingSellerEvenWithCashTightBiasAndClosingSlotPin()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Clear();
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "pin_last_day4",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Urgent = true,
            Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4, CustomerSlot = -1 }
        });
        // Force normalNpcBuyProbability = 1.0 so EVERY non-pity ordinary slot would roll buyer!
        repo.Config.NormalNpcBuyProbability = 1.0;

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        var state = new GameState
        {
            Day = 4, // broken_radio pity day!
            DayQuota = 5,
            Cash = 20, // < 45 cash-tight buyer bias active!
            TodayLedger = new DailyLedger { Day = 4 }
        };
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _).Success);

        var visits = new List<CustomerVisit>();
        for (int i = 0; i < 5; i++)
        {
            var next = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(next);
            visits.Add(next!);
            state.TodayLedger.CustomersServed++;
        }

        // Slots 1..3 roll buyers (NormalNpcBuyProbability=1.0), Slot 4 is the last regular ordinary slot
        // (because Slot 5 is pinned to pin_last_day4), so Slot 4 MUST force a seller with broken_radio!
        Assert.All(visits.Take(3), v => Assert.Equal(VisitKind.TradeBuyFromShop, v.Kind));
        Assert.Equal(VisitKind.TradeSellToShop, visits[3].Kind);
        Assert.Equal("broken_radio", visits[3].OfferItemId);
        Assert.Contains("broken_radio", repo.Customers[visits[3].CustomerId].SellPoolItemIds);
        Assert.Equal("pin_last_day4", visits[4].ScheduledEventId);
        Assert.Equal(5, visits[4].QueueSlot);
    }

    [Fact]
    public void CustomerVisit_OmitsDerivedDisplayFieldsInV5Json_AndHydratesOnReload()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.OpenShopForToday();

        var visitBefore = session.State.CurrentVisit!;
        Assert.False(string.IsNullOrWhiteSpace(visitBefore.DisplayName));
        Assert.False(string.IsNullOrWhiteSpace(visitBefore.PortraitKey));

        var json = SaveManager.Serialize(session.State);
        using (var doc = JsonDocument.Parse(json))
        {
            var visitElem = doc.RootElement.GetProperty("CurrentVisit");
            Assert.False(visitElem.TryGetProperty("DisplayName", out _));
            Assert.False(visitElem.TryGetProperty("PortraitKey", out _));
            Assert.False(visitElem.TryGetProperty("Greeting", out _));
            Assert.False(visitElem.TryGetProperty("FixedPrice", out _));
            Assert.True(visitElem.TryGetProperty("CustomerId", out _));
            Assert.True(visitElem.TryGetProperty("VisitId", out _));
            Assert.True(visitElem.TryGetProperty("QueueSlot", out _));
        }

        // Reload without pre-populating derived fields -> LoadState hydrates identical visitor & dialogue node!
        var deserialized = SaveManager.Deserialize(json);
        Assert.NotNull(deserialized);
        Assert.Equal(string.Empty, deserialized!.CurrentVisit!.DisplayName);

        var reloaded = new GameSession(repo);
        reloaded.LoadState(deserialized);
        Assert.Equal(visitBefore.VisitId, reloaded.State.CurrentVisit?.VisitId);
        Assert.Equal(visitBefore.CustomerId, reloaded.State.CurrentVisit?.CustomerId);
        Assert.Equal(visitBefore.DisplayName, reloaded.State.CurrentVisit?.DisplayName);
        Assert.Equal(visitBefore.PortraitKey, reloaded.State.CurrentVisit?.PortraitKey);
        Assert.Equal(session.ActiveDialogue?.CurrentNode.Id, reloaded.ActiveDialogue?.CurrentNode.Id);
    }

    [Fact]
    public void StructuredChoiceAndCommissionReasonCodes_EliminateStringParsing()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;

        // 1. CommissionUnavailableKind structured checks
        var notFound = session.Commissions.CanStartCommission(session.State, repo, "no_such_recipe");
        Assert.False(notFound.Success);
        Assert.Equal(CommissionUnavailableKind.NotFound, notFound.UnavailableKind);

        var locked = session.Commissions.CanStartCommission(session.State, repo, "comm_snack_order");
        Assert.False(locked.Success);
        Assert.Equal(CommissionUnavailableKind.Locked, locked.UnavailableKind);

        session.State.Cash = 5;
        var lowCash = session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes");
        Assert.False(lowCash.Success);
        Assert.Equal(CommissionUnavailableKind.InsufficientCash, lowCash.UnavailableKind);
        Assert.Equal(14, lowCash.RequiredCash);

        session.State.Cash = 100;
        var missingMat = session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes");
        Assert.False(missingMat.Success);
        Assert.Equal(CommissionUnavailableKind.MissingMaterial, missingMat.UnavailableKind);
        Assert.Equal("cloth_bundle", missingMat.MissingItemId);
        Assert.Equal(1, missingMat.MissingItemQty);

        // 1b. Daily total limit (3) & per-recipe daily limit (1), next-day reset, and dialogue bypass
        session.State.Cash = 500;
        session.State.Story.SetFlag("sq2_met", 1);
        session.State.Story.Unlock("comm_city_cube");
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "cloth_bundle", out _).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "cloth_bundle", out _).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "radio_parts", out _).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "radio_parts", out _).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "broken_radio", out _).Success);

        Assert.True(session.StartCommission("comm_cloth_shoes").Success);
        var dupRecipe = session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes");
        Assert.False(dupRecipe.Success);
        Assert.Equal(CommissionUnavailableKind.DailyRecipeLimitReached, dupRecipe.UnavailableKind);
        Assert.Equal(ActionErrorCode.CommissionRecipeDailyLimitReached, dupRecipe.ErrorCode);
        Assert.Equal(ActionErrorCode.CommissionRecipeDailyLimitReached, session.StartCommission("comm_cloth_shoes").ErrorCode);

        Assert.True(session.StartCommission("comm_refurb_lamp").Success);
        Assert.True(session.StartCommission("comm_fix_radio").Success);
        Assert.Equal(3, session.Commissions.GetTodayDispatchedCount(session.State));

        var fourthToday = session.Commissions.CanStartCommission(session.State, repo, "comm_baijiu_restock");
        Assert.False(fourthToday.Success);
        Assert.Equal(CommissionUnavailableKind.DailyLimitReached, fourthToday.UnavailableKind);
        Assert.Equal(ActionErrorCode.CommissionDailyLimitReached, fourthToday.ErrorCode);
        Assert.Equal(ActionErrorCode.CommissionDailyLimitReached, session.StartCommission("comm_baijiu_restock").ErrorCode);

        // Scripted story dialogue StartCommission bypasses daytime daily quota (e.g. night sq3_simin_shop)
        session.State.Story.Unlock("comm_snack_order");
        var storyBypass = session.Commissions.CanStartCommission(session.State, repo, "comm_snack_order", ignoreDailyLimits: true);
        Assert.True(storyBypass.Success);

        // Next day resets both total and per-recipe daily counters
        session.State.Day = 2;
        Assert.Equal(0, session.Commissions.GetTodayDispatchedCount(session.State));
        Assert.True(session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes").Success);
        Assert.True(session.StartCommission("comm_cloth_shoes").Success);
        session.State.ActiveCommissions.Clear();
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;

        // 2. ChoiceUnavailableKind structured checks (sq1_day2 cash gate & sq2_du_day5 multi-item gate)
        session.State.Day = 3;
        session.State.Cash = 5;
        var notes = new List<SessionNotification>();
        var dlg = session.Narrative.StartDialogue("sq1_day2", session.State, repo, notes);
        Assert.NotNull(dlg);
        while (dlg!.Choices.Count == 0 && session.Narrative.Advance(dlg, session.State, repo, notes)) { }

        var cashChoice = dlg.Choices.First(c => c.UnavailableKind == ChoiceUnavailableKind.InsufficientCash);
        Assert.False(cashChoice.IsAvailable);
        Assert.Equal(8, cashChoice.RequiredMinCash);
        Assert.Equal(-8, cashChoice.NetCashDelta);

        var itemDlg = session.Narrative.StartDialogue("sq2_du_day5", session.State, repo, notes);
        Assert.NotNull(itemDlg);
        while (itemDlg!.Choices.Count == 0 && session.Narrative.Advance(itemDlg, session.State, repo, notes)) { }

        var itemChoice = itemDlg.Choices.First(c => c.UnavailableKind == ChoiceUnavailableKind.MissingItem);
        Assert.False(itemChoice.IsAvailable);
        Assert.Equal("novel_book", itemChoice.RequiredItemId);
        Assert.Equal(1, itemChoice.RequiredItemQty);
        Assert.Equal(44, itemChoice.NetCashDelta);
    }

    [Fact]
    public void AtClosing_FiresEvenWhenClosingNpcAlreadyVisitedDuringDaytime()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5;
        session.State.Story.RecordEventVisit("sq3_simin_first", 5, completed: true);
        session.State.Story.SetFlag("sq3_simin_met", 1, 5);
        session.State.DayQuota = 5;
        session.State.TodayLedger = new DailyLedger { Day = 5, CustomersServed = 5 };
        // Simulate npc_male_001 already visiting during daytime trade!
        session.State.TodayVisitedCustomerIds.Add("npc_male_001");

        var nightVisit = session.Scheduler.PickStoryEventForSlot(session.State, repo, DayPeriod.Night, PhaseMoment.During);
        Assert.NotNull(nightVisit);
        Assert.Equal("sq3_simin_shop", nightVisit!.ScheduledEventId);
        Assert.Equal("npc_male_001", nightVisit.CustomerId);
        Assert.Equal("d5_night_during_sq3_simin_shop", nightVisit.VisitId);
    }
}
