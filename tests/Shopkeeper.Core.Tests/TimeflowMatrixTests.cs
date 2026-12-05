using Shopkeeper.Core;
using Shopkeeper.Core.Extensions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public class TimeflowMatrixTests
{
    private static string LocateDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (File.Exists(Path.Combine(candidate, "config.json")))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate data/ directory.");
    }

    private static GameDataRepository LoadCleanRepoForDay1(int quota = 4, int totalDays = 15)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Clear();
        repo.Config.TotalDays = totalDays;
        repo.Config.DailyQuotaBands = new List<DayQuotaBand>
        {
            new() { FromDay = 1, ToDay = totalDays, Quota = quota }
        };
        return repo;
    }

    private static void AddSimpleDialogue(GameDataRepository repo, string dialogueId, string flagToSet, string? secondNodeText = null)
    {
        var nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(secondNodeText))
        {
            nodes["n1"] = new DialogueNodeDef
            {
                Id = "n1",
                Speaker = "李霏",
                PortraitKey = "town_aunt",
                Text = $"节点 {dialogueId}",
                OnEnterActions = new List<DialogueActionDef>
                {
                    new() { Type = DialogueActionType.SetFlag, Target = flagToSet, Amount = 1 }
                }
            };
        }
        else
        {
            nodes["n1"] = new DialogueNodeDef
            {
                Id = "n1",
                Speaker = "李霏",
                PortraitKey = "town_aunt",
                Text = $"第一句 {dialogueId}",
                NextNodeId = "n2"
            };
            nodes["n2"] = new DialogueNodeDef
            {
                Id = "n2",
                Speaker = "李霏",
                PortraitKey = "town_aunt",
                Text = secondNodeText,
                OnEnterActions = new List<DialogueActionDef>
                {
                    new() { Type = DialogueActionType.SetFlag, Target = flagToSet, Amount = 1 }
                }
            };
        }

        repo.Dialogues[dialogueId] = new DialogueGraphDef
        {
            Id = dialogueId,
            EntryNodeId = "n1",
            Nodes = nodes
        };
    }

    [Fact]
    public void All15PeriodMomentCells_AreValidAndExecuteInStrictLinearOrder()
    {
        var repo = LoadCleanRepoForDay1(quota: 4);
        var allCells = new List<(DayPeriod Period, PhaseMoment Moment)>();
        foreach (DayPeriod period in Enum.GetValues<DayPeriod>())
        {
            foreach (PhaseMoment moment in Enum.GetValues<PhaseMoment>())
            {
                allCells.Add((period, moment));
                string id = $"evt_{period}_{moment}";
                string dlgId = $"dlg_{period}_{moment}";
                string flag = $"flag_{period}_{moment}";
                AddSimpleDialogue(repo, dlgId, flag);

                repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
                {
                    Id = id,
                    CustomerId = "town_aunt_wang",
                    DialogueId = dlgId,
                    Priority = 100,
                    Urgent = true,
                    AllowSameCustomerMultipleVisits = true,
                    Timing = new StoryTimingDef { Period = period, Moment = moment },
                    Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 },
                    Lock = new StoryPrerequisiteLockDef { ForbiddenFlags = new List<string> { flag } }
                });
            }
        }

        // Validator must accept all 15 (Period, Moment) cells without restricting any business slot.
        var validationErrors = GameDataValidator.Validate(repo);
        Assert.Empty(validationErrors);

        var session = new GameSession(repo);
        session.StartNewGame(1995);

        var observedCells = new List<(DayPeriod Period, PhaseMoment Moment)>();

        int safety = 0;
        while (session.State.Day == 1 && safety++ < 120)
        {
            if (session.State.CurrentVisit is { Kind: VisitKind.StoryDialogue } visit && session.ActiveDialogue is not null)
            {
                observedCells.Add((session.State.Period, session.State.Moment));
                Assert.Equal($"evt_{session.State.Period}_{session.State.Moment}", visit.ScheduledEventId);
                session.AdvanceDialogue();
            }
            else if (session.IsAwaitingOpenShop)
            {
                Assert.Equal(DayPeriod.Morning, session.State.Period);
                Assert.Equal(PhaseMoment.During, session.State.Moment);
                session.OpenShopForToday();
            }
            else if (session.IsAwaitingCloseShop)
            {
                Assert.Equal(DayPeriod.Closing, session.State.Period);
                Assert.Equal(PhaseMoment.Before, session.State.Moment);
                session.CloseShopForToday();
            }
            else if (session.IsAwaitingEndDay)
            {
                Assert.Equal(DayPeriod.Night, session.State.Period);
                Assert.Equal(PhaseMoment.After, session.State.Moment);
                session.EndDay();
            }
            else if (session.IsInPostTradeDialogue)
            {
                session.AdvancePostTradeDialogue();
            }
            else if (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit is not null)
            {
                session.DeclineCurrentTrade();
            }
            else if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                Assert.Equal(DayPeriod.Closing, session.State.Period);
                Assert.Equal(PhaseMoment.During, session.State.Moment);
                session.ProceedFromSettlement();
            }
            else
            {
                break;
            }
        }

        Assert.Equal(2, session.State.Day);
        Assert.Equal(allCells, observedCells);
        Assert.Equal(15, observedCells.Count);
        foreach (var (period, moment) in allCells)
        {
            Assert.True(session.State.Story.HasFlag($"flag_{period}_{moment}"));
        }
    }

    [Fact]
    public void MorningBefore_WakeUpMonologue_PausesSupportsSaveReloadAndAdvancesToMorningDuring()
    {
        var repo = LoadCleanRepoForDay1(quota: 4);
        AddSimpleDialogue(repo, "dlg_morning_wakeup", "flag_woke_up", "该开门打扫柜台了。");
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "evt_morning_wakeup",
            CustomerId = "town_aunt_wang",
            DialogueId = "dlg_morning_wakeup",
            Priority = 100,
            Timing = new StoryTimingDef { Period = DayPeriod.Morning, Moment = PhaseMoment.Before },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 },
            Lock = new StoryPrerequisiteLockDef { ForbiddenFlags = new List<string> { "flag_woke_up" } }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);

        Assert.Equal(GamePhase.MorningBriefing, session.State.Phase);
        Assert.Equal(DayPeriod.Morning, session.State.Period);
        Assert.Equal(PhaseMoment.Before, session.State.Moment);
        Assert.Equal("evt_morning_wakeup", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("n1", session.ActiveDialogue?.CurrentNode.Id);

        // OpenShopForToday must not skip active Morning.Before monologue.
        session.OpenShopForToday();
        Assert.Equal(DayPeriod.Morning, session.State.Period);
        Assert.Equal(PhaseMoment.Before, session.State.Moment);
        Assert.Equal("n1", session.ActiveDialogue?.CurrentNode.Id);

        // Save and reload mid-monologue.
        var json = SaveManager.Serialize(session.State);
        var loaded = SaveManager.Deserialize(json, repo);
        Assert.NotNull(loaded);
        var restored = new GameSession(repo);
        restored.LoadState(loaded!);

        Assert.Equal(GamePhase.MorningBriefing, restored.State.Phase);
        Assert.Equal(DayPeriod.Morning, restored.State.Period);
        Assert.Equal(PhaseMoment.Before, restored.State.Moment);
        Assert.Equal("n1", restored.ActiveDialogue?.CurrentNode.Id);

        // Advance through both nodes -> settles at Morning.During without incrementing CustomersServed.
        restored.AdvanceDialogue();
        Assert.Equal("n2", restored.ActiveDialogue?.CurrentNode.Id);
        restored.AdvanceDialogue();

        Assert.Equal(GamePhase.MorningBriefing, restored.State.Phase);
        Assert.Equal(DayPeriod.Morning, restored.State.Period);
        Assert.Equal(PhaseMoment.During, restored.State.Moment);
        Assert.Null(restored.State.CurrentVisit);
        Assert.Null(restored.ActiveDialogue);
        Assert.True(restored.State.Story.HasFlag("flag_woke_up"));
        Assert.Equal(0, restored.State.TodayLedger.CustomersServed);

        // Now OpenShopForToday enters Forenoon.During.
        restored.OpenShopForToday();
        Assert.Equal(GamePhase.CustomerServe, restored.State.Phase);
        Assert.Equal(DayPeriod.Forenoon, restored.State.Period);
        Assert.Equal(PhaseMoment.During, restored.State.Moment);
    }

    [Fact]
    public void PlanAQuotaSplit_DividesForenoonAndAfternoonAndTriggersBetweenPeriodEvents()
    {
        var repo = LoadCleanRepoForDay1(quota: 5);
        AddSimpleDialogue(repo, "dlg_noon_break", "flag_noon_break");
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "evt_noon_break",
            CustomerId = "town_aunt_wang",
            DialogueId = "dlg_noon_break",
            Timing = new StoryTimingDef { Period = DayPeriod.Forenoon, Moment = PhaseMoment.After },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);

        Assert.Equal(5, session.State.DayQuota);
        Assert.Equal(3, session.State.ForenoonQuota);
        Assert.Equal(2, session.State.AfternoonQuota);
        Assert.Equal(session.State.DayQuota, session.State.ForenoonQuota + session.State.AfternoonQuota);

        session.OpenShopForToday();
        Assert.Equal(DayPeriod.Forenoon, session.State.Period);
        Assert.Equal(PhaseMoment.During, session.State.Moment);

        // Serve 3 forenoon customers
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(DayPeriod.Forenoon, session.State.Period);
            Assert.Equal(PhaseMoment.During, session.State.Moment);
            Assert.Equal(i, session.State.ForenoonServed);
            DeclineAndFinishVisit(session);
        }

        // Automatically transitions to Forenoon.After for the noon break event
        Assert.Equal(3, session.State.ForenoonServed);
        Assert.Equal(0, session.State.AfternoonServed);
        Assert.Equal(DayPeriod.Forenoon, session.State.Period);
        Assert.Equal(PhaseMoment.After, session.State.Moment);
        Assert.Equal("evt_noon_break", session.State.CurrentVisit?.ScheduledEventId);

        // Finish noon break -> enters Afternoon.During without incrementing CustomersServed
        session.AdvanceDialogue();
        Assert.True(session.State.Story.HasFlag("flag_noon_break"));
        Assert.Equal(3, session.State.TodayLedger.CustomersServed);
        Assert.Equal(DayPeriod.Afternoon, session.State.Period);
        Assert.Equal(PhaseMoment.During, session.State.Moment);

        // Serve 2 afternoon customers
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(DayPeriod.Afternoon, session.State.Period);
            Assert.Equal(PhaseMoment.During, session.State.Moment);
            Assert.Equal(i, session.State.AfternoonServed);
            DeclineAndFinishVisit(session);
        }

        // All 5 served -> pauses at Closing.Before awaiting explicit CloseShopForToday()
        Assert.Equal(5, session.State.TodayLedger.CustomersServed);
        Assert.Equal(3, session.State.ForenoonServed);
        Assert.Equal(2, session.State.AfternoonServed);
        Assert.True(session.IsAwaitingCloseShop);
        Assert.Equal(GamePhase.CustomerServe, session.State.Phase);
        Assert.Equal(DayPeriod.Closing, session.State.Period);
        Assert.Equal(PhaseMoment.Before, session.State.Moment);

        session.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        Assert.Equal(DayPeriod.Closing, session.State.Period);
        Assert.Equal(PhaseMoment.During, session.State.Moment);
    }

    [Fact]
    public void Night_RunsAfterSettlement_BankruptcySkipsNight_SolventPausesOnNightEventAndNightGate()
    {
        // 1. Bankrupt path: must NOT enter Night or trigger Night events / AfterHoursActivities.
        var bankruptRepo = LoadCleanRepoForDay1(quota: 2);
        bankruptRepo.Config.StartingCash = 10;
        bankruptRepo.Config.DailyUtilityCost = 25;
        AddSimpleDialogue(bankruptRepo, "dlg_night_scene", "flag_night_seen", "夜深了。");
        bankruptRepo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "evt_night_scene",
            CustomerId = "town_aunt_wang",
            DialogueId = "dlg_night_scene",
            Timing = new StoryTimingDef { Period = DayPeriod.Night, Moment = PhaseMoment.During },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });

        var bankruptSession = new GameSession(bankruptRepo);
        var spyActivity = new SpyAfterHoursActivity();
        bankruptSession.AfterHoursActivities.Add(spyActivity);
        bankruptSession.StartNewGame(1995);
        bankruptSession.OpenShopForToday();
        DeclineAndFinishVisit(bankruptSession);
        DeclineAndFinishVisit(bankruptSession);
        Assert.True(bankruptSession.IsAwaitingCloseShop);
        bankruptSession.CloseShopForToday();

        Assert.Equal(GamePhase.ClosingSettlement, bankruptSession.State.Phase);
        Assert.True(bankruptSession.State.Cash < bankruptRepo.Config.BankruptcyThreshold);

        bankruptSession.ProceedFromSettlement();
        Assert.Equal(GamePhase.Bankruptcy, bankruptSession.State.Phase);
        Assert.False(spyActivity.Executed);
        Assert.False(bankruptSession.State.Story.HasFlag("flag_night_seen"));

        // 2. Solvent path with Night event: pauses at Night.During, executes AfterHoursActivity, supports save/reload, then pauses at Night.After awaiting EndDay().
        var solventRepo = LoadCleanRepoForDay1(quota: 2);
        AddSimpleDialogue(solventRepo, "dlg_night_scene", "flag_night_seen", "夜深了，明天继续。");
        solventRepo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "evt_night_scene",
            CustomerId = "town_aunt_wang",
            DialogueId = "dlg_night_scene",
            Timing = new StoryTimingDef { Period = DayPeriod.Night, Moment = PhaseMoment.During },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });

        var solventSession = new GameSession(solventRepo);
        var solventActivity = new SpyAfterHoursActivity();
        solventSession.AfterHoursActivities.Add(solventActivity);
        solventSession.StartNewGame(1995);
        solventSession.OpenShopForToday();
        DeclineAndFinishVisit(solventSession);
        DeclineAndFinishVisit(solventSession);
        solventSession.CloseShopForToday();

        Assert.Equal(GamePhase.ClosingSettlement, solventSession.State.Phase);
        solventSession.ProceedFromSettlement();

        Assert.True(solventActivity.Executed);
        Assert.Equal(GamePhase.AfterHours, solventSession.State.Phase);
        Assert.Equal(DayPeriod.Night, solventSession.State.Period);
        Assert.Equal(PhaseMoment.During, solventSession.State.Moment);
        Assert.Equal("evt_night_scene", solventSession.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("n1", solventSession.ActiveDialogue?.CurrentNode.Id);

        // Save and reload mid-Night scene
        var json = SaveManager.Serialize(solventSession.State);
        var loaded = SaveManager.Deserialize(json, solventRepo);
        Assert.NotNull(loaded);
        var restored = new GameSession(solventRepo);
        restored.LoadState(loaded!);

        Assert.Equal(GamePhase.AfterHours, restored.State.Phase);
        Assert.Equal(DayPeriod.Night, restored.State.Period);
        Assert.Equal(PhaseMoment.During, restored.State.Moment);
        Assert.Equal("n1", restored.ActiveDialogue?.CurrentNode.Id);

        restored.AdvanceDialogue();
        Assert.Equal("n2", restored.ActiveDialogue?.CurrentNode.Id);
        restored.AdvanceDialogue();

        Assert.True(restored.State.Story.HasFlag("flag_night_seen"));
        Assert.Equal(1, restored.State.Day);
        Assert.True(restored.IsAwaitingEndDay);
        Assert.Equal(GamePhase.AfterHours, restored.State.Phase);
        Assert.Equal(DayPeriod.Night, restored.State.Period);
        Assert.Equal(PhaseMoment.After, restored.State.Moment);

        restored.EndDay();
        Assert.Equal(2, restored.State.Day);
        Assert.True(restored.IsAwaitingOpenShop);
        Assert.Equal(GamePhase.MorningBriefing, restored.State.Phase);
        Assert.Equal(DayPeriod.Morning, restored.State.Period);
        Assert.Equal(PhaseMoment.During, restored.State.Moment);
    }

    [Fact]
    public void Night_FinalDay_PausesAtNightGate_ThenEndDayReachesGoodEnding()
    {
        // No Night event -> pauses at Night.After awaiting EndDay(), then reaches GoodEnding
        var repoNoNight = LoadCleanRepoForDay1(quota: 1, totalDays: 1);
        var sessionNoNight = new GameSession(repoNoNight);
        sessionNoNight.StartNewGame(1995);
        sessionNoNight.OpenShopForToday();
        DeclineAndFinishVisit(sessionNoNight);
        Assert.True(sessionNoNight.IsAwaitingCloseShop);
        sessionNoNight.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, sessionNoNight.State.Phase);
        sessionNoNight.ProceedFromSettlement();
        Assert.True(sessionNoNight.IsAwaitingEndDay);
        Assert.Equal(GamePhase.AfterHours, sessionNoNight.State.Phase);
        sessionNoNight.EndDay();
        Assert.Equal(GamePhase.GoodEnding, sessionNoNight.State.Phase);

        // With Night event on final day -> pauses on Night event, then Night.After gate, then GoodEnding
        var repoWithNight = LoadCleanRepoForDay1(quota: 1, totalDays: 1);
        AddSimpleDialogue(repoWithNight, "dlg_final_night", "flag_final_night");
        repoWithNight.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "evt_final_night",
            CustomerId = "town_aunt_wang",
            DialogueId = "dlg_final_night",
            Timing = new StoryTimingDef { Period = DayPeriod.Night, Moment = PhaseMoment.After },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });

        var sessionWithNight = new GameSession(repoWithNight);
        sessionWithNight.StartNewGame(1995);
        sessionWithNight.OpenShopForToday();
        DeclineAndFinishVisit(sessionWithNight);
        sessionWithNight.CloseShopForToday();
        sessionWithNight.ProceedFromSettlement();

        Assert.Equal(GamePhase.AfterHours, sessionWithNight.State.Phase);
        Assert.Equal(DayPeriod.Night, sessionWithNight.State.Period);
        Assert.Equal(PhaseMoment.After, sessionWithNight.State.Moment);
        Assert.NotNull(sessionWithNight.ActiveDialogue);

        sessionWithNight.AdvanceDialogue();
        Assert.True(sessionWithNight.State.Story.HasFlag("flag_final_night"));
        Assert.True(sessionWithNight.IsAwaitingEndDay);

        sessionWithNight.EndDay();
        Assert.Equal(GamePhase.GoodEnding, sessionWithNight.State.Phase);
    }

    [Fact]
    public void LegacySaveWithoutPeriodMoment_InfersTimeflowOnDeserialize()
    {
        const string legacyJson = """
        {
          "Day": 4,
          "Phase": "ClosingSettlement",
          "Cash": 200,
          "DayQuota": 5,
          "TodayLedger": { "Day": 4, "CustomersServed": 5 }
        }
        """;

        var state = SaveManager.Deserialize(legacyJson);
        Assert.NotNull(state);
        Assert.Equal(DayPeriod.Closing, state!.Period);
        Assert.Equal(PhaseMoment.During, state.Moment);
        Assert.True(state.TodaySettlementApplied);
        Assert.Equal(3, state.ForenoonQuota);
        Assert.Equal(2, state.AfternoonQuota);
    }

    [Fact]
    public void OptimalPlaythrough_All32ScheduledEvents_TriggerOnExact15DayTimingMatrix()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        Assert.Empty(GameDataValidator.Validate(repo));
        Assert.Equal(15, repo.Config.TotalDays);

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Cash = 2000;

        var observed = new Dictionary<string, (int Day, DayPeriod Period, PhaseMoment Moment)>(StringComparer.Ordinal);
        string? lastVisitId = null;

        void EnsureQuestItemsForOptimalPath()
        {
            if (session.Economy.GetItemCount(session.State, "baijiu") < 2 && !session.State.Story.HasFlag("sq2_stage_4"))
            {
                session.Economy.TryAddItemToWarehouse(session.State, session.Data, "baijiu", out _);
            }
            if (session.Economy.GetItemCount(session.State, "wooden_toy") < 1 && !session.State.Story.HasFlag("sq4_stage_5"))
            {
                session.Economy.TryAddItemToWarehouse(session.State, session.Data, "wooden_toy", out _);
            }
            if (session.State.Story.HasFlag("sq5_city_1") &&
                !session.State.Story.HasFlag("sq5_city_2") &&
                session.Economy.GetItemCount(session.State, "rubiks_cube") < 1)
            {
                session.Economy.TryAddItemToWarehouse(session.State, session.Data, "rubiks_cube", out _);
            }
            if (session.State.Story.HasFlag("sq5_city_3") &&
                !session.State.Story.HasFlag("sq5_city_4") &&
                session.Economy.GetItemCount(session.State, "encyclopedia") < 1)
            {
                session.Economy.TryAddItemToWarehouse(session.State, session.Data, "encyclopedia", out _);
            }
            if (session.State.Story.HasFlag("sq2_stage_4") &&
                !session.State.Story.HasFlag("sq2_completed") &&
                session.Economy.GetItemCount(session.State, "novel_book") < 2)
            {
                while (session.Economy.GetItemCount(session.State, "novel_book") < 2)
                {
                    if (!session.Economy.TryAddItemToWarehouse(session.State, session.Data, "novel_book", out _).Success)
                    {
                        break;
                    }
                }
            }
        }

        int safety = 0;
        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               safety++ < 8000)
        {
            if (session.IsAwaitingOpenShop)
            {
                EnsureQuestItemsForOptimalPath();
                session.OpenShopForToday();
            }
            else if (session.IsAwaitingCloseShop)
            {
                session.CloseShopForToday();
            }
            else if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
            else if (session.IsInPostTradeDialogue)
            {
                session.AdvancePostTradeDialogue();
            }
            else if (session.State.Phase is GamePhase.CustomerServe or GamePhase.AfterHours)
            {
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (lastVisitId != visit.VisitId && !string.IsNullOrEmpty(visit.ScheduledEventId))
                    {
                        lastVisitId = visit.VisitId;
                        Assert.False(observed.ContainsKey(visit.ScheduledEventId), $"Event '{visit.ScheduledEventId}' triggered twice.");
                        observed[visit.ScheduledEventId] = (session.State.Day, session.State.Period, session.State.Moment);
                    }

                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var first = session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                        session.SelectDialogueChoice(first.Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }
                }
                else
                {
                    session.DeclineCurrentTrade();
                }
            }
            else if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);

        var expected = new Dictionary<string, (int Day, DayPeriod Period, PhaseMoment Moment)>(StringComparer.Ordinal)
        {
            ["main_day1_opening"] = (1, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq1_stage_1"] = (1, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq4_yy_stage_1"] = (1, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq5_linan_stage_1"] = (2, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_2"] = (3, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq5_linan_stage_2"] = (3, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq4_yy_stage_2"] = (4, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq2_du_stage_1"] = (4, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_3"] = (5, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq3_simin_first"] = (5, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq3_simin_shop"] = (5, DayPeriod.Night, PhaseMoment.During),
            ["sq3_simin_money"] = (6, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq2_du_stage_2"] = (6, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_4"] = (7, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq5_linan_stage_3"] = (7, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq2_du_stage_3"] = (8, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq4_yy_stage_3"] = (8, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_5"] = (9, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq5_linan_stage_4"] = (9, DayPeriod.Afternoon, PhaseMoment.During),
            ["main_day9_midgame"] = (9, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq3_simin_score"] = (10, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq2_du_stage_4"] = (10, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq5_linan_stage_5"] = (11, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq4_yy_stage_4"] = (11, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq4_yy_stage_5"] = (12, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_6"] = (13, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq4_yy_stage_6"] = (13, DayPeriod.Night, PhaseMoment.During),
            ["sq2_du_stage_5"] = (14, DayPeriod.Afternoon, PhaseMoment.During),
            ["sq1_stage_7"] = (15, DayPeriod.Forenoon, PhaseMoment.During),
            ["sq3_simin_essay"] = (15, DayPeriod.Afternoon, PhaseMoment.During),
            ["main_day20_inheritance"] = (15, DayPeriod.Night, PhaseMoment.After),
        };

        Assert.Equal(repo.ScheduledVisits.Count, expected.Count);
        Assert.Equal(expected.Count, observed.Count);
        foreach (var (eventId, expectedSlot) in expected)
        {
            Assert.True(observed.TryGetValue(eventId, out var actualSlot), $"Event '{eventId}' did not trigger.");
            Assert.Equal(expectedSlot, actualSlot);
        }
    }

    [Fact]
    public void Finale_AfterFinalSettlement_PlaysQinAndGrandfatherOnceWithoutSideQuestPrerequisites()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = repo.Config.TotalDays;
        session.State.Cash = 200;
        session.State.Phase = GamePhase.ClosingSettlement;
        session.State.Period = DayPeriod.Closing;
        session.State.Moment = PhaseMoment.During;
        session.State.TodaySettlementApplied = true;
        session.State.CurrentVisit = null;

        Assert.False(session.State.Story.HasFlag("sq4_stage_6"));
        session.ProceedFromSettlement();
        Assert.Equal("main_day20_inheritance", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("秦相守", session.ActiveDialogue?.CurrentNode.Speaker);
        Assert.Equal(DayPeriod.Night, session.State.Period);
        Assert.Equal(PhaseMoment.After, session.State.Moment);

        var lines = new List<(string Speaker, string Text)>();
        for (int guard = 0; session.ActiveDialogue is not null && guard < 80; guard++)
        {
            var node = session.ActiveDialogue.CurrentNode;
            lines.Add((node.Speaker, node.Text));
            session.AdvanceDialogue();
        }
        Assert.Null(session.ActiveDialogue);
        Assert.DoesNotContain(lines, line => line.Speaker == "王婶");
        Assert.Equal("李霖", lines[^2].Speaker);
        Assert.Equal("欢迎回来，这里有很多故事可以说！", lines[^1].Text);
        Assert.True(session.State.Story.HasFlag("main_day20_done"));
        Assert.True(session.State.Story.HasFlag("sq4_completed"));
        Assert.True(session.IsAwaitingEndDay);
        session.EndDay();
        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Empty(session.Story.GetEligibleStoryVisitsForSlot(session.State, repo, DayPeriod.Night, PhaseMoment.After));
    }

    private static void DeclineAndFinishVisit(GameSession session)
    {
        session.DeclineCurrentTrade();
        int guard = 0;
        while (session.IsInPostTradeDialogue && guard++ < 10)
        {
            session.AdvancePostTradeDialogue();
        }
    }

    [Fact]
    public void ExplicitDayGates_PersistAcrossSaveReloadWithoutAutoSkipping()
    {
        var repo = LoadCleanRepoForDay1(quota: 1);
        var session = new GameSession(repo);
        session.StartNewGame(1995);

        // Gate 1: Morning.During (IsAwaitingOpenShop) survives save/reload
        Assert.True(session.IsAwaitingOpenShop);
        var loadedMorning = SaveManager.Deserialize(SaveManager.Serialize(session.State), repo)!;
        var restoredMorning = new GameSession(repo);
        restoredMorning.LoadState(loadedMorning);
        Assert.True(restoredMorning.IsAwaitingOpenShop);
        Assert.Null(restoredMorning.State.CurrentVisit);

        restoredMorning.OpenShopForToday();
        Assert.Equal(GamePhase.CustomerServe, restoredMorning.State.Phase);
        Assert.NotNull(restoredMorning.State.CurrentVisit);

        // Finish single customer -> Gate 2: Closing.Before (IsAwaitingCloseShop) survives save/reload
        DeclineAndFinishVisit(restoredMorning);
        Assert.True(restoredMorning.IsAwaitingCloseShop);
        Assert.True(restoredMorning.CanManageInventory);
        var loadedClose = SaveManager.Deserialize(SaveManager.Serialize(restoredMorning.State), repo)!;
        var restoredClose = new GameSession(repo);
        restoredClose.LoadState(loadedClose);
        Assert.True(restoredClose.IsAwaitingCloseShop);
        Assert.Equal(GamePhase.CustomerServe, restoredClose.State.Phase);
        Assert.Equal(DayPeriod.Closing, restoredClose.State.Period);
        Assert.Equal(PhaseMoment.Before, restoredClose.State.Moment);

        restoredClose.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, restoredClose.State.Phase);
        restoredClose.ProceedFromSettlement();

        // Gate 3: Night.After (IsAwaitingEndDay) survives save/reload even with no night story
        Assert.True(restoredClose.IsAwaitingEndDay);
        Assert.False(restoredClose.CanManageInventory);
        var loadedNight = SaveManager.Deserialize(SaveManager.Serialize(restoredClose.State), repo)!;
        var restoredNight = new GameSession(repo);
        restoredNight.LoadState(loadedNight);
        Assert.True(restoredNight.IsAwaitingEndDay);
        Assert.Equal(1, restoredNight.State.Day);

        restoredNight.EndDay();
        Assert.Equal(2, restoredNight.State.Day);
        Assert.True(restoredNight.IsAwaitingOpenShop);
    }

    private sealed class SpyAfterHoursActivity : IAfterHoursActivity
    {
        public string Id => "spy_night";
        public string DisplayName => "Spy Night";
        public bool Executed { get; private set; }
        public bool ShouldTrigger(GameState state, GameDataRepository data) => true;
        public void Execute(GameState state, GameDataRepository data) => Executed = true;
    }
}
