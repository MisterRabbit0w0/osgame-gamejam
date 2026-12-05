using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class StoryProcessorTests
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

    [Theory]
    [InlineData(12, 2)]
    [InlineData(11, 3)]
    [InlineData(10, 4)]
    public void SiminVisits_RespectRelativeDatesStockAndClosingSave(int firstPossibleDay, int lastChapter)
    {
        var session = CreateSession();
        session.State.Day = firstPossibleDay;
        session.State.Cash = 3000;
        var dates = new Dictionary<string, int>();
        bool reloaded = false;
        for (int step = 0; step < 4000 && session.State.Phase != GamePhase.GoodEnding; step++)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                if (dates.TryGetValue("sq3_simin_shop", out int shopDay) && session.State.Day == shopDay + 1)
                {
                    Assert.Equal(lastChapter == 2 ? 0 : 2, session.Economy.GetItemCount(session.State, "lollipop"));
                    var snackRecipe = session.Data.GetCommission("comm_snack_order")!;
                    if (lastChapter == 2)
                    {
                        // Declining at closing locks comm_snack_order so Day D+1 does not offer a dead-end order.
                        Assert.True(session.State.Story.HasFlag("sq3_snacks_declined"));
                        Assert.False(session.Commissions.IsUnlocked(session.State, snackRecipe, session.Data));
                    }
                }
                session.OpenShopForToday();
                continue;
            }
            if (session.IsAwaitingCloseShop)
            {
                session.CloseShopForToday();
                continue;
            }
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
                continue;
            }
            if (session.IsInPostTradeDialogue)
            {
                session.AdvancePostTradeDialogue();
                continue;
            }
            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                Assert.Equal(session.Data.Config.GetQuotaForDay(session.State.Day), session.State.TodayLedger.CustomersServed);
                session.ProceedFromSettlement();
                continue;
            }
            var visit = Assert.IsType<CustomerVisit>(session.State.CurrentVisit);
            string id = visit.DialogueId ?? "";
            if (!id.StartsWith("sq3_simin_", StringComparison.Ordinal))
            {
                StepPassivelyOnce(session);
                continue;
            }
            var dlg = Assert.IsType<ActiveDialogueState>(session.ActiveDialogue);
            if (dlg.CurrentNode.Id == "start") dates.Add(id, session.State.Day);
            if (id == "sq3_simin_shop" && dlg.CurrentNode.Id == "hobby" && !reloaded)
            {
                Assert.Equal(session.Data.Config.GetQuotaForDay(session.State.Day), session.State.TodayLedger.CustomersServed);
                session.LoadState(SaveManager.Deserialize(SaveManager.Serialize(session.State), session.Data)!);
                Assert.Equal("hobby", session.ActiveDialogue?.CurrentNode.Id);
                var cash = session.State.Cash;
                var orderFee = session.Data.GetCommission("comm_snack_order")!.Fee;
                var restoredDialogue = session.ActiveDialogue!;
                session.State.Cash = orderFee - 1;
                session.Narrative.RefreshChoices(restoredDialogue, session.State, session.Data);
                Assert.Equal($"需现金 ¥{orderFee}", restoredDialogue.Choices[0].UnavailableReason);
                Assert.True(restoredDialogue.Choices[1].IsAvailable);
                session.State.Cash = cash;
                session.Narrative.RefreshChoices(restoredDialogue, session.State, session.Data);
                reloaded = true;
                continue;
            }
            if (dlg.Choices.Count == 0) session.AdvanceDialogue();
            else
            {
                if (id == "sq3_simin_score" && lastChapter == 3)
                {
                    Assert.True(session.Economy.RemoveItem(session.State, "lollipop"));
                    session.Narrative.RefreshChoices(dlg, session.State, session.Data);
                }
                if (id == "sq3_simin_money") Assert.Equal(lastChapter != 2, dlg.Choices[0].IsAvailable);
                if (id == "sq3_simin_score") Assert.Equal(lastChapter == 4, dlg.Choices[0].IsAvailable);
                var choice = id == "sq3_simin_shop" && lastChapter == 2
                    ? dlg.Choices.Last() : dlg.Choices.First(c => c.IsAvailable);
                var cashBefore = session.State.Cash;
                session.SelectDialogueChoice(choice.Index);
                if (id == "sq3_simin_shop")
                {
                    var orders = session.State.ActiveCommissions.Where(order => order.RecipeId == "comm_snack_order");
                    if (lastChapter == 2)
                    {
                        Assert.Empty(orders);
                        Assert.Equal(0, session.Economy.GetItemCount(session.State, "lollipop"));
                        Assert.Equal(cashBefore, session.State.Cash);
                    }
                    else
                    {
                        var order = Assert.Single(orders);
                        var recipe = session.Data.GetCommission(order.RecipeId)!;
                        Assert.Equal(dates[id] + 1, order.DueDay);
                        // Night.During completes -> pauses at Night.After awaiting EndDay(); Day+1 Morning delivers the 2 lollipops.
                        Assert.True(session.IsAwaitingEndDay);
                        Assert.False(order.Claimed);
                        Assert.Equal(cashBefore - recipe.Fee, session.State.Cash);
                        session.EndDay();
                        Assert.True(order.Claimed);
                        Assert.Equal(2, session.Economy.GetItemCount(session.State, "lollipop"));
                    }
                }
            }
        }
        Assert.True(reloaded);
        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Equal(dates["sq3_simin_first"], dates["sq3_simin_shop"]);
        Assert.Equal(dates["sq3_simin_first"] + 1, dates["sq3_simin_money"]);
        Assert.Equal(lastChapter >= 3, dates.ContainsKey("sq3_simin_score"));
        Assert.Equal(lastChapter == 4, dates.ContainsKey("sq3_simin_essay"));
        Assert.Equal(lastChapter == 4, session.State.MemorialIds.Contains("simin_essay"));
        Assert.Equal(lastChapter < 4, session.State.Story.HasFlag("sq3_simin_ended"));
        // Regardless of ending branch, comm_snack_order is permanently locked once SQ3 concludes.
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_snack_order")!, session.Data));
    }

    [Fact]
    public void SiminVisits_RequireTheSameEveningFollowingDayAndTwoDayFollowupBoundaries()
    {
        var session = CreateSession();
        var shop = session.Data.GetScheduledVisit("sq3_simin_shop")!;
        var followup = session.Data.GetScheduledVisit("sq3_simin_money")!;
        var score = session.Data.GetScheduledVisit("sq3_simin_score")!;
        var essay = session.Data.GetScheduledVisit("sq3_simin_essay")!;

        session.State.Story.SetFlag("sq3_simin_met", 1, 7);
        session.State.Day = 7;
        Assert.False(session.Story.IsEventEligible(shop, session.State, session.Data));
        session.State.Story.RecordEventVisit("sq3_simin_first", 7, completed: true);
        Assert.True(session.Story.IsEventEligible(shop, session.State, session.Data));
        session.State.Story.SetFlag("sq3_snacks_open", 1, 7);
        Assert.False(session.Story.IsEventEligible(followup, session.State, session.Data));

        session.State.Day = 8;
        Assert.False(session.Story.IsEventEligible(shop, session.State, session.Data));
        Assert.True(session.Story.IsEventEligible(followup, session.State, session.Data));
        session.OpenShopForToday();
        Assert.Equal(followup.Id, session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(DayPeriod.Forenoon, session.State.Period);
        Assert.Equal(PhaseMoment.During, session.State.Moment);

        session.State.Day = 9;
        Assert.False(session.Story.IsEventEligible(followup, session.State, session.Data));

        // sq3_simin_score requires minDay: 10 and minDaysAfterEvent: { sq3_simin_money: 2 }
        session.State.Story.RecordEventVisit("sq3_simin_money", 8, completed: true);
        session.State.Story.SetFlag("sq3_candy_gift", 1, 8);
        session.State.Day = 8;
        Assert.False(session.Story.IsEventEligible(score, session.State, session.Data));
        session.State.Day = 9;
        Assert.False(session.Story.IsEventEligible(score, session.State, session.Data));
        session.State.Day = 10;
        Assert.True(session.Story.IsEventEligible(score, session.State, session.Data));

        // sq3_simin_essay requires minDay: 15 and minDaysAfterEvent: { sq3_simin_score: 2 }
        session.State.Story.RecordEventVisit("sq3_simin_score", 10, completed: true);
        session.State.Story.SetFlag("sq3_candy_sale", 1, 10);
        session.State.Day = 10;
        Assert.False(session.Story.IsEventEligible(essay, session.State, session.Data));
        session.State.Day = 14;
        Assert.False(session.Story.IsEventEligible(essay, session.State, session.Data));
        session.State.Day = 15;
        Assert.True(session.Story.IsEventEligible(essay, session.State, session.Data));
    }

    [Fact]
    public void CustomerSlotTrigger_SupportsDayNCustomerK_LastSlot_AndConflictShift()
    {
        // Day 1 with higher-priority unpinned event: Aunt Wang (customerSlot: 1) MUST still be Customer #1!
        var day1Repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        day1Repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "unpinned_day1_high",
            CustomerId = "town_uncle_zhang",
            DialogueId = "main_day9_midgame",
            Priority = 99,
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });
        var day1Session = new GameSession(day1Repo);
        day1Session.StartNewGame(1995);
        day1Session.OpenShopForToday();

        Assert.Equal("main_day1_opening", day1Session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(1, day1Session.State.CurrentVisit?.QueueSlot);
        StepPassivelyOnce(day1Session);
        Assert.Equal("unpinned_day1_high", day1Session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(2, day1Session.State.CurrentVisit?.QueueSlot);

        // Synthetic custom events targeting Slot #3, Last Slot (-1), and colliding on Slot #3
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Clear();
        repo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "slot_3_high",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 90,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 3 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "slot_3_conflict",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 70,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 3 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "slot_last",
                CustomerId = "customer_linan",
                DialogueId = "sq5_linan_day1",
                Priority = 80,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = -1 }
            }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5; // quota = 5
        session.OpenShopForToday();

        var dayVisits = CollectDayVisitsPassively(session);
        Assert.Equal(5, dayVisits.Count);
        Assert.Equal("slot_3_high", dayVisits[2].ScheduledEventId); // 3rd customer (index 2)
        Assert.Equal(3, dayVisits[2].QueueSlot);
        Assert.Equal("slot_3_conflict", dayVisits[3].ScheduledEventId); // shifted to nearest remaining slot #4
        Assert.Equal(4, dayVisits[3].QueueSlot);
        Assert.Equal("slot_last", dayVisits[4].ScheduledEventId); // last customer (-1 -> slot #5)
        Assert.Equal(5, dayVisits[4].QueueSlot);
    }

    [Fact]
    public void MultiDaySideQuest_FlagDelayEventPrereqAndBranchRouting_WorkEndToEnd()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.Arcs.Add(new StoryArcDef
        {
            Id = "sq7",
            Title = "扩展支线测试"
        });

        repo.Dialogues["sq7_part1_dlg"] = DialogueMarkdown.Parse("""
            ---
            id: sq7_part1_dlg
            entry: start
            ---

            ## start
            - speaker: 张叔
            - portrait: town_uncle
            - expression: warm

            帮我带句话给县城的老同学吗？

            ### Choices
            - [答应帮忙] -> yes
              - do: SetFlag sq7_started 1, SetFlag sq7_promised 1
            - [如实婉拒] -> no
              - do: SetFlag sq7_started 1

            ## yes
            - speaker: 张叔
            - portrait: town_uncle
            - expression: smile

            太好了，过两天有信寄来。

            ## no
            - speaker: 张叔
            - portrait: town_uncle
            - expression: neutral

            没关系，改天再聊。
            """);

        repo.Dialogues["sq7_part2_dlg"] = DialogueMarkdown.Parse("""
            ---
            id: sq7_part2_dlg
            entry: router
            ---

            ## router
            - branch: sq7_promised -> promised_entry
            - next: declined_entry

            ## declined_entry
            - speaker: 张叔
            - portrait: town_uncle
            - expression: neutral
            - enter: SetFlag sq7_done 1

            婉拒后的跟进对话。

            ## promised_entry
            - speaker: 张叔
            - portrait: town_uncle
            - expression: smile
            - enter: SetFlag sq7_done 1, AdjustCash +30

            多亏你前两天爽快答应！
            """);

        repo.Mails["sq7_mail"] = new MailDef
        {
            Id = "sq7_mail",
            StoryArcId = "sq7",
            Time = new StoryTimeTriggerDef { MinDay = 1, MinDaysAfterFlag = new() { ["sq7_started"] = 2 } },
            Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "sq7_started" } },
            Sender = "张叔",
            Title = "老同学托我带个话",
            Body = "后天来铺子找你。"
        };

        repo.ScheduledVisits.Clear();
        repo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "sq7_part1",
                StoryArcId = "sq7",
                CustomerId = "town_uncle_zhang",
                DialogueId = "sq7_part1_dlg",
                Priority = 95,
                Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 2, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "sq7_part2",
                StoryArcId = "sq7",
                CustomerId = "town_uncle_zhang",
                DialogueId = "sq7_part2_dlg",
                Priority = 95,
                Time = new StoryTimeTriggerDef
                {
                    MinDay = 3,
                    MaxDay = 10,
                    CustomerSlot = 2,
                    MinDaysAfterEvent = new() { ["sq7_part1"] = 2 }
                },
                Lock = new StoryPrerequisiteLockDef
                {
                    RequiredFlags = new() { "sq7_started" },
                    RequiredCompletedEvents = new() { "sq7_part1" }
                }
            }
        });

        Assert.Empty(GameDataValidator.Validate(repo));

        var session = new GameSession(repo);
        session.StartNewGame(1995);

        // Advance to Day 2
        session.OpenShopForToday();
        FinishDayPassively(session);
        session.ProceedFromSettlement();
        session.EndDay();

        Assert.Equal(2, session.State.Day);
        session.OpenShopForToday();
        Assert.Equal("sq7_part1", session.State.CurrentVisit?.ScheduledEventId);
        session.SelectDialogueChoice(0); // promise -> sets sq7_started & sq7_promised on Day 2
        session.AdvanceDialogue();
        FinishDayPassively(session);
        session.ProceedFromSettlement();
        session.EndDay();

        // Day 3 (only 1 day after flag/event -> MinDaysAfterFlag = 2 and MinDaysAfterEvent = 2 block mail & part2!)
        Assert.Equal(3, session.State.Day);
        Assert.DoesNotContain(session.PressAndMail.GetAvailableMails(session.State, session.Data), m => m.Id == "sq7_mail");
        session.OpenShopForToday();
        var day3Visits = CollectDayVisitsPassively(session);
        Assert.DoesNotContain(day3Visits, v => v.ScheduledEventId == "sq7_part2");
        session.ProceedFromSettlement();
        session.EndDay();

        // Day 4 (2 days after -> sq7_part2 triggers in Slot #2 routing to promised_entry while mail delivery stays disabled!)
        Assert.Equal(4, session.State.Day);
        Assert.Empty(session.PressAndMail.GetAvailableMails(session.State, session.Data));

        session.OpenShopForToday();
        Assert.NotEqual("sq7_part2", session.State.CurrentVisit?.ScheduledEventId);

        // Step past customer #1 to customer #2
        StepPassivelyOnce(session);
        Assert.Equal("sq7_part2", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(2, session.State.CurrentVisit?.QueueSlot);
        Assert.Equal("promised_entry", session.ActiveDialogue?.CurrentNode.Id);
        Assert.Contains("爽快答应", session.ActiveDialogue!.CurrentNode.Text);
    }

    [Fact]
    public void MailReadConditionBranching_RoutesDifferentlyForReadVsUnreadMail()
    {
        const string mailBranchMd = """
            ---
            id: test_mail_read_branch
            entry: start
            ---

            ## start
            - speaker: 张叔
            - portrait: town_uncle
            - branch: mail_read:mail_father_day1 -> after_read
            - next: unread_fallback

            进门先问一声。

            ## after_read
            - speaker: 张叔
            - portrait: town_uncle

            你已经看过你爷爷留下的那封信了。

            ## unread_fallback
            - speaker: 张叔
            - portrait: town_uncle

            抽空记得拆开桌上的信看看。
            """;

        // 1. Unread mail -> falls back cleanly to unread_fallback
        var unreadSession = CreateSession(1995);
        unreadSession.Data.Dialogues["test_mail_read_branch"] = DialogueMarkdown.Parse(mailBranchMd);
        var unreadNotes = new List<SessionNotification>();
        var unreadDlg = unreadSession.Narrative.StartDialogue("test_mail_read_branch", unreadSession.State, unreadSession.Data, unreadNotes);
        Assert.NotNull(unreadDlg);
        Assert.True(unreadSession.Narrative.Advance(unreadDlg!, unreadSession.State, unreadSession.Data, unreadNotes));
        Assert.Equal("unread_fallback", unreadDlg.CurrentNode.Id);

        // 2. Recorded ReadMailIds on StoryState -> branches to after_read
        var readSession = CreateSession(1995);
        readSession.Data.Dialogues["test_mail_read_branch"] = DialogueMarkdown.Parse(mailBranchMd);
        readSession.Story.OnMailRead(readSession.Data.GetMail("mail_father_day1")!, readSession.State);
        var readNotes = new List<SessionNotification>();
        var readDlg = readSession.Narrative.StartDialogue("test_mail_read_branch", readSession.State, readSession.Data, readNotes);
        Assert.NotNull(readDlg);
        Assert.True(readSession.Narrative.Advance(readDlg!, readSession.State, readSession.Data, readNotes));
        Assert.Equal("after_read", readDlg.CurrentNode.Id);
    }

    [Fact]
    public void SiminEdgeCases_FullWarehouseDelivery_CashCliff_DeclineWithStock_AndDay6RadioDoesNotLockOutSq1()
    {
        // 1. Full warehouse + occupied counter on morning comm_snack_order auto-delivery
        var fullSession = CreateSession(1995);
        fullSession.State.Day = 5;
        fullSession.State.Cash = 200;
        fullSession.Story.ExecuteActions(
            new[] { new DialogueActionDef { Type = DialogueActionType.UnlockCommission, Target = "comm_snack_order" } },
            fullSession.State,
            fullSession.Data,
            new List<SessionNotification>());
        Assert.True(fullSession.StartCommission("comm_snack_order").Success);
        // Fill all 30 cells + counter before Day 6 morning auto-delivery
        fullSession.State.WarehouseItems.Clear();
        for (int y = 0; y < fullSession.State.WarehouseHeight; y++)
        {
            for (int x = 0; x < fullSession.State.WarehouseWidth; x++)
            {
                Assert.True(fullSession.Economy.TryAddItemToWarehouse(fullSession.State, fullSession.Data, "enamel_mug", out _, x, y).Success);
            }
        }
        fullSession.State.CounterItem = new CounterItem
        {
            InstanceId = fullSession.Economy.NextInstanceId(fullSession.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        fullSession.OpenShopForToday();
        FinishDayPassively(fullSession);
        fullSession.ProceedFromSettlement();
        fullSession.EndDay();

        // Day 6 morning: item left on counter overnight was stolen by a dog; commission is still blocked by full 30-cell warehouse (not lost!) and lollipops are not yet in inventory.
        Assert.Equal(6, fullSession.State.Day);
        Assert.Null(fullSession.State.CounterItem);
        Assert.Contains("铁盒奶糖", fullSession.State.TodayLedger.StolenCounterItems);
        var pendingSnack = Assert.Single(fullSession.GetReadyToClaimCommissions(), c => c.RecipeId == "comm_snack_order");
        Assert.Equal(0, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // Verify PendingDeliveryItemIds interaction: if a lollipop sits in PendingDeliveryItemIds, requireItem: lollipop is satisfied and consumes it cleanly.
        fullSession.State.PendingDeliveryItemIds.Add("lollipop");
        Assert.Equal(1, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));
        var pendingNotes = new List<SessionNotification>();
        var pendingDlg = fullSession.Narrative.StartDialogue("sq3_simin_money", fullSession.State, fullSession.Data, pendingNotes);
        Assert.NotNull(pendingDlg);
        Assert.True(fullSession.Narrative.Advance(pendingDlg!, fullSession.State, fullSession.Data, pendingNotes));
        Assert.True(fullSession.Narrative.Advance(pendingDlg, fullSession.State, fullSession.Data, pendingNotes));
        Assert.True(pendingDlg.Choices[0].IsAvailable);
        Assert.True(fullSession.Narrative.SelectChoice(pendingDlg, 0, fullSession.State, fullSession.Data, pendingNotes));
        while (fullSession.Narrative.Advance(pendingDlg, fullSession.State, fullSession.Data, pendingNotes)) { }
        Assert.Empty(fullSession.State.PendingDeliveryItemIds);
        Assert.Equal(0, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // Free 1 warehouse slot (plus empty counter slot) -> claiming blocked comm_snack_order delivers both lollipops!
        Assert.True(fullSession.DiscardWarehouseItem(fullSession.State.WarehouseItems[0].InstanceId).Success);
        Assert.True(fullSession.ClaimCommission(pendingSnack.InstanceId).Success);
        Assert.Equal(2, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // 2. Cash cliff at closing scene (Cash = utility + 1 before utility):
        //    Case A: ordering comm_snack_order (-¥2) then utility (-¥utility -> -¥1) triggers Bankruptcy.
        var cliffOrder = CreateSession(1995);
        int cliffUtil = cliffOrder.Data.Config.DailyUtilityCost;
        cliffOrder.State.Day = 5;
        cliffOrder.State.Cash = cliffUtil + 1;
        cliffOrder.State.Phase = GamePhase.CustomerServe;
        cliffOrder.State.DayQuota = 5;
        cliffOrder.State.TodayLedger.CustomersServed = 5;
        cliffOrder.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "d5_closing",
            QueueSlot = 6,
            ScheduledEventId = "sq3_simin_shop",
            StoryArcId = "sq3",
            CustomerId = "npc_male_001",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_shop"
        };
        cliffOrder.LoadState(cliffOrder.State);
        cliffOrder.AdvanceDialogue(); // start -> supplier
        cliffOrder.AdvanceDialogue(); // supplier -> hobby
        Assert.True(cliffOrder.ActiveDialogue!.Choices[0].IsAvailable);
        cliffOrder.SelectDialogueChoice(0); // -¥2 -> ¥24, pauses at Closing.Before awaiting CloseShopForToday
        Assert.True(cliffOrder.IsAwaitingCloseShop);
        cliffOrder.CloseShopForToday(); // enters ClosingSettlement (-¥25 -> -¥1)
        Assert.Equal(GamePhase.ClosingSettlement, cliffOrder.State.Phase);
        Assert.Equal(-1, cliffOrder.State.Cash);
        cliffOrder.ProceedFromSettlement();
        Assert.Equal(GamePhase.Bankruptcy, cliffOrder.State.Phase);

        //    Case B: declining at Cash = utility + 1 keeps utility + 1 -> utility (-¥utility -> ¥1), sets sq3_snacks_declined, locks comm_snack_order, and survives!
        var cliffDecline = CreateSession(1995);
        cliffDecline.State.Day = 5;
        cliffDecline.State.Cash = cliffDecline.Data.Config.DailyUtilityCost + 1;
        cliffDecline.State.Phase = GamePhase.CustomerServe;
        cliffDecline.State.DayQuota = 5;
        cliffDecline.State.TodayLedger.CustomersServed = 5;
        cliffDecline.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "d5_closing",
            QueueSlot = 6,
            ScheduledEventId = "sq3_simin_shop",
            StoryArcId = "sq3",
            CustomerId = "npc_male_001",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_shop"
        };
        cliffDecline.LoadState(cliffDecline.State);
        cliffDecline.AdvanceDialogue(); // start -> supplier
        cliffDecline.AdvanceDialogue(); // supplier -> hobby
        cliffDecline.SelectDialogueChoice(1); // decline
        Assert.True(cliffDecline.IsAwaitingCloseShop);
        cliffDecline.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, cliffDecline.State.Phase);
        Assert.Equal(1, cliffDecline.State.Cash);
        Assert.True(cliffDecline.State.Story.HasFlag("sq3_snacks_declined"));
        Assert.False(cliffDecline.Commissions.IsUnlocked(cliffDecline.State, cliffDecline.Data.GetCommission("comm_snack_order")!, cliffDecline.Data));
        cliffDecline.ProceedFromSettlement();
        Assert.True(cliffDecline.IsAwaitingEndDay);
        cliffDecline.EndDay();
        Assert.Equal(GamePhase.MorningBriefing, cliffDecline.State.Phase);
        Assert.Equal(6, cliffDecline.State.Day);

        // 3. Choosing decline in sq3_simin_money while holding 2 lollipops ends SQ3 without consuming lollipops and locks comm_snack_order.
        var declineWithStock = CreateSession(1995);
        declineWithStock.Story.ExecuteActions(
            new[] { new DialogueActionDef { Type = DialogueActionType.UnlockCommission, Target = "comm_snack_order" } },
            declineWithStock.State,
            declineWithStock.Data,
            new List<SessionNotification>());
        Assert.True(declineWithStock.Economy.TryAddItemToWarehouse(declineWithStock.State, declineWithStock.Data, "lollipop", out _).Success);
        Assert.True(declineWithStock.Economy.TryAddItemToWarehouse(declineWithStock.State, declineWithStock.Data, "lollipop", out _).Success);
        var dwsNotes = new List<SessionNotification>();
        var dwsDlg = declineWithStock.Narrative.StartDialogue("sq3_simin_money", declineWithStock.State, declineWithStock.Data, dwsNotes);
        Assert.NotNull(dwsDlg);
        Assert.True(declineWithStock.Narrative.Advance(dwsDlg!, declineWithStock.State, declineWithStock.Data, dwsNotes));
        Assert.True(declineWithStock.Narrative.Advance(dwsDlg, declineWithStock.State, declineWithStock.Data, dwsNotes));
        Assert.True(dwsDlg.Choices[0].IsAvailable);
        Assert.True(declineWithStock.Narrative.SelectChoice(dwsDlg, 1, declineWithStock.State, declineWithStock.Data, dwsNotes));
        Assert.True(declineWithStock.Narrative.Advance(dwsDlg, declineWithStock.State, declineWithStock.Data, dwsNotes));
        Assert.True(declineWithStock.State.Story.HasFlag("sq3_simin_ended"));
        Assert.False(declineWithStock.State.Story.HasFlag("sq3_candy_gift"));
        Assert.Equal(2, declineWithStock.Economy.GetItemCount(declineWithStock.State, "lollipop"));
        Assert.False(declineWithStock.Commissions.IsUnlocked(declineWithStock.State, declineWithStock.Data.GetCommission("comm_snack_order")!, declineWithStock.Data));

        // 4. Regression: Day 5 Simin (sq3_simin_money on Day 6) + SQ2 baijiu visits on Days 2 & 4
        //    must NOT lock out sq1_stage_1..sq1_stage_5 across Days 1, 3, 5, 7, 9!
        var day6Session = CreateSession(1995);
        day6Session.State.Cash = 500;
        var sq1Days = new Dictionary<string, int>();
        var sq2Days = new Dictionary<string, int>();
        var day6Events = new HashSet<string>(StringComparer.Ordinal);

        while (day6Session.State.Day <= 10 && day6Session.State.Phase != GamePhase.Bankruptcy)
        {
            if (day6Session.State.Phase == GamePhase.MorningBriefing)
            {
                if (day6Session.Economy.GetItemCount(day6Session.State, "baijiu") == 0 &&
                    day6Session.Commissions.CanStartCommission(day6Session.State, day6Session.Data, "comm_baijiu_restock").Success &&
                    !day6Session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_baijiu_restock"))
                {
                    Assert.True(day6Session.StartCommission("comm_baijiu_restock").Success);
                }
                day6Session.OpenShopForToday();
            }
            else if (day6Session.IsAwaitingCloseShop)
            {
                day6Session.CloseShopForToday();
            }
            else if (day6Session.IsInPostTradeDialogue)
            {
                day6Session.AdvancePostTradeDialogue();
            }
            else if (day6Session.State.Phase == GamePhase.CustomerServe)
            {
                var v = day6Session.State.CurrentVisit!;
                if (v.ScheduledEventId is not null)
                {
                    if (v.ScheduledEventId.StartsWith("sq1_stage_", StringComparison.Ordinal))
                    {
                        sq1Days[v.ScheduledEventId] = day6Session.State.Day;
                    }
                    if (v.ScheduledEventId.StartsWith("sq2_du_stage_", StringComparison.Ordinal))
                    {
                        sq2Days[v.ScheduledEventId] = day6Session.State.Day;
                    }
                    if (day6Session.State.Day == 6)
                    {
                        day6Events.Add(v.ScheduledEventId);
                    }
                }
                if (v.Kind == VisitKind.StoryDialogue && day6Session.ActiveDialogue is not null)
                {
                    if (day6Session.ActiveDialogue.Choices.Count > 0)
                    {
                        var firstAvail = day6Session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                        day6Session.SelectDialogueChoice(firstAvail.Index);
                    }
                    else
                    {
                        day6Session.AdvanceDialogue();
                    }
                }
                else
                {
                    day6Session.DeclineCurrentTrade();
                }
            }
            else if (day6Session.State.Phase == GamePhase.ClosingSettlement)
            {
                if (day6Session.State.Day == 10) break;
                day6Session.ProceedFromSettlement();
            }
            else if (day6Session.IsAwaitingEndDay)
            {
                day6Session.EndDay();
            }
            else if (day6Session.State.Phase == GamePhase.AfterHours && day6Session.ActiveDialogue is not null)
            {
                if (day6Session.ActiveDialogue.Choices.Count > 0)
                {
                    var firstAvail = day6Session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                    day6Session.SelectDialogueChoice(firstAvail.Index);
                }
                else
                {
                    day6Session.AdvanceDialogue();
                }
            }
        }

        Assert.Equal(1, sq1Days["sq1_stage_1"]);
        Assert.Equal(3, sq1Days["sq1_stage_2"]);
        Assert.Equal(5, sq1Days["sq1_stage_3"]);
        Assert.Equal(7, sq1Days["sq1_stage_4"]);
        Assert.Equal(9, sq1Days["sq1_stage_5"]);
        Assert.Equal(4, sq2Days["sq2_du_stage_1"]);
        Assert.Equal(6, sq2Days["sq2_du_stage_2"]);
        Assert.Contains("sq3_simin_money", day6Events);
        Assert.True(day6Session.State.Story.HasFlag("sq1_stage_5"));
        Assert.True(day6Session.State.Story.HasFlag("sq2_stage_2"));
        Assert.True(day6Session.State.Story.HasFlag("sq3_candy_gift"));
    }

    [Fact]
    public void SilentRouterNode_AndRouterCycleGuard_ExecuteSafelyWithoutInfiniteLoop()
    {
        var session = CreateSession(1995);
        session.State.Story.SetFlag("sq1_stage_1", 1, 1);
        session.Data.Dialogues["silent_router_test"] = new DialogueGraphDef
        {
            Id = "silent_router_test",
            EntryNodeId = "router",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["router"] = new()
                {
                    Id = "router",
                    Text = "",
                    Branches = new() { new DialogueBranchDef { Condition = "sq1_stage_1", NextNodeId = "routed" } },
                    NextNodeId = "fallback"
                },
                ["routed"] = new() { Id = "routed", Speaker = "纪叔", Text = "自动路由成功。" },
                ["fallback"] = new() { Id = "fallback", Speaker = "纪叔", Text = "兜底节点。" }
            }
        };

        var notes = new List<SessionNotification>();
        var active = session.Narrative.StartDialogue("silent_router_test", session.State, session.Data, notes);
        Assert.NotNull(active);
        Assert.Equal("routed", active!.CurrentNode.Id);

        // Synthetic router cycle terminates cleanly without trapping UI on a blank node or double-running OnEnterActions
        session.Data.Dialogues["router_cycle_test"] = new DialogueGraphDef
        {
            Id = "router_cycle_test",
            EntryNodeId = "a",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["a"] = new()
                {
                    Id = "a",
                    Text = "",
                    OnEnterActions = new() { new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "cycle_a_entered", Amount = 1 } },
                    NextNodeId = "b"
                },
                ["b"] = new() { Id = "b", Text = "", NextNodeId = "a" }
            }
        };
        var cyclic = session.Narrative.StartDialogue("router_cycle_test", session.State, session.Data, notes);
        Assert.Null(cyclic);
        Assert.Equal(1, session.State.Story.GetFlag("cycle_a_entered"));
    }

    [Fact]
    public void Full15DayPlaythrough_KeepsPressAndMailDisabledWhileSq5TriggersCleanly()
    {
        var session = CreateSession(2026);
        int guard = 0;
        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               guard++ < 5000)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                if (session.State.CounterItem is not null)
                {
                    session.TryStoreCounterItemInWarehouse();
                }
                session.ReadTodayPaper();
                Assert.Empty(session.State.Story.TodayTopics);
                Assert.Empty(session.State.Story.DeliveredMailDays);
                session.OpenShopForToday();
            }
            else if (session.IsAwaitingCloseShop)
            {
                session.CloseShopForToday();
            }
            else if (session.IsInPostTradeDialogue)
            {
                session.AdvancePostTradeDialogue();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                Assert.NotEqual("customer_reader_chen", visit.CustomerId);
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var choice = session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                        session.SelectDialogueChoice(choice.Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }
                }
                else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
                {
                    if (!TryStageAndSellItem(session, visit.RequestItemId))
                    {
                        session.DeclineCurrentTrade();
                    }
                }
                else if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
                {
                    if (session.State.CounterItem is not null)
                    {
                        session.TryStoreCounterItemInWarehouse();
                    }
                    var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
                    if (session.State.CounterItem is null &&
                        session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _) &&
                        session.State.Cash - visit.FixedPrice >= 40)
                    {
                        if (session.BuyFromCurrentCustomer().Success &&
                            session.State.Phase is GamePhase.CustomerServe or GamePhase.MorningBriefing)
                        {
                            session.TryStoreCounterItemInWarehouse();
                        }
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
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
            else if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
            else if (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    session.SelectDialogueChoice(session.ActiveDialogue.Choices.First(c => c.IsAvailable).Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.True(session.State.Story.HasFlag("sq5_city_1"));
        Assert.Empty(session.State.Story.DeliveredMailDays);
    }

    [Fact]
    public void TopicExpiryUrgency_PreventsLastChanceTopicEventFromBeingSqueezedOutOnDay12()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Dialogues["test_colortv_dlg"] = new DialogueGraphDef
        {
            Id = "test_colortv_dlg",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new() { Id = "start", Speaker = "张叔", PortraitKey = "town_uncle", Text = "百货大楼运来彩电了。" }
            }
        };
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "test_colortv_last_chance",
            CustomerId = "town_uncle_zhang",
            DialogueId = "test_colortv_dlg",
            Priority = 77,
            Time = new StoryTimeTriggerDef { MinDay = 12, MaxDay = 15 },
            Lock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { "color_tv" } }
        });
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 12; // quota = 6, maxStoryPerDay = 3
        session.State.Story.RecordEventVisit("sq1_stage_5", 9, completed: true);
        session.State.Story.SetFlag("sq1_stage_5", 1, 9);
        session.State.Story.RecordEventVisit("sq2_du_stage_2", 6, completed: true);
        session.State.Story.SetFlag("sq2_stage_2", 1, 6);
        session.State.Story.SetFlag("sq3_candy_gift", 1, 9);
        session.State.Story.RecordEventVisit("sq3_simin_money", 9, completed: true);

        session.OpenShopForToday();
        session.State.Story.TodayTopics.Add("color_tv");

        var day12Visits = CollectDayVisitsPassively(session);

        Assert.Contains(day12Visits, v => v.ScheduledEventId == "sq2_du_stage_3"); // maxDay=12 -> last chance today!
        Assert.Contains(day12Visits, v => v.ScheduledEventId == "test_colortv_last_chance");
    }

    [Fact]
    public void SoftLockGuards_AllLockedChoicesFallback_AndCompleteOnFlagsPreventsOneShotBurn()
    {
        // 1. Runtime soft-lock prevention when ALL choices are resource-locked
        var session = CreateSession(1995);
        session.State.Cash = 0;
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.MemorialItems.Clear();
        session.Data.Dialogues["locked_choices_test"] = new DialogueGraphDef
        {
            Id = "locked_choices_test",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "测试",
                    Text = "全禁用选项测试",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new() { Text = "花 ¥500", RequireMinCash = 500 },
                        new() { Text = "交出收音机", RequireItemId = "working_radio" }
                    }
                }
            }
        };

        var notes = new List<SessionNotification>();
        var active = session.Narrative.StartDialogue("locked_choices_test", session.State, session.Data, notes);
        Assert.NotNull(active);
        Assert.Equal(3, active!.Choices.Count); // 2 unavailable + 1 emergency fallback
        Assert.False(active.Choices[0].IsAvailable);
        Assert.False(active.Choices[1].IsAvailable);
        Assert.True(active.Choices[2].IsAvailable);
        Assert.True(active.Choices[2].IsFallback);

        bool staysOpen = session.Narrative.SelectChoice(active, 2, session.State, session.Data, notes);
        Assert.False(staysOpen);

        // 2. SQ2 sq2_du_stage_1 uses CompleteOnFlags -> declining 'no_stock' does NOT permanently burn it!
        var sq2Session = CreateSession(1995);
        sq2Session.State.Cash = 200;
        sq2Session.State.Day = 4;

        sq2Session.OpenShopForToday();

        while (sq2Session.State.Phase == GamePhase.CustomerServe &&
               sq2Session.State.CurrentVisit?.ScheduledEventId != "sq2_du_stage_1")
        {
            StepPassivelyOnce(sq2Session);
        }

        Assert.Equal("sq2_du_stage_1", sq2Session.State.CurrentVisit?.ScheduledEventId);
        var duVisit = sq2Session.State.CurrentVisit;

        // Player clicks choice 1 ("no_stock", declining to sell right now)
        sq2Session.SelectDialogueChoice(1);
        int duGuard = 0;
        while (ReferenceEquals(sq2Session.State.CurrentVisit, duVisit) &&
               sq2Session.ActiveDialogue is not null &&
               duGuard++ < 10)
        {
            sq2Session.AdvanceDialogue();
        }
        Assert.False(sq2Session.State.Story.HasFlag("sq2_stage_1"));
        Assert.False(sq2Session.State.Story.HasCompletedEvent("sq2_du_stage_1"));

        FinishDayPassively(sq2Session);
        sq2Session.ProceedFromSettlement();
        sq2Session.EndDay();

        // Day 5 (after 1-day cooldown): sq2_du_stage_1 is STILL available so player isn't soft-locked!
        Assert.Equal(5, sq2Session.State.Day);
        sq2Session.OpenShopForToday();
        var day5Visits = CollectDayVisitsPassively(sq2Session);
        Assert.Contains(day5Visits, v => v.ScheduledEventId == "sq2_du_stage_1");
    }

    [Fact]
    public void V5Save_RoundTripsStoryState_RejectsPreV5_AndResumesMidDialogueWithoutReExecutingOnEnter()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shopkeeper_v5_resume_{Guid.NewGuid():N}");
        var savesDir = Path.Combine(tempRoot, "saves");
        Directory.CreateDirectory(savesDir);

        try
        {
            var store = new SaveSlotStore(savesDir);
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

            // 1. Pre-v5 save (e.g. Version 2 / Version 4) is strictly rejected without migration.
            const string v4LegacyJson = """
                {
                  "Version": 4,
                  "State": {
                    "Day": 6,
                    "Phase": "MorningBriefing",
                    "Cash": 240
                  }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_1"), v4LegacyJson);
            Assert.Null(store.LoadSlot("slot_1"));
            var rejectedSlot = store.GetSlot("slot_1");
            Assert.True(rejectedSlot.IsCorrupted);
            Assert.True(rejectedSlot.IsIncompatibleVersion);

            // 2. Valid v5 save round-trips StoryState cleanly with Version == 5.
            var session = new GameSession(repo);
            session.StartNewGame(1995);
            session.State.Day = 6;
            session.State.Cash = 240;
            session.State.Story.ReadMailIds.Add("mail_father_day1");
            session.State.Story.RecordEventVisit("sq2_du_stage_1", 2, completed: true);
            store.SaveManual(2, session.State);

            var rawV5 = File.ReadAllText(store.GetSlotFilePath("slot_2"));
            using (var doc = JsonDocument.Parse(rawV5))
            {
                Assert.Equal(5, doc.RootElement.GetProperty("Version").GetInt32());
                Assert.Equal(SaveSlotFile.CurrentVersion, doc.RootElement.GetProperty("Version").GetInt32());
            }
            var roundTripped = store.LoadSlot("slot_2");
            Assert.NotNull(roundTripped);
            Assert.Contains("mail_father_day1", roundTripped!.Story.ReadMailIds);
            Assert.True(roundTripped.Story.HasCompletedEvent("sq2_du_stage_1"));

            // 3. Version 5 save paused mid-dialogue on a node with OnEnterActions resumes without re-executing OnEnter.
            repo.Dialogues["v5_onenter_resume_dlg"] = new DialogueGraphDef
            {
                Id = "v5_onenter_resume_dlg",
                EntryNodeId = "start",
                Nodes = new Dictionary<string, DialogueNodeDef>
                {
                    ["start"] = new()
                    {
                        Id = "start",
                        Speaker = "王婶",
                        Text = "开场",
                        NextNodeId = "reward_node"
                    },
                    ["reward_node"] = new()
                    {
                        Id = "reward_node",
                        Speaker = "王婶",
                        Text = "已经领过一次奖励。",
                        OnEnterActions = new()
                        {
                            new DialogueActionDef { Type = DialogueActionType.AdjustCash, Amount = 25 },
                            new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "v5_resume_counter", Amount = 1 }
                        }
                    }
                }
            };
            var midState = new GameState
            {
                Day = 6,
                Phase = GamePhase.CustomerServe,
                Cash = 275,
                DayQuota = 6,
                ActiveDialogueNodeId = "reward_node",
                CurrentVisit = new CustomerVisit
                {
                    VisitId = "d6_v1",
                    QueueSlot = 1,
                    ScheduledEventId = "sq2_du_stage_1",
                    CustomerId = "town_aunt_wang",
                    Kind = VisitKind.StoryDialogue,
                    DialogueId = "v5_onenter_resume_dlg"
                }
            };
            midState.Story.SetFlag("v5_resume_counter", 1, 6);

            store.SaveManual(3, midState);
            var loadedMid = store.LoadSlot("slot_3");
            Assert.NotNull(loadedMid);

            var midSession = new GameSession(repo);
            midSession.LoadState(loadedMid!);
            Assert.Equal("reward_node", midSession.ActiveDialogue?.CurrentNode.Id);
            Assert.Equal("sq2_du_stage_1", midSession.State.CurrentVisit?.ScheduledEventId);
            Assert.Equal("王婶", midSession.State.CurrentVisit?.DisplayName);
            Assert.Equal(275, midSession.State.Cash);
            Assert.Equal(1, midSession.State.Story.GetFlag("v5_resume_counter"));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void GameDataValidator_DetectsStaticStoryBugsAndMarkdownRoundTripsBranchSyntax()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        // Inject multiple static bugs: duplicate event, unreachable topic, temporal contradiction,
        // unknown flag producer, never-unlocked commission, soft-lock choice node, unreachable node & cycle
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "main_day1_opening", // duplicate!
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 1 }
        });
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "bad_schedule_event",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 5 },
            Lock = new StoryPrerequisiteLockDef
            {
                RequiredFlags = new() { "ghost_never_set_flag" },
                RequiredTodayTopics = new() { "color_tv" }, // color_tv is only on Day 12, outside Days 2..5!
                RequiredCompletedEvents = new() { "main_day20_inheritance" } // Day 15 > maxDay 5!
            }
        });
        repo.Commissions["never_unlocked_comm"] = new CommissionRecipeDef
        {
            Id = "never_unlocked_comm",
            Title = "未解锁委托",
            CraftsmanName = "测试",
            Fee = 5,
            LeadDays = 1,
            OutputItemId = "enamel_mug",
            OutputQuantity = 1,
            UnlockedByDefault = false
        };
        repo.Dialogues["bad_graph_checks"] = new DialogueGraphDef
        {
            Id = "bad_graph_checks",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Text = "有软锁风险",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new() { Text = "只给有钱人", RequireMinCash = 999, NextNodeId = "loop_a" }
                    }
                },
                ["loop_a"] = new() { Id = "loop_a", Text = "死循环A", NextNodeId = "loop_b" },
                ["loop_b"] = new() { Id = "loop_b", Text = "死循环B", NextNodeId = "loop_a" },
                ["orphan"] = new() { Id = "orphan", Text = "孤岛节点" }
            }
        };

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("Duplicate scheduled visit id 'main_day1_opening'"));
        Assert.Contains(errors, e => e.Contains("ghost_never_set_flag"));
        Assert.Contains(errors, e => e.Contains("color_tv") && e.Contains("Days 2..5"));
        Assert.Contains(errors, e => e.Contains("main_day20_inheritance") && e.Contains("temporally impossible"));
        Assert.Contains(errors, e => e.Contains("never_unlocked_comm") && e.Contains("never unlocked"));
        Assert.Contains(errors, e => e.Contains("soft-lock risk"));
        Assert.Contains(errors, e => e.Contains("orphan") && e.Contains("unreachable"));
        Assert.Contains(errors, e => e.Contains("loop_a") && e.Contains("infinite dialogue cycle"));

        // Verify Markdown round-trip of active branch & choice syntax
        const string extendedMd = """
            ---
            id: ext_syntax_test
            entry: start
            ---

            ## start
            - speaker: 丰菜甲
            - portrait: t3
            - expression: warm
            - enter: UnlockCommission comm_snack_order
            - branch: sq3_candy_gift -> branch_a
            - next: end_node

            主线入口台词。

            ## branch_a
            - speaker: 丰菜甲
            - portrait: t3
            - expression: smile

            分支节点。

            ### Choices
            - [递出棒棒糖] -> end_node
              - requireItem: lollipop
              - requireMinCash: 5
              - do: TakePlayerItem lollipop 1, AdjustCash -5
            - [结束]

            ## end_node
            - speaker: 丰菜甲
            - portrait: t3

            结束。
            """;

        var parsed = DialogueMarkdown.Parse(extendedMd);
        Assert.Single(parsed.Nodes["start"].Branches);
        Assert.Equal("branch_a", parsed.Nodes["start"].Branches[0].NextNodeId);
        Assert.Equal("sq3_candy_gift", parsed.Nodes["start"].Branches[0].Condition);

        var c0 = parsed.Nodes["branch_a"].Choices[0];
        Assert.Equal("lollipop", c0.RequireItemId);
        Assert.Equal(5, c0.RequireMinCash);

        var formatted = DialogueMarkdown.Format(parsed);
        var reparsed = DialogueMarkdown.Parse(formatted);
        Assert.Equal(JsonSerializer.Serialize(parsed), JsonSerializer.Serialize(reparsed));
    }

    [Fact]
    public void StoryRulesOverlay_MergesAdditivelyWithoutWipingBaseArcs()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        int baseArcCount = repo.StoryRules.Arcs.Count;
        int baseDirectiveCount = repo.StoryRules.ItemDirectives.Count;

        var tempDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_rules_overlay_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(
                Path.Combine(tempDir, "story_rules.json"),
                """
                {
                  "arcs": [
                    { "id": "sq6", "title": "支线六 · 遗落的信件" }
                  ],
                  "itemDirectives": [
                    { "id": "sq6_lamp_boost", "storyArcId": "sq6", "itemId": "kerosene_lamp", "boostMinDay": 5, "boostMaxDay": 15, "boostChance": 0.3 }
                  ]
                }
                """);

            repo.ApplyDirectoryOverlay(tempDir);

            Assert.Equal(baseArcCount + 1, repo.StoryRules.Arcs.Count);
            Assert.Contains(repo.StoryRules.Arcs, a => a.Id == "sq1");
            Assert.Contains(repo.StoryRules.Arcs, a => a.Id == "sq6");
            Assert.Equal(baseDirectiveCount + 1, repo.StoryRules.ItemDirectives.Count);
            Assert.Contains(repo.StoryRules.ItemDirectives, d => d.Id == "craft_broken_radio_supply");
            Assert.Contains(repo.StoryRules.ItemDirectives, d => d.Id == "sq2_baijiu_supply");
            Assert.Contains(repo.StoryRules.ItemDirectives, d => d.Id == "sq4_wooden_toy_supply");
            Assert.Contains(repo.StoryRules.ItemDirectives, d => d.Id == "sq6_lamp_boost");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void RelativeDelayTriggers_RejectWhenPrerequisiteMissing()
    {
        var session = CreateSession(1995);
        session.State.Day = 5;

        // 1. MinDaysAfterEvent MUST reject when event has never completed
        var afterEvtTime = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MinDaysAfterEvent = new() { ["sq3_simin_first"] = 2 }
        };
        Assert.False(session.Story.EvaluateTimeTrigger(afterEvtTime, null, session.State));

        session.State.Story.RecordEventVisit("sq3_simin_first", 4, completed: true);
        Assert.False(session.Story.EvaluateTimeTrigger(afterEvtTime, null, session.State)); // 5 - 4 < 2
        session.State.Day = 6;
        Assert.True(session.Story.EvaluateTimeTrigger(afterEvtTime, null, session.State)); // 6 - 4 >= 2

        // 2. MinDaysAfterFlag MUST reject when flag is not set
        var afterFlagTime = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MinDaysAfterFlag = new() { ["sq3_candy_sale"] = 1 }
        };
        Assert.False(session.Story.EvaluateTimeTrigger(afterFlagTime, null, session.State));
        session.State.Story.SetFlag("sq3_candy_sale", 1, 6);
        Assert.False(session.Story.EvaluateTimeTrigger(afterFlagTime, null, session.State)); // same day
        session.State.Day = 7;
        Assert.True(session.Story.EvaluateTimeTrigger(afterFlagTime, null, session.State));
    }

    [Fact]
    public void MailDeliveryDay_ComputesAccurateDisplayDayFromRecordedStateWhileAutoDeliveryIsDisabled()
    {
        var session = CreateSession(1995);
        var yyMail = session.Data.GetMail("mail_yy_toy_thanks_day10")!;

        session.State.Day = 15;
        session.State.Story.AddFlag("sq4_toy_sales", 1, 15);
        Assert.Equal(0, session.Story.SyncDeliveredMails(session.State, session.Data));
        Assert.Empty(session.PressAndMail.GetAvailableMails(session.State, session.Data));

        // Fallback display day uses mail.Time.MinDay when undelivered, and exact stamped day when recorded.
        Assert.Equal(10, session.PressAndMail.GetMailDisplayDay(session.State, yyMail));
        session.Story.OnMailRead(yyMail, session.State);
        Assert.Equal(15, session.PressAndMail.GetMailDisplayDay(session.State, yyMail));
    }

    [Fact]
    public void ConditionExpressions_SupportLiteralsFailClosed_AndValidatorCatchesExpressionAndCycleBugs()
    {
        var session = CreateSession(1995);
        session.State.Story.SetFlag("sq3_candy_gift", 1, 4);

        // Boolean literals (also emitted by DialogueMarkdown.Format for empty branches)
        Assert.True(session.Story.EvaluateConditionExpression("true", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("false", session.State, session.Data));
        Assert.True(session.Story.EvaluateConditionExpression("!false & true", session.State, session.Data));

        // Malformed expressions and removed prefixes fail closed at runtime
        Assert.False(session.Story.EvaluateConditionExpression("sq3_candy_gift &", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("(sq3_candy_gift", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("sq3_candy_gift) & true", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("var:route_key==cash", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("quest:sq4>=1", session.State, session.Data));

        // Static validator catches condition syntax/reference errors, parity impossibility, cycles, and directive errors
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Dialogues["cond_validation_test"] = new DialogueGraphDef
        {
            Id = "cond_validation_test",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Text = "分支条件校验测试",
                    Branches = new()
                    {
                        new DialogueBranchDef { Condition = "(sq3_candy_gift", NextNodeId = "end" },
                        new DialogueBranchDef { Condition = "var:route_key==cash", NextNodeId = "end" },
                        new DialogueBranchDef { Condition = "quest:sq4>=1", NextNodeId = "end" },
                        new DialogueBranchDef { Condition = "event:missing_evt | mail_read:missing_mail | item:missing_item>=1", NextNodeId = "end" },
                        new DialogueBranchDef { Condition = "unlocked:never_unlocked_cond | ghost_cond_flag", NextNodeId = "end" }
                    },
                    NextNodeId = "end"
                },
                ["end"] = new() { Id = "end", Text = "结束" }
            }
        };
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "parity_impossible_evt",
            CustomerId = "town_aunt_wang",
            DialogueId = "cond_validation_test",
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, EvenDaysOnly = true }
        });
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "cyclic_evt_1",
            CustomerId = "town_aunt_wang",
            DialogueId = "cond_validation_test",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 10 },
            Lock = new StoryPrerequisiteLockDef { RequiredCompletedEvents = new() { "cyclic_evt_2" } }
        });
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "cyclic_evt_2",
            CustomerId = "town_aunt_wang",
            DialogueId = "cond_validation_test",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 10 },
            Lock = new StoryPrerequisiteLockDef { RequiredCompletedEvents = new() { "cyclic_evt_1" } }
        });
        repo.Mails["temporal_impossible_mail"] = new MailDef
        {
            Id = "temporal_impossible_mail",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 3 },
            Lock = new StoryPrerequisiteLockDef
            {
                RequiredCompletedEvents = new() { "main_day20_inheritance" } // Day 15 > MaxDay 3!
            },
            Sender = "测",
            Title = "测1",
            Body = "1"
        };
        repo.StoryRules.ItemDirectives.Add(new StoryItemDirectiveDef
        {
            Id = "bad_pity_directive",
            ItemId = "broken_radio",
            PityDays = new() { 25 }
        });

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("unclosed '('"));
        Assert.Contains(errors, e => e.Contains("unknown prefix") && e.Contains("var:route_key==cash"));
        Assert.Contains(errors, e => e.Contains("unknown prefix") && e.Contains("quest:sq4>=1"));
        Assert.Contains(errors, e => e.Contains("unknown event 'missing_evt'"));
        Assert.Contains(errors, e => e.Contains("unknown mail 'missing_mail'"));
        Assert.Contains(errors, e => e.Contains("unknown item 'missing_item'"));
        Assert.Contains(errors, e => e.Contains("never_unlocked_cond"));
        Assert.Contains(errors, e => e.Contains("ghost_cond_flag"));
        Assert.Contains(errors, e => e.Contains("parity_impossible_evt") && e.Contains("evenDaysOnly"));
        Assert.Contains(errors, e => e.Contains("cyclic_evt_") && e.Contains("circular prerequisite dependency cycle"));
        Assert.Contains(errors, e => e.Contains("temporal_impossible_mail") && e.Contains("temporally impossible"));
        Assert.Contains(errors, e => e.Contains("bad_pity_directive") && e.Contains("pityDay 25"));
    }

    [Fact]
    public void SchedulerAndCommissions_RespectQueueSaturation_ParityUrgency_AndDynamicCommissionLocks()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var slotSession = new GameSession(repo);
        slotSession.StartNewGame(1995);

        // 1. Parity-aware last-chance urgency: minDay 10, maxDay 11, evenDaysOnly -> Day 10 IS last chance!
        var parityEvt = new ScheduledStoryVisitDef
        {
            Id = "parity_evt",
            CustomerId = "customer_oldman",
            DialogueId = "sq1_day2",
            Priority = 70,
            Time = new StoryTimeTriggerDef { MinDay = 10, MaxDay = 11, EvenDaysOnly = true }
        };
        Assert.True(slotSession.Story.IsEventUrgent(
            parityEvt,
            parityEvt.Time,
            parityEvt.Lock,
            currentDay: 10,
            repo));

        // 2. Queue saturation: 5 urgent non-pinned stories on a quota=5 day still reserve >=1 ordinary trade slot
        var satRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        satRepo.ScheduledVisits.Clear();
        string[] customers = ["town_aunt_wang", "town_uncle_zhang", "customer_oldman", "customer_du_ziyin", "customer_simin"];
        for (int i = 0; i < 5; i++)
        {
            satRepo.ScheduledVisits.Add(new ScheduledStoryVisitDef
            {
                Id = $"urgent_story_{i}",
                CustomerId = customers[i],
                DialogueId = "main_day1_opening",
                Priority = 90 - i,
                Urgent = true,
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 10 }
            });
        }
        var satSession = new GameSession(satRepo);
        satSession.StartNewGame(1995);
        satSession.State.Day = 4; // quota = 5, pity day for broken_radio
        satSession.OpenShopForToday();

        var satVisits = CollectDayVisitsPassively(satSession);
        Assert.Equal(5, satVisits.Count);
        Assert.Contains(satVisits, v => v.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);

        // 3. End-to-end locked commission with UnlockedByDefault=false + Time + Lock + SetFlagsOnComplete
        var commRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        commRepo.Commissions["comm_secret_craft"] = new CommissionRecipeDef
        {
            Id = "comm_secret_craft",
            Title = "特制布鞋",
            CraftsmanName = "林婆婆",
            Inputs = new() { new ItemStack { ItemId = "cloth_bundle", Quantity = 1 } },
            Fee = 10,
            LeadDays = 1,
            OutputItemId = "cloth_shoes",
            OutputQuantity = 1,
            UnlockedByDefault = false,
            Time = new StoryTimeTriggerDef { MinDay = 3 },
            Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "sq2_met" } },
            SetFlagsOnComplete = new() { "secret_crafted_flag" }
        };
        var commSession = new GameSession(commRepo);
        commSession.StartNewGame(1995);
        Assert.True(commSession.Economy.TryAddItemToWarehouse(commSession.State, commSession.Data, "cloth_bundle", out _).Success);

        // Locked initially (Day 1, not unlocked, no sq2_met)
        Assert.False(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        commSession.Story.ExecuteActions(
            new[] { new DialogueActionDef { Type = DialogueActionType.UnlockCommission, Target = "comm_secret_craft" } },
            commSession.State,
            commRepo,
            new List<SessionNotification>());
        commSession.State.Story.SetFlag("sq2_met", 1, 2);
        // Still locked on Day 2 (Time.MinDay = 3)
        commSession.State.Day = 2;
        Assert.False(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        // Unlocked on Day 3 -> start commission -> completes on Day 4 morning -> sets SetFlagsOnComplete!
        commSession.State.Day = 3;
        Assert.True(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        Assert.True(commSession.StartCommission("comm_secret_craft").Success);
        commSession.OpenShopForToday();
        FinishDayPassively(commSession);
        commSession.ProceedFromSettlement();
        commSession.EndDay();

        Assert.Equal(4, commSession.State.Day);
        Assert.True(commSession.State.Story.HasFlag("secret_crafted_flag"));
    }

    [Fact]
    public void MidDayTopicUnlock_SchedulesEligibleVisitOnNextSlotWithoutMutatingCurrentVisit()
    {
        var paperRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        paperRepo.Dialogues["test_topic_chat_1"] = new DialogueGraphDef
        {
            Id = "test_topic_chat_1",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "张叔",
                    PortraitKey = "town_uncle",
                    Text = "听说班车加开了。",
                    OnEnterActions = new()
                    {
                        new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "test_topic_chats", Amount = 1 },
                        new DialogueActionDef { Type = DialogueActionType.SetFlag, Target = "test_topic_chat_1_done", Amount = 1 }
                    }
                }
            }
        };
        paperRepo.Dialogues["test_topic_chat_4"] = new DialogueGraphDef
        {
            Id = "test_topic_chat_4",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>(StringComparer.Ordinal)
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "张叔",
                    PortraitKey = "town_uncle",
                    Text = "县城来彩电了。",
                    OnEnterActions = new()
                    {
                        new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "test_topic_chats", Amount = 1 },
                        new DialogueActionDef { Type = DialogueActionType.SetFlag, Target = "test_topic_chat_4_done", Amount = 1 }
                    }
                }
            }
        };
        paperRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "test_day1_topic_visit",
                CustomerId = "town_uncle_zhang",
                DialogueId = "test_topic_chat_1",
                Priority = 84,
                Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 15 },
                Lock = new StoryPrerequisiteLockDef
                {
                    RequiredTodayTopics = new() { "city_bus" },
                    ForbiddenFlags = new() { "test_topic_chat_1_done" }
                }
            },
            new ScheduledStoryVisitDef
            {
                Id = "test_day12_colortv_visit",
                CustomerId = "town_uncle_zhang",
                DialogueId = "test_topic_chat_4",
                Priority = 77,
                Time = new StoryTimeTriggerDef { MinDay = 12, MaxDay = 15 },
                Lock = new StoryPrerequisiteLockDef
                {
                    RequiredTodayTopics = new() { "color_tv" },
                    ForbiddenFlags = new() { "test_topic_chat_4_done" }
                }
            }
        });

        // 1. ReadTodayPaper itself is a safe no-op while disabled; explicit TodayTopics unlock schedules on next slot.
        var session = new GameSession(paperRepo);
        session.StartNewGame(1995);
        session.OpenShopForToday();

        Assert.Equal(5, session.State.DayQuota);
        Assert.Equal("main_day1_opening", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(1, session.State.CurrentVisit?.QueueSlot);

        var activeNodeBefore = session.ActiveDialogue?.CurrentNode.Id;
        session.ReadTodayPaper();
        Assert.Empty(session.State.Story.TodayTopics);
        session.State.Story.TodayTopics.Add("city_bus");

        Assert.Equal(5, session.State.DayQuota);
        Assert.Equal(0, session.State.TodayLedger.CustomersServed);
        Assert.Equal("main_day1_opening", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(activeNodeBefore, session.ActiveDialogue?.CurrentNode.Id);

        StepPassivelyOnce(session);
        Assert.Equal("test_day1_topic_visit", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(2, session.State.CurrentVisit?.QueueSlot);

        FinishDayPassively(session);
        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        Assert.Equal(5, session.State.TodayLedger.CustomersServed);
        Assert.True(session.State.Story.HasFlag("test_topic_chat_1_done"));
        Assert.Equal(1, session.State.Story.GetFlag("test_topic_chats"));

        // 2. Unlocking topic on the VERY LAST customer cannot mutate current visit or grow DayQuota.
        var lateSession = new GameSession(paperRepo);
        lateSession.StartNewGame(1995);
        lateSession.OpenShopForToday();
        while (lateSession.State.Phase == GamePhase.CustomerServe &&
               lateSession.State.TodayLedger.CustomersServed < lateSession.State.DayQuota - 1)
        {
            StepPassivelyOnce(lateSession);
        }
        Assert.Equal(lateSession.State.DayQuota - 1, lateSession.State.TodayLedger.CustomersServed);
        var lastVisitBefore = lateSession.State.CurrentVisit!;
        lateSession.State.Story.TodayTopics.Add("city_bus");
        Assert.Equal(5, lateSession.State.DayQuota);
        Assert.Same(lastVisitBefore, lateSession.State.CurrentVisit);
        StepPassivelyOnce(lateSession);
        Assert.True(lateSession.IsAwaitingCloseShop);
        lateSession.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, lateSession.State.Phase);
        Assert.False(lateSession.State.Story.HasFlag("test_topic_chat_1_done"));

        // 3. Day 12: mid-day last-chance 'color_tv' topic still preserves ordinary trade slots.
        var day12Session = new GameSession(paperRepo);
        day12Session.StartNewGame(1995);
        day12Session.State.Day = 12;
        day12Session.State.Story.RecordEventVisit("sq1_stage_5", 9, completed: true);
        day12Session.State.Story.SetFlag("sq1_stage_5", 1, 9);
        day12Session.State.Story.RecordEventVisit("sq2_du_stage_2", 6, completed: true);
        day12Session.State.Story.SetFlag("sq2_stage_2", 1, 6);
        day12Session.OpenShopForToday();

        Assert.Equal(6, day12Session.State.DayQuota);
        day12Session.State.Story.TodayTopics.Add("color_tv");
        var day12Visits = CollectDayVisitsPassively(day12Session);
        Assert.Equal(6, day12Visits.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, day12Visits.Select(v => v.QueueSlot).ToArray());
        Assert.Contains(day12Visits, v => v.ScheduledEventId == "sq2_du_stage_3");
        Assert.Contains(day12Visits, v => v.ScheduledEventId == "test_day12_colortv_visit");
        Assert.Contains(day12Visits, v => v.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);
    }

    [Fact]
    public void MidDaySameDayFlag_Slot1CustomerTriggersSlot3Customer_AndHonorsFallbackCapAndDedup()
    {
        // 1. Same-day Slot #1 customer sets a flag that makes Slot #3 customer eligible,
        //    preserving DayQuota and QueueSlot, plus routing via dialogue branch condition.
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.Arcs.Add(new StoryArcDef
        {
            Id = "same_day_arc",
            Title = "同日联动测试"
        });
        repo.Dialogues["same_day_s1_dlg"] = DialogueMarkdown.Parse("""
            ---
            id: same_day_s1_dlg
            entry: start
            ---

            ## start
            - speaker: 王婶
            - portrait: town_aunt
            - expression: warm
            - enter: SetFlag same_day_relayed 1

            待会儿第三位来的张叔，我让他顺道来找你。
            """);
        repo.Dialogues["same_day_s3_dlg"] = DialogueMarkdown.Parse("""
            ---
            id: same_day_s3_dlg
            entry: router
            ---

            ## router
            - branch: same_day_relayed -> relayed_node
            - next: fallback_node

            ## fallback_node
            - speaker: 张叔
            - portrait: town_uncle

            默认入口。

            ## relayed_node
            - speaker: 张叔
            - portrait: town_uncle
            - expression: smile
            - enter: SetFlag same_day_s3_done 1

            王婶刚跟我打过招呼，我按约第三位来啦！
            """);
        repo.ScheduledVisits.Clear();
        repo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "same_day_slot1",
                StoryArcId = "same_day_arc",
                CustomerId = "town_aunt_wang",
                DialogueId = "same_day_s1_dlg",
                Priority = 95,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "same_day_slot3",
                StoryArcId = "same_day_arc",
                CustomerId = "town_uncle_zhang",
                DialogueId = "same_day_s3_dlg",
                Priority = 90,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 3 },
                Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "same_day_relayed" } }
            },
            new ScheduledStoryVisitDef
            {
                Id = "same_day_same_customer_blocked",
                StoryArcId = "same_day_arc",
                CustomerId = "town_aunt_wang", // already at slot 1, AllowSameCustomerMultipleVisits = false!
                DialogueId = "main_day1_opening",
                Priority = 99,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "same_day_relayed" } }
            },
            new ScheduledStoryVisitDef
            {
                Id = "same_day_non_urgent_cap_blocked",
                StoryArcId = "same_day_arc",
                CustomerId = "customer_oldman",
                DialogueId = "sq1_day2",
                Priority = 60,
                Urgent = false,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }, // non-urgent -> blocked once storyCount >= 2!
                Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "same_day_relayed" } }
            }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5; // quota = 5, maxStoryPerDay = 2
        session.OpenShopForToday();

        Assert.Equal(5, session.State.DayQuota);
        Assert.Equal("same_day_slot1", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal(1, session.State.CurrentVisit?.QueueSlot);

        // Finish Slot #1 customer -> sets same_day_relayed; Slot #2 stays ordinary (non-urgent cap blocked by future pinned Slot #3).
        session.AdvanceDialogue();

        Assert.Equal(1, session.State.TodayLedger.CustomersServed);
        Assert.Equal(2, session.State.CurrentVisit?.QueueSlot);
        Assert.True(session.State.CurrentVisit?.Kind is VisitKind.TradeBuyFromShop or VisitKind.TradeSellToShop);

        // Step past Slot #2 (ordinary) -> Slot #3 opens directly on relayed_node!
        session.DeclineCurrentTrade();
        while (session.IsInPostTradeDialogue) session.AdvancePostTradeDialogue();
        Assert.Equal(2, session.State.TodayLedger.CustomersServed);
        Assert.Equal(3, session.State.CurrentVisit?.QueueSlot);
        Assert.Equal("same_day_slot3", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("relayed_node", session.ActiveDialogue?.CurrentNode.Id);
        Assert.True(session.State.Story.HasFlag("same_day_s3_done"));

        // Finish remaining slots: same-customer duplicate & non-urgent cap-blocked events never fire.
        var restVisits = CollectDayVisitsPassively(session);
        Assert.DoesNotContain(restVisits, v => v.ScheduledEventId == "same_day_same_customer_blocked");
        Assert.DoesNotContain(restVisits, v => v.ScheduledEventId == "same_day_non_urgent_cap_blocked");
        Assert.Equal(5, session.State.TodayLedger.CustomersServed);
    }

    [Fact]
    public void Sq2Stage5_RequiresFourDaysAfterStage4BookGift()
    {
        var session = CreateSession(1995);
        var stage5Evt = session.Data.GetScheduledVisit("sq2_du_stage_5");
        Assert.NotNull(stage5Evt);

        // Simulate completing Stage 4 (city book slipped into bag) on Day 10
        session.State.Story.RecordEventVisit("sq2_du_stage_4", 10, completed: true);
        session.State.Story.SetFlag("sq2_stage_4", 1, 10);

        // Days 10..13 (0..3 days elapsed) -> not eligible (requires 4 days!)
        for (int day = 10; day <= 13; day++)
        {
            session.State.Day = day;
            Assert.False(session.Story.IsEventEligible(stage5Evt!, session.State, session.Data));
        }

        // Day 14 (4 days elapsed) -> eligible!
        session.State.Day = 14;
        Assert.True(session.Story.IsEventEligible(stage5Evt!, session.State, session.Data));
    }

    [Fact]
    public void MidDayRefresh_SaveReloadPreservesInjectedVisit_AndDoesNotDuplicate()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shopkeeper_midday_reload_{Guid.NewGuid():N}");
        var savesDir = Path.Combine(tempRoot, "saves");
        Directory.CreateDirectory(savesDir);

        try
        {
            var store = new SaveSlotStore(savesDir);
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
            repo.StoryRules.Arcs.Add(new StoryArcDef
            {
                Id = "live_ctx_arc",
                Title = "营业中热刷新与存档测试"
            });
            repo.Dialogues["live_s1_dlg"] = DialogueMarkdown.Parse("""
                ---
                id: live_s1_dlg
                entry: start
                ---

                ## start
                - speaker: 王婶
                - portrait: town_aunt
                - enter: SetFlag live_s3_ready 1
                - next: closing

                先打声招呼。

                ## closing
                - speaker: 王婶
                - portrait: town_aunt
                - enter: SetFlag live_s1_finished 1

                临走前再托你一句话。
                """);
            repo.Dialogues["live_s3_dlg"] = DialogueMarkdown.Parse("""
                ---
                id: live_s3_dlg
                entry: router
                ---

                ## router
                - branch: live_s1_finished -> live_routed
                - next: fallback

                ## fallback
                - speaker: 张叔
                - portrait: town_uncle

                兜底入口。

                ## live_routed
                - speaker: 张叔
                - portrait: town_uncle
                - enter: SetFlag live_s3_routed 1

                拿到最新状态啦！
                """);
            repo.ScheduledVisits.Clear();
            repo.ScheduledVisits.AddRange(new[]
            {
                new ScheduledStoryVisitDef
                {
                    Id = "live_s1",
                    StoryArcId = "live_ctx_arc",
                    CustomerId = "town_aunt_wang",
                    DialogueId = "live_s1_dlg",
                    Priority = 95,
                    Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 1 }
                },
                new ScheduledStoryVisitDef
                {
                    Id = "live_s3",
                    StoryArcId = "live_ctx_arc",
                    CustomerId = "town_uncle_zhang",
                    DialogueId = "live_s3_dlg",
                    Priority = 90,
                    Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 3 },
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new() { "live_s3_ready" } }
                }
            });

            var session = new GameSession(repo);
            session.StartNewGame(1995);
            session.State.Day = 5;
            session.OpenShopForToday();

            // Slot #1 is paused on 'start' (which set live_s3_ready).
            Assert.Equal("start", session.ActiveDialogue?.CurrentNode.Id);

            // Reading paper mid-dialogue leaves current visitor intact.
            session.ReadTodayPaper();
            Assert.Equal(5, session.State.DayQuota);
            Assert.Equal("live_s1", session.State.CurrentVisit?.ScheduledEventId);

            // Save & reload mid-visit!
            store.SaveManual(1, session.State);
            var reloadedState = store.LoadSlot("slot_1", repo);
            Assert.NotNull(reloadedState);

            var reloaded = new GameSession(repo);
            reloaded.LoadState(reloadedState!);
            Assert.Equal(5, reloaded.State.DayQuota);
            Assert.Equal("live_s1", reloaded.State.CurrentVisit?.ScheduledEventId);
            Assert.Equal("start", reloaded.ActiveDialogue?.CurrentNode.Id);

            // Finish Slot #1 ('start' -> 'closing'): Slot #2 is ordinary.
            reloaded.AdvanceDialogue();
            Assert.Equal("closing", reloaded.ActiveDialogue?.CurrentNode.Id);
            reloaded.AdvanceDialogue();
            Assert.Equal(2, reloaded.State.CurrentVisit?.QueueSlot);
            Assert.True(reloaded.State.CurrentVisit?.Kind is VisitKind.TradeBuyFromShop or VisitKind.TradeSellToShop);

            // Step past Slot #2 into Slot #3: live_s3 fires on exact Slot #3 and routes using live flag live_s1_finished!
            reloaded.DeclineCurrentTrade();
            while (reloaded.IsInPostTradeDialogue) reloaded.AdvancePostTradeDialogue();
            Assert.Equal(3, reloaded.State.CurrentVisit?.QueueSlot);
            Assert.Equal("live_s3", reloaded.State.CurrentVisit?.ScheduledEventId);
            Assert.Equal("live_routed", reloaded.ActiveDialogue?.CurrentNode.Id);
            Assert.True(reloaded.State.Story.HasFlag("live_s3_routed"));

            // Finish Slots #3..#5: live_s3 never duplicates!
            var remaining = CollectDayVisitsPassively(reloaded);
            Assert.Equal(1, remaining.Count(v => v.ScheduledEventId == "live_s3"));
            Assert.Equal(5, reloaded.State.TodayLedger.CustomersServed);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void MidDayRefresh_DeduplicatesOrdinaryNpc_ProtectsPityOffers_AndHonorsSlotFallbacks()
    {
        // 1. Ordinary NPC story injection must NOT leave the same NPC in another unserved ordinary slot.
        var npcRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var day5Topic = npcRepo.GetPaperForDay(5).TopicTags[0];
        npcRepo.ScheduledVisits.Clear();
        npcRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "s1_open",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "npc_male_001_story",
                CustomerId = "npc_male_001", // ordinary NPC (IsStoryCharacter == false)!
                DialogueId = "main_day9_midgame",
                Priority = 90,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { day5Topic } }
            }
        });

        var npcSession = new GameSession(npcRepo);
        npcSession.StartNewGame(1995);
        npcSession.State.Day = 5;
        npcSession.OpenShopForToday();

        // Unlock topic during Slot #1 -> unlocks Slot #5 story for ordinary NPC npc_male_001.
        // On-demand PickNextVisitor reserves npc_male_001 away from Slots #2..#4 and spawns the story on Slot #5!
        npcSession.State.Story.TodayTopics.Add(day5Topic);
        var npcDayVisits = CollectDayVisitsPassively(npcSession);
        Assert.Equal(5, npcDayVisits.Count);
        Assert.Equal("npc_male_001_story", npcDayVisits[4].ScheduledEventId);
        Assert.Equal("npc_male_001", npcDayVisits[4].CustomerId);
        Assert.Equal(5, npcDayVisits[4].QueueSlot);
        Assert.Equal(1, npcDayVisits.Count(v => v.CustomerId == "npc_male_001"));

        // 2. Pity-item protection: Day 4 (broken_radio pity day) with mid-day pinned Slot #4
        //    still guarantees broken_radio is offered by an ordinary seller during the day!
        var pityRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var day4Topic = pityRepo.GetPaperForDay(4).TopicTags[0];
        pityRepo.ScheduledVisits.Clear();
        pityRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "d4_s1",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "pity_pin_slot4",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 92,
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4, CustomerSlot = 4 },
                Lock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { day4Topic } }
            }
        });

        var pitySession = new GameSession(pityRepo);
        pitySession.StartNewGame(1995);
        pitySession.State.Day = 4; // broken_radio pity day
        pitySession.OpenShopForToday();

        pitySession.State.Story.TodayTopics.Add(day4Topic);
        var pityDayVisits = CollectDayVisitsPassively(pitySession);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, pityDayVisits.Select(v => v.QueueSlot).ToArray());
        Assert.Equal("pity_pin_slot4", pityDayVisits[3].ScheduledEventId);
        Assert.Contains(pityDayVisits, v => v.Kind == VisitKind.TradeSellToShop && v.OfferItemId == "broken_radio");

        // 3. Two competing pinned stories after CustomersServed passed their target slot with only 1 slot left.
        var competeRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        competeRepo.ScheduledVisits.Clear();
        competeRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "pinned_high",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 2 },
                Lock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { day5Topic } }
            },
            new ScheduledStoryVisitDef
            {
                Id = "pinned_low",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 80,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 5, CustomerSlot = 2 },
                Lock = new StoryPrerequisiteLockDef { RequiredTodayTopics = new() { day5Topic } }
            }
        });
        var competeSession = new GameSession(competeRepo);
        competeSession.StartNewGame(1995);
        competeSession.State.Day = 5;
        competeSession.OpenShopForToday();
        // Advance to Slot #4 (CustomersServed == 3), leaving ONLY Slot #5 after finishing Slot #4.
        while (competeSession.State.TodayLedger.CustomersServed < 3)
        {
            StepPassivelyOnce(competeSession);
        }
        var currentBefore = competeSession.State.CurrentVisit!;
        competeSession.State.Story.TodayTopics.Add(day5Topic);
        Assert.Equal(5, competeSession.State.DayQuota);
        Assert.Same(currentBefore, competeSession.State.CurrentVisit);
        StepPassivelyOnce(competeSession); // finish Slot #4 -> Slot #5 picks pinned_high!
        Assert.Equal(5, competeSession.State.CurrentVisit?.QueueSlot);
        Assert.Equal("pinned_high", competeSession.State.CurrentVisit?.ScheduledEventId);
        StepPassivelyOnce(competeSession); // day ends; pinned_low never runs
        Assert.True(competeSession.IsAwaitingCloseShop);
        competeSession.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, competeSession.State.Phase);
        Assert.False(competeSession.State.Story.HasCompletedEvent("pinned_low"));
    }

    [Fact]
    public void GameDataValidator_ValidatesMinDaysAfterFlagSyntax_AndCommissionUnlockProducers()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "bad_flag_delay_evt",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Time = new StoryTimeTriggerDef
            {
                MinDay = 2,
                MaxDay = 10,
                MinDaysAfterFlag = new() { ["sq2_completed>=1"] = 1 }
            }
        });
        repo.Commissions["orphan_locked_comm"] = new CommissionRecipeDef
        {
            Id = "orphan_locked_comm",
            Title = "孤儿委托",
            CraftsmanName = "测试",
            Fee = 5,
            LeadDays = 1,
            OutputItemId = "enamel_mug",
            OutputQuantity = 1,
            UnlockedByDefault = false
        };

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("sq2_completed>=1") && e.Contains("plain flag name"));
        Assert.Contains(errors, e => e.Contains("orphan_locked_comm") && e.Contains("never unlocked"));
    }

    private static List<CustomerVisit> CollectDayVisitsPassively(GameSession session)
    {
        var visits = new List<CustomerVisit>();
        int guard = 0;
        while (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit is not null && guard++ < 100)
        {
            visits.Add(session.State.CurrentVisit);
            StepPassivelyOnce(session);
        }
        if (session.IsAwaitingCloseShop)
        {
            session.CloseShopForToday();
        }
        return visits;
    }

    private static void StepPassivelyOnce(GameSession session)
    {
        if (session.State.Phase is not (GamePhase.CustomerServe or GamePhase.AfterHours)) return;
        if (session.IsAwaitingCloseShop)
        {
            session.CloseShopForToday();
            return;
        }
        if (session.IsInPostTradeDialogue)
        {
            while (session.IsInPostTradeDialogue) session.AdvancePostTradeDialogue();
            return;
        }
        var visit = session.State.CurrentVisit!;
        if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
        {
            int guard = 0;
            while ((session.State.Phase is GamePhase.CustomerServe or GamePhase.AfterHours) &&
                   ReferenceEquals(session.State.CurrentVisit, visit) &&
                   session.ActiveDialogue is not null &&
                   guard++ < 200)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    var fallback = session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                    session.SelectDialogueChoice(fallback.Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
        }
        else
        {
            session.DeclineCurrentTrade();
            while (session.IsInPostTradeDialogue) session.AdvancePostTradeDialogue();
        }
    }

    private static bool TryStageAndSellItem(GameSession session, string itemId)
    {
        if (session.State.CounterItem is not null &&
            string.Equals(session.State.CounterItem.ItemId, itemId, StringComparison.Ordinal))
        {
            return session.SellCounterItem().Success;
        }

        var match = session.State.WarehouseItems
            .FirstOrDefault(w => string.Equals(w.ItemId, itemId, StringComparison.Ordinal));
        if (match is null)
        {
            return false;
        }

        var moveRes = session.State.CounterItem is null
            ? session.MoveWarehouseToCounter(match.InstanceId)
            : session.SwapWarehouseAndCounter(match.InstanceId);

        return moveRes.Success && session.SellCounterItem().Success;
    }

    private static void FinishDayPassively(GameSession session)
    {
        int guard = 0;
        while (session.State.Phase == GamePhase.CustomerServe && guard++ < 100)
        {
            StepPassivelyOnce(session);
        }
    }

    [Fact]
    public void Sq4YangYi_SevenRelativeStages_ProgressInOrderAcrossNonConsecutiveDays_AndStage6WaitsForSq1ClosingSlot()
    {
        var session = CreateSession(1995);
        session.State.Cash = 1000;
        var stageTriggerDays = new Dictionary<string, int>(StringComparer.Ordinal);
        int stage6SlotIndex = -1;
        int stage6QueueCount = 0;
        int stage7SlotIndex = -1;
        int stage7QueueCount = 0;
        int day15MainSlotIndex = -1;
        bool? sq4CompletedBeforeEnding = null;

        for (int day = 1; day <= 15; day++)
        {
            Assert.Equal(day, session.State.Day);
            if (session.Economy.GetItemCount(session.State, "wooden_toy") == 0)
            {
                session.Economy.TryAddItemToWarehouse(session.State, session.Data, "wooden_toy", out _);
            }
            session.ReadTodayPaper();
            session.OpenShopForToday();

            string? lastTrackedVisitId = null;
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                    break;
                }
                if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                    continue;
                }
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    var evtId = visit.ScheduledEventId ?? string.Empty;
                    if (lastTrackedVisitId != visit.VisitId)
                    {
                        lastTrackedVisitId = visit.VisitId;
                        if (day == 15 && evtId == "main_day20_inheritance")
                        {
                            day15MainSlotIndex = visit.QueueSlot - 1;
                        }
                        if (evtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                        {
                            Assert.False(stageTriggerDays.ContainsKey(evtId), $"Stage '{evtId}' triggered twice.");
                            stageTriggerDays[evtId] = day;
                            if (evtId == "sq4_yy_stage_6")
                            {
                                stage6SlotIndex = visit.QueueSlot - 1;
                                stage6QueueCount = session.State.DayQuota;
                            }
                            else if (evtId == "sq4_yy_stage_7")
                            {
                                stage7SlotIndex = visit.QueueSlot - 1;
                                stage7QueueCount = session.State.DayQuota;
                            }
                        }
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

            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                if (day == 15)
                {
                    sq4CompletedBeforeEnding = session.State.Story.HasFlag("sq4_milestone_3") &&
                                               session.State.Story.HasFlag("sq4_completed");
                }
                session.ProceedFromSettlement();
            }

            while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                var nightVisit = session.State.CurrentVisit!;
                var nightEvtId = nightVisit.ScheduledEventId ?? string.Empty;
                if (lastTrackedVisitId != nightVisit.VisitId)
                {
                    lastTrackedVisitId = nightVisit.VisitId;
                    if (nightEvtId == "main_day20_inheritance")
                    {
                        day15MainSlotIndex = nightVisit.QueueSlot - 1;
                        stageTriggerDays["sq4_yy_stage_7"] = day;
                        stage7SlotIndex = nightVisit.QueueSlot - 1;
                        stage7QueueCount = 0;
                        sq4CompletedBeforeEnding = session.State.Story.HasFlag("sq4_milestone_3") &&
                                                   session.State.Story.HasFlag("sq4_completed");
                    }
                    else if (nightEvtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                    {
                        Assert.False(stageTriggerDays.ContainsKey(nightEvtId), $"Stage '{nightEvtId}' triggered twice.");
                        stageTriggerDays[nightEvtId] = day;
                    }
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
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
        }

        for (int s = 1; s <= 7; s++)
        {
            var id = $"sq4_yy_stage_{s}";
            Assert.True(stageTriggerDays.ContainsKey(id), $"Expected '{id}' to trigger during 15-day run.");
        }
        for (int s = 2; s <= 7; s++)
        {
            Assert.True(stageTriggerDays[$"sq4_yy_stage_{s}"] > stageTriggerDays[$"sq4_yy_stage_{s - 1}"],
                $"Stage {s} (Day {stageTriggerDays[$"sq4_yy_stage_{s}"]}) must occur after Stage {s - 1} (Day {stageTriggerDays[$"sq4_yy_stage_{s - 1}"]}).");
        }

        Assert.True(stageTriggerDays["sq4_yy_stage_3"] - stageTriggerDays["sq4_yy_stage_2"] >= 2);
        Assert.Equal(session.State.Story.FlagSetDay["sq1_completed"], stageTriggerDays["sq4_yy_stage_6"]);
        Assert.Equal(15, stageTriggerDays["sq4_yy_stage_7"]);
        Assert.Equal(-1, day15MainSlotIndex);
        Assert.Equal(stage7QueueCount - 1, stage7SlotIndex);
        Assert.True(stageTriggerDays["sq4_yy_stage_7"] - stageTriggerDays["sq4_yy_stage_6"] >= 1);
        Assert.True(sq4CompletedBeforeEnding == true);

        Assert.True(session.State.Story.HasFlag("sq4_completed"));
        Assert.Equal(5, session.State.Story.GetFlag("sq4_toy_sales"));
        Assert.Contains(session.BuildEndingPresentation().Notes, n => n.Contains("5 件木头玩具") && n.Contains("木雕"));
    }

    [Fact]
    public void Sq4YangYi_NaturalSupply_ReachesMilestonesAndDay15Stage7WithoutInjection()
    {
        int[] seeds = [1995, 1996, 1997, 2001, 2024, 2026, 3141, 4242, 7777, 9999];
        int fiveSalesCount = 0;

        foreach (var seed in seeds)
        {
            var session = CreateSession(seed);
            int stage7Day = -1;
            int stage7Slot = -1;
            int stage7QueueCount = 0;
            int mainDay15Slot = -1;
            bool sq4CompletedBeforeEnding = false;

            while (session.State.Phase != GamePhase.GoodEnding && session.State.Phase != GamePhase.Bankruptcy)
            {
                if (session.State.Phase == GamePhase.MorningBriefing)
                {
                    if (session.State.CounterItem is not null)
                    {
                        session.TryStoreCounterItemInWarehouse();
                    }
                    foreach (var comm in session.GetReadyToClaimCommissions())
                    {
                        session.ClaimCommission(comm.InstanceId);
                    }
                    session.ReadTodayPaper();
                    foreach (var mail in session.PressAndMail.GetAvailableMails(session.State, session.Data))
                    {
                        if (!session.State.Story.ReadMailIds.Contains(mail.Id))
                        {
                            session.ReadMail(mail.Id);
                        }
                    }
                    if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_fix_radio").Success &&
                        session.State.Cash - session.Data.Commissions["comm_fix_radio"].Fee >= 25)
                    {
                        session.StartCommission("comm_fix_radio");
                    }
                    if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_cloth_shoes").Success &&
                        session.State.Cash - session.Data.Commissions["comm_cloth_shoes"].Fee >= 40)
                    {
                        session.StartCommission("comm_cloth_shoes");
                    }
                    session.OpenShopForToday();
                }
                else if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                }
                else if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                }
                else if (session.State.Phase == GamePhase.CustomerServe)
                {
                    var visit = session.State.CurrentVisit!;
                    if (visit.ScheduledEventId == "main_day20_inheritance" && session.State.Day == 15)
                    {
                        mainDay15Slot = visit.QueueSlot - 1;
                    }
                    if (visit.ScheduledEventId == "sq4_yy_stage_7")
                    {
                        stage7Day = session.State.Day;
                        stage7Slot = visit.QueueSlot - 1;
                        stage7QueueCount = session.State.DayQuota;
                    }

                    if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                    {
                        if (session.ActiveDialogue.Choices.Count > 0)
                        {
                            var available = session.ActiveDialogue.Choices.Where(c => c.IsAvailable).ToList();
                            var chosen = available
                                .OrderByDescending(c =>
                                {
                                    int score = 0;
                                    foreach (var a in c.Definition.Actions)
                                    {
                                        switch (a.Type)
                                        {
                                            case DialogueActionType.AddFlagCounter when a.Target == "sq4_toy_sales":
                                                score += 1000;
                                                break;
                                            case DialogueActionType.GiveMemorial:
                                                score += 500;
                                                break;
                                            case DialogueActionType.RecordNeighborHelp:
                                                score += 100 * Math.Max(1, a.Amount);
                                                break;
                                            case DialogueActionType.AdjustCash when a.Amount > 0:
                                                score += a.Amount;
                                                break;
                                            case DialogueActionType.AdjustCash when a.Amount < 0:
                                                score += (session.State.Cash + a.Amount >= 55) ? -5 : -500;
                                                break;
                                        }
                                    }
                                    return score;
                                })
                                .ThenBy(c => c.Index)
                                .First();
                            session.SelectDialogueChoice(chosen.Index);
                        }
                        else
                        {
                            session.AdvanceDialogue();
                        }
                    }
                    else if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
                    {
                        if (session.State.CounterItem is not null)
                        {
                            session.TryStoreCounterItemInWarehouse();
                        }
                        var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
                        bool hasSpace = session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _);
                        bool needSq4 = visit.OfferItemId == "wooden_toy" &&
                                       !session.State.Story.HasFlag("sq4_stage_5") &&
                                       session.Economy.GetItemCount(session.State, "wooden_toy") == 0;
                        int buffer = needSq4 ? 20 : 30;
                        if (session.State.CounterItem is null &&
                            hasSpace &&
                            session.State.Cash - visit.FixedPrice >= buffer &&
                            session.BuyFromCurrentCustomer().Success)
                        {
                            session.TryStoreCounterItemInWarehouse();
                        }
                        else
                        {
                            session.DeclineCurrentTrade();
                        }
                    }
                    else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
                    {
                        bool reserveSq4 = !session.State.Story.HasFlag("sq4_stage_5") &&
                                          visit.RequestItemId == "wooden_toy" &&
                                          session.Economy.GetItemCount(session.State, "wooden_toy") <= 1;
                        if (reserveSq4 || !TryStageAndSellItem(session, visit.RequestItemId))
                        {
                            session.DeclineCurrentTrade();
                        }
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                    }
                }
                else if (session.State.Phase == GamePhase.ClosingSettlement)
                {
                    if (session.State.Day == 15)
                    {
                        sq4CompletedBeforeEnding = session.State.Story.HasFlag("sq4_completed") &&
                                                   session.State.Story.HasFlag("sq4_milestone_3");
                    }
                    session.ProceedFromSettlement();
                }
                else if (session.IsAwaitingEndDay)
                {
                    session.EndDay();
                }
                else if (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
                {
                    if (session.State.CurrentVisit?.ScheduledEventId == "main_day20_inheritance")
                    {
                        stage7Day = session.State.Day;
                        stage7Slot = session.State.CurrentVisit.QueueSlot - 1;
                        stage7QueueCount = 0;
                        mainDay15Slot = stage7Slot;
                        sq4CompletedBeforeEnding = session.State.Story.HasFlag("sq4_completed") &&
                                                   session.State.Story.HasFlag("sq4_milestone_3");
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
            }

            var salesCount = session.State.Story.GetFlag("sq4_toy_sales");
            Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
            Assert.Equal(15, stage7Day);
            Assert.Equal(-1, mainDay15Slot);
            Assert.Equal(stage7QueueCount - 1, stage7Slot);
            Assert.True(sq4CompletedBeforeEnding, $"Seed {seed}: expected sq4_completed before Day 15 ending evaluation.");
            Assert.True(salesCount >= 3, $"Seed {seed}: expected natural sq4_toy_sales >= 3, got {salesCount}.");
            Assert.True(session.State.Story.HasFlag("sq4_milestone_3"), $"Seed {seed}: sq4_milestone_3 missing.");
            Assert.Contains(session.BuildEndingPresentation().Notes, n => n.Contains($"{salesCount} 件木头玩具") && n.Contains("木雕"));

            if (salesCount == 5)
            {
                Assert.True(session.State.Story.HasFlag("sq4_milestone_5"), $"Seed {seed}: sq4_milestone_5 missing at 5 sales.");
                fiveSalesCount++;
            }
        }

        Assert.True(fiveSalesCount >= 8, $"Expected >= 8/10 seeds to reach 5 wooden_toy sales naturally under normal trading budgets, got {fiveSalesCount}/10.");
    }

    [Theory]
    [InlineData(13)]
    [InlineData(14)]
    public void Sq4YangYi_LateSq1Completion_Day13AndDay14_StillCompletesStages6And7WithoutDeadlock(int sq1Day)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var sq1Son = repo.GetScheduledVisit("sq1_stage_6");
        Assert.NotNull(sq1Son);
        Assert.Equal(14, sq1Son!.Time!.MaxDay);

        sq1Son.Time.MinDay = sq1Day;
        sq1Son.Time.MaxDay = sq1Day;

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Cash = 2000;

        var stageDays = new Dictionary<string, int>(StringComparer.Ordinal);
        int stage6Slot = -1;
        int stage6QueueCount = 0;
        int stage7Slot = -1;
        int stage7QueueCount = 0;
        int day15MainSlot = -1;

        while (session.State.Phase != GamePhase.GoodEnding && session.State.Phase != GamePhase.Bankruptcy)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                session.ReadTodayPaper();
                session.OpenShopForToday();
            }
            else if (session.IsAwaitingCloseShop)
            {
                session.CloseShopForToday();
            }
            else if (session.IsInPostTradeDialogue)
            {
                session.AdvancePostTradeDialogue();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (session.State.Day == 15 && evtId == "main_day20_inheritance")
                {
                    day15MainSlot = visit.QueueSlot - 1;
                }
                if (evtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                {
                    stageDays[evtId] = session.State.Day;
                    if (evtId == "sq4_yy_stage_6")
                    {
                        stage6Slot = visit.QueueSlot - 1;
                        stage6QueueCount = session.State.DayQuota;
                    }
                    else if (evtId == "sq4_yy_stage_7")
                    {
                        stage7Slot = visit.QueueSlot - 1;
                        stage7QueueCount = session.State.DayQuota;
                    }
                }

                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var fallback = session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                        session.SelectDialogueChoice(fallback.Index);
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
            else if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
            else if (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                var nightVisit = session.State.CurrentVisit!;
                var nightEvtId = nightVisit.ScheduledEventId ?? string.Empty;
                if (nightEvtId == "main_day20_inheritance")
                {
                    stageDays["sq4_yy_stage_7"] = session.State.Day;
                    day15MainSlot = nightVisit.QueueSlot - 1;
                    stage7Slot = nightVisit.QueueSlot - 1;
                    stage7QueueCount = 0;
                }
                else if (nightEvtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                {
                    stageDays[nightEvtId] = session.State.Day;
                }
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    var fallback = session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                    session.SelectDialogueChoice(fallback.Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Equal(sq1Day, session.State.Story.FlagSetDay["sq1_completed"]);
        Assert.Equal(sq1Day, stageDays["sq4_yy_stage_6"]);
        Assert.Equal(15, stageDays["sq4_yy_stage_7"]);
        Assert.Equal(-1, day15MainSlot);
        Assert.Equal(stage7QueueCount - 1, stage7Slot);
        Assert.True(session.State.Story.HasFlag("sq4_completed"));
        Assert.Contains(session.BuildEndingPresentation().Notes, n => n.Contains("木头玩具") || n.Contains("木雕"));
    }

    [Fact]
    public void Sq4YangYi_Stage1Branches_RouteProperlyByWoodenToyStockAndChoice()
    {
        static GameSession StartStage1(bool hasToy)
        {
            var s = CreateSession(1995);
            if (!hasToy)
            {
                s.State.WarehouseItems.RemoveAll(w => w.ItemId == "wooden_toy");
            }
            s.State.Day = 2;
            s.State.Phase = GamePhase.CustomerServe;
            s.State.DayQuota = 1;
            s.State.TodayLedger.CustomersServed = 0;
            s.State.CurrentVisit = new CustomerVisit
            {
                VisitId = "d1",
                QueueSlot = 1,
                CustomerId = "customer_yangyi",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq4_yy_day1"
            };
            s.LoadState(s.State);
            int guard = 0;
            while (s.ActiveDialogue is not null && s.ActiveDialogue.CurrentNode.Id != "n20" && guard++ < 30)
            {
                s.AdvanceDialogue();
            }
            Assert.Equal("n20", s.ActiveDialogue?.CurrentNode.Id);
            s.AdvanceDialogue();
            return s;
        }

        static List<string> PlayRest(GameSession s, int choiceIndex)
        {
            var seen = new List<string>();
            int guard = 0;
            while (s.ActiveDialogue is not null && guard++ < 30)
            {
                seen.Add(s.ActiveDialogue.CurrentNode.Id);
                if (s.ActiveDialogue.Choices.Count > 0) s.SelectDialogueChoice(choiceIndex);
                else s.AdvanceDialogue();
            }
            return seen;
        }

        // Branch 1: has wooden_toy -> sell -> n22..n24
        var sold = StartStage1(hasToy: true);
        Assert.Equal("n21_has", sold.ActiveDialogue?.CurrentNode.Id);
        Assert.True(sold.ActiveDialogue!.Choices[0].IsAvailable);
        int cashBefore = sold.State.Cash;
        var seenSold = PlayRest(sold, choiceIndex: 0);
        Assert.Contains("n22", seenSold);
        Assert.DoesNotContain("n21_keep", seenSold);
        Assert.Equal(1, sold.State.Story.GetFlag("sq4_toy_sales"));
        Assert.True(sold.IsAwaitingCloseShop);
        Assert.Equal(cashBefore + 28, sold.State.Cash);
        sold.CloseShopForToday();
        Assert.Equal(cashBefore + 28 - sold.Data.Config.DailyUtilityCost, sold.State.Cash);
        Assert.Equal(0, sold.Economy.GetItemCount(sold.State, "wooden_toy"));

        // Branch 2: has wooden_toy -> keep -> n21_keep
        var kept = StartStage1(hasToy: true);
        Assert.Equal("n21_has", kept.ActiveDialogue?.CurrentNode.Id);
        var seenKept = PlayRest(kept, choiceIndex: 1);
        Assert.Contains("n21_keep", seenKept);
        Assert.DoesNotContain("n22", seenKept);
        Assert.Equal(0, kept.State.Story.GetFlag("sq4_toy_sales"));
        Assert.Equal(1, kept.Economy.GetItemCount(kept.State, "wooden_toy"));

        // Branch 3: no wooden_toy -> n21_none
        var none = StartStage1(hasToy: false);
        Assert.Equal("n21_none", none.ActiveDialogue?.CurrentNode.Id);
        var seenNone = PlayRest(none, choiceIndex: 0);
        Assert.Contains("n21_none", seenNone);
        Assert.DoesNotContain("n21_has", seenNone);
        Assert.Equal(0, none.State.Story.GetFlag("sq4_toy_sales"));
    }

    [Theory]
    [InlineData("sq4_yy_day2", "n39", "n39_none", "n40_sold", "n40_pass")]
    [InlineData("sq4_yy_day4", "n119", "n119_none", "n119_sold", "n119_pass")]
    [InlineData("sq4_yy_day5", "n135", "n135_none", "n136_sold", "n136_pass")]
    public void Sq4YangYi_Stages2_4_5_GateToyChoiceOnStock_AndPlayReactionNodes(
        string dialogueId,
        string choiceNodeId,
        string noToyNodeId,
        string soldReactionNodeId,
        string passReactionNodeId)
    {
        GameSession AdvanceToNode(bool withToy, string targetNodeId)
        {
            var s = CreateSession(1995);
            if (!withToy)
            {
                s.State.WarehouseItems.RemoveAll(w => w.ItemId == "wooden_toy");
            }
            s.State.Day = 6;
            s.State.Phase = GamePhase.CustomerServe;
            s.State.DayQuota = 1;
            s.State.TodayLedger.CustomersServed = 0;
            s.State.CurrentVisit = new CustomerVisit
            {
                VisitId = "stage_test",
                QueueSlot = 1,
                CustomerId = "customer_yangyi",
                Kind = VisitKind.StoryDialogue,
                DialogueId = dialogueId
            };
            s.LoadState(s.State);
            int guard = 0;
            while (s.ActiveDialogue is not null && s.ActiveDialogue.CurrentNode.Id != targetNodeId && guard++ < 30)
            {
                s.AdvanceDialogue();
            }
            Assert.Equal(targetNodeId, s.ActiveDialogue?.CurrentNode.Id);
            return s;
        }

        // Without wooden_toy: routes to no-toy branch with no sale choices
        var withoutToy = AdvanceToNode(withToy: false, noToyNodeId);
        Assert.Empty(withoutToy.ActiveDialogue!.Choices);
        Assert.Equal(0, withoutToy.State.Story.GetFlag("sq4_toy_sales"));

        // With wooden_toy + decline choice: both choices available, routes through pass reaction node
        var declineWithToy = AdvanceToNode(withToy: true, choiceNodeId);
        Assert.True(declineWithToy.ActiveDialogue!.Choices[0].IsAvailable);
        Assert.True(declineWithToy.ActiveDialogue!.Choices[1].IsAvailable);
        declineWithToy.SelectDialogueChoice(1);
        Assert.Equal(passReactionNodeId, declineWithToy.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal(0, declineWithToy.State.Story.GetFlag("sq4_toy_sales"));
        Assert.Equal(1, declineWithToy.Economy.GetItemCount(declineWithToy.State, "wooden_toy"));

        // With wooden_toy + sell choice: routes through sold reaction node, updates cash and stock
        var withToy = AdvanceToNode(withToy: true, choiceNodeId);
        Assert.True(withToy.ActiveDialogue!.Choices[0].IsAvailable);
        int cashBefore = withToy.State.Cash;
        withToy.SelectDialogueChoice(0);
        Assert.Equal(soldReactionNodeId, withToy.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal(1, withToy.State.Story.GetFlag("sq4_toy_sales"));
        Assert.Equal(cashBefore + 28, withToy.State.Cash);
        Assert.Equal(0, withToy.Economy.GetItemCount(withToy.State, "wooden_toy"));
    }

    [Fact]
    public void Sq4YangYi_Stage3Branches_RouteProperlyByWoodenToyStockAndDay3Trade()
    {
        static void AdvanceToNode(GameSession s, string targetNodeId)
        {
            int guard = 0;
            while (s.ActiveDialogue is not null && s.ActiveDialogue.CurrentNode.Id != targetNodeId && guard++ < 40)
            {
                s.AdvanceDialogue();
            }
            Assert.NotNull(s.ActiveDialogue);
            Assert.Equal(targetNodeId, s.ActiveDialogue!.CurrentNode.Id);
        }

        static List<string> PlayRemainingNodes(GameSession s, int choiceIndex)
        {
            var seen = new List<string>();
            int guard = 0;
            while (s.ActiveDialogue is not null && guard++ < 40)
            {
                seen.Add(s.ActiveDialogue.CurrentNode.Id);
                if (s.ActiveDialogue.Choices.Count > 0)
                {
                    s.SelectDialogueChoice(choiceIndex);
                }
                else
                {
                    s.AdvanceDialogue();
                }
            }
            return seen;
        }

        // Branch 1: wooden_toy in stock + player chooses to sell -> reaction n90_sold + "下次再见，侦探小姐"
        var hasTraded = CreateSession(1995);
        hasTraded.State.Day = 5;
        hasTraded.State.Phase = GamePhase.CustomerServe;
        hasTraded.State.DayQuota = 1;
        hasTraded.State.TodayLedger.CustomersServed = 0;
        hasTraded.State.CurrentVisit = new CustomerVisit { VisitId = "d3_1", QueueSlot = 1, CustomerId = "customer_yangyi", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" };
        hasTraded.LoadState(hasTraded.State);
        AdvanceToNode(hasTraded, "n77");
        hasTraded.AdvanceDialogue();
        var visited1 = PlayRemainingNodes(hasTraded, choiceIndex: 0);
        Assert.Contains("n79", visited1);
        Assert.Contains("n90_sold", visited1);
        Assert.DoesNotContain("n92", visited1);
        Assert.Contains("n102_traded", visited1);
        Assert.DoesNotContain("n104_not_traded", visited1);
        Assert.True(hasTraded.State.Story.HasFlag("sq4_day3_traded"));
        Assert.Equal(0, hasTraded.Economy.GetItemCount(hasTraded.State, "wooden_toy"));

        // Branch 2: wooden_toy in stock + player keeps it -> reaction n90_pass + "下次再见"
        var hasKept = CreateSession(1995);
        hasKept.State.Day = 5;
        hasKept.State.Phase = GamePhase.CustomerServe;
        hasKept.State.DayQuota = 1;
        hasKept.State.TodayLedger.CustomersServed = 0;
        hasKept.State.CurrentVisit = new CustomerVisit { VisitId = "d3_2", QueueSlot = 1, CustomerId = "customer_yangyi", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" };
        hasKept.LoadState(hasKept.State);
        AdvanceToNode(hasKept, "n77");
        hasKept.AdvanceDialogue();
        var visited2 = PlayRemainingNodes(hasKept, choiceIndex: 1);
        Assert.Contains("n79", visited2);
        Assert.Contains("n90_pass", visited2);
        Assert.Contains("n104_not_traded", visited2);
        Assert.DoesNotContain("n102_traded", visited2);
        Assert.False(hasKept.State.Story.HasFlag("sq4_day3_traded"));
        Assert.Equal(1, hasKept.Economy.GetItemCount(hasKept.State, "wooden_toy"));

        // Branch 3: no wooden_toy in stock -> n78_none -> n78_none_reply -> n92 + "下次再见"
        var noToy = CreateSession(1995);
        noToy.State.WarehouseItems.RemoveAll(w => w.ItemId == "wooden_toy");
        noToy.State.Day = 5;
        noToy.State.Phase = GamePhase.CustomerServe;
        noToy.State.DayQuota = 1;
        noToy.State.TodayLedger.CustomersServed = 0;
        noToy.State.CurrentVisit = new CustomerVisit { VisitId = "d3_3", QueueSlot = 1, CustomerId = "customer_yangyi", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" };
        noToy.LoadState(noToy.State);
        AdvanceToNode(noToy, "n77");
        noToy.AdvanceDialogue();
        var visited3 = PlayRemainingNodes(noToy, choiceIndex: 0);
        Assert.Contains("n78_none", visited3);
        Assert.Contains("n78_none_reply", visited3);
        Assert.Contains("n92", visited3);
        Assert.DoesNotContain("n79", visited3);
        Assert.Contains("n104_not_traded", visited3);
        Assert.DoesNotContain("n102_traded", visited3);
    }

    [Fact]
    public void Sq4YangYi_Mails_StayDisabledAcrossStage5AndStage6Timeline()
    {
        var normal = CreateSession(1995);
        normal.State.Day = 10;
        normal.State.Story.AddFlag("sq4_toy_sales", 1, 2);
        Assert.Equal(0, normal.Story.SyncDeliveredMails(normal.State, normal.Data));
        Assert.Empty(normal.PressAndMail.GetAvailableMails(normal.State, normal.Data));

        normal.State.Day = 14;
        normal.State.Story.SetFlag("sq4_stage_6", 1, 13);
        Assert.Equal(0, normal.Story.SyncDeliveredMails(normal.State, normal.Data));
        Assert.Empty(normal.PressAndMail.GetAvailableMails(normal.State, normal.Data));
    }

    [Fact]
    public void Sq4YangYi_500SeedNaturalWoodenToySupply_100PercentReachFiveSalesAndNeverStealSq2Pity()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        int idxCraftBroken = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "craft_broken_radio_supply");
        int idxCraftParts = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "craft_radio_parts_supply");
        int idxSq4Supply = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq4_wooden_toy_supply");
        int idxSq4Protect = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq4_protect_wooden_toy");
        int idxSq2Baijiu = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq2_baijiu_supply");
        Assert.True(idxCraftBroken >= 0 && idxCraftParts >= 0 && idxSq4Supply > idxCraftParts && idxSq4Protect > idxCraftParts && idxSq2Baijiu > idxSq4Supply,
            "SQ4 wooden_toy directives must stay ordered between radio crafting and SQ2 baijiu directives with disjoint pity days.");

        var failedSeeds = new List<string>();
        for (int seed = 1900; seed < 2400; seed++)
        {
            var session = new GameSession(repo);
            session.StartNewGame(seed);
            session.State.Cash = 500; // isolate wooden_toy natural supply availability

            for (int day = 1; day <= 15 && session.State.Phase != GamePhase.GoodEnding && session.State.Phase != GamePhase.Bankruptcy; day++)
            {
                if (session.State.Phase == GamePhase.MorningBriefing)
                {
                    if (session.State.CounterItem is not null) session.TryStoreCounterItemInWarehouse();
                    session.ReadTodayPaper();
                    session.OpenShopForToday();
                }

                while (session.State.Phase == GamePhase.CustomerServe)
                {
                    if (session.IsAwaitingCloseShop)
                    {
                        session.CloseShopForToday();
                        break;
                    }
                    if (session.IsInPostTradeDialogue)
                    {
                        session.AdvancePostTradeDialogue();
                        continue;
                    }
                    var visit = session.State.CurrentVisit!;
                    if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                    {
                        if (session.ActiveDialogue.Choices.Count > 0)
                        {
                            var toyChoice = session.ActiveDialogue.Choices
                                .FirstOrDefault(c => c.IsAvailable && c.Definition.Actions.Any(a => a.Target == "sq4_toy_sales"));
                            var pick = toyChoice ?? session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                            session.SelectDialogueChoice(pick.Index);
                        }
                        else
                        {
                            session.AdvanceDialogue();
                        }
                    }
                    else if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId == "wooden_toy")
                    {
                        if (session.State.CounterItem is not null) session.TryStoreCounterItemInWarehouse();
                        if (session.BuyFromCurrentCustomer().Success)
                        {
                            session.TryStoreCounterItemInWarehouse();
                        }
                        else
                        {
                            session.DeclineCurrentTrade();
                        }
                    }
                    else
                    {
                        session.DeclineCurrentTrade();
                    }
                }

                if (session.State.Phase == GamePhase.ClosingSettlement)
                {
                    session.ProceedFromSettlement();
                }
                while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var pick = session.ActiveDialogue.Choices.Last(c => c.IsAvailable);
                        session.SelectDialogueChoice(pick.Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }
                }
                if (session.IsAwaitingEndDay)
                {
                    session.EndDay();
                }
            }

            int sales = session.State.Story.GetFlag("sq4_toy_sales");
            if (sales < 5)
            {
                failedSeeds.Add($"seed={seed}(sales={sales})");
            }
        }

        Assert.True(failedSeeds.Count == 0,
            $"{failedSeeds.Count}/500 seeds failed to reach 5/5 wooden_toy sales: {string.Join(", ", failedSeeds.Take(15))}");
    }

    [Fact]
    public void Sq5LiNan_FiveStages_CommissionsCashAndCompletion_WorkEndToEnd()
    {
        var session = CreateSession(1995);
        session.State.Cash = 800;

        var cubeRecipe = session.Data.GetCommission("comm_city_cube")!;
        var bookRecipe = session.Data.GetCommission("comm_city_book")!;
        Assert.False(session.Commissions.IsUnlocked(session.State, cubeRecipe, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, bookRecipe, session.Data));

        var stageDays = new Dictionary<string, int>(StringComparer.Ordinal);
        bool verifiedCubeSaleDelta = false;
        bool verifiedBookGiftZeroDelta = false;
        int helpBeforeStage2 = 0;
        int helpBeforeStage4 = 0;

        for (int day = 1; day <= 15; day++)
        {
            Assert.Equal(day, session.State.Day);
            if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_cube").Success &&
                session.Economy.GetItemCount(session.State, "rubiks_cube") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_cube"))
            {
                int cashBeforeComm = session.State.Cash;
                Assert.True(session.StartCommission("comm_city_cube").Success);
                Assert.Equal(cashBeforeComm - 10, session.State.Cash);
            }
            if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_book").Success &&
                session.Economy.GetItemCount(session.State, "encyclopedia") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_book"))
            {
                int cashBeforeComm = session.State.Cash;
                Assert.True(session.StartCommission("comm_city_book").Success);
                Assert.Equal(cashBeforeComm - 14, session.State.Cash);
            }

            session.OpenShopForToday();

            string? lastVisitId = null;
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                    break;
                }
                if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                    continue;
                }
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (lastVisitId != visit.VisitId)
                {
                    lastVisitId = visit.VisitId;
                    if (evtId.StartsWith("sq5_linan_stage_", StringComparison.Ordinal))
                    {
                        Assert.False(stageDays.ContainsKey(evtId), $"Stage '{evtId}' triggered twice.");
                        stageDays[evtId] = day;
                        Assert.Equal("customer_linan", visit.CustomerId);
                    }
                }

                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    var dlg = session.ActiveDialogue;
                    if (dlg.Choices.Count > 0)
                    {
                        if (evtId == "sq5_linan_stage_2" && dlg.Choices.Any(c => c.Definition.RequireItemId == "rubiks_cube"))
                        {
                            Assert.Equal(1, session.Economy.GetItemCount(session.State, "rubiks_cube"));
                            Assert.True(dlg.Choices[0].IsAvailable);
                            int cashBefore = session.State.Cash;
                            helpBeforeStage2 = session.State.Story.NeighborHelpCount;
                            session.SelectDialogueChoice(0);
                            Assert.Equal(cashBefore + 12, session.State.Cash);
                            Assert.Equal(0, session.Economy.GetItemCount(session.State, "rubiks_cube"));
                            Assert.Equal(helpBeforeStage2 + 1, session.State.Story.NeighborHelpCount);
                            verifiedCubeSaleDelta = true;
                        }
                        else if (evtId == "sq5_linan_stage_4" && dlg.Choices.Any(c => c.Definition.RequireItemId == "encyclopedia"))
                        {
                            Assert.Equal(1, session.Economy.GetItemCount(session.State, "encyclopedia"));
                            Assert.True(dlg.Choices[0].IsAvailable);
                            int cashBefore = session.State.Cash;
                            helpBeforeStage4 = session.State.Story.NeighborHelpCount;
                            session.SelectDialogueChoice(0);
                            Assert.Equal(cashBefore, session.State.Cash);
                            Assert.Equal(0, session.Economy.GetItemCount(session.State, "encyclopedia"));
                            Assert.Equal(helpBeforeStage4 + 1, session.State.Story.NeighborHelpCount);
                            verifiedBookGiftZeroDelta = true;
                        }
                        else
                        {
                            var first = dlg.Choices.First(c => c.IsAvailable);
                            session.SelectDialogueChoice(first.Index);
                        }
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }

                    if (session.State.Phase == GamePhase.CustomerServe &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_cube").Success &&
                        session.Economy.GetItemCount(session.State, "rubiks_cube") == 0 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_cube"))
                    {
                        int cashBeforeComm = session.State.Cash;
                        Assert.True(session.StartCommission("comm_city_cube").Success);
                        Assert.Equal(cashBeforeComm - 10, session.State.Cash);
                    }
                    if (session.State.Phase == GamePhase.CustomerServe &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_book").Success &&
                        session.Economy.GetItemCount(session.State, "encyclopedia") == 0 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_book"))
                    {
                        int cashBeforeComm = session.State.Cash;
                        Assert.True(session.StartCommission("comm_city_book").Success);
                        Assert.Equal(cashBeforeComm - 14, session.State.Cash);
                    }
                }
                else
                {
                    session.DeclineCurrentTrade();
                }
            }

            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
            while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    session.SelectDialogueChoice(session.ActiveDialogue.Choices.First(c => c.IsAvailable).Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
        }

        for (int s = 1; s <= 5; s++)
        {
            Assert.True(stageDays.ContainsKey($"sq5_linan_stage_{s}"), $"Expected sq5_linan_stage_{s} to trigger.");
        }
        Assert.True(stageDays["sq5_linan_stage_2"] - stageDays["sq5_linan_stage_1"] >= 1);
        for (int s = 3; s <= 5; s++)
        {
            Assert.True(stageDays[$"sq5_linan_stage_{s}"] - stageDays[$"sq5_linan_stage_{s - 1}"] >= 2);
        }

        Assert.True(verifiedCubeSaleDelta);
        Assert.True(verifiedBookGiftZeroDelta);
        Assert.True(session.State.Story.HasFlag("sq5_city_1"));
        Assert.True(session.State.Story.HasFlag("sq5_city_1_done"));
        Assert.True(session.State.Story.HasFlag("sq5_city_2"));
        Assert.True(session.State.Story.HasFlag("sq5_city_2_done"));
        Assert.True(session.State.Story.HasFlag("sq5_city_3"));
        Assert.True(session.State.Story.HasFlag("sq5_city_3_done"));
        Assert.True(session.State.Story.HasFlag("sq5_city_4"));
        Assert.True(session.State.Story.HasFlag("sq5_city_4_done"));
        Assert.True(session.State.Story.HasFlag("sq5_completed"));
        Assert.False(session.State.Story.HasFlag("sq5_ended"));

        // Both quest commissions permanently lock once their target stages are completed.
        Assert.False(session.Commissions.IsUnlocked(session.State, cubeRecipe, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, bookRecipe, session.Data));

        var ending = session.BuildEndingPresentation();
        Assert.Equal(5, ending.Notes.Count);
        Assert.Contains("考去城里读大学", ending.Notes[4]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Sq5LiNan_EarlyTerminationOnNoChoice_LocksRemainingStagesAndCommissions(int declineStage)
    {
        var session = CreateSession(1995);
        session.State.Cash = 800;
        var triggeredSq5Stages = new List<string>();

        for (int day = 1; day <= 15; day++)
        {
            if (declineStage == 4 &&
                session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_cube").Success &&
                session.Economy.GetItemCount(session.State, "rubiks_cube") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_cube"))
            {
                Assert.True(session.StartCommission("comm_city_cube").Success);
            }

            session.OpenShopForToday();

            string? lastVisitId = null;
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                    break;
                }
                if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                    continue;
                }
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (lastVisitId != visit.VisitId)
                {
                    lastVisitId = visit.VisitId;
                    if (evtId.StartsWith("sq5_linan_stage_", StringComparison.Ordinal))
                    {
                        triggeredSq5Stages.Add(evtId);
                    }
                }

                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    var dlg = session.ActiveDialogue;
                    if (dlg.Choices.Count > 0)
                    {
                        if ((declineStage == 2 && evtId == "sq5_linan_stage_2") ||
                            (declineStage == 4 && evtId == "sq5_linan_stage_4"))
                        {
                            // Deliberate refusal while holding the item sets sq5_ended = 1 and closes SQ5 cleanly.
                            Assert.True(dlg.Choices[0].IsAvailable);
                            session.SelectDialogueChoice(dlg.Choices.Last(c => c.IsAvailable).Index);
                        }
                        else
                        {
                            session.SelectDialogueChoice(dlg.Choices.First(c => c.IsAvailable).Index);
                        }
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }

                    if (session.State.Phase == GamePhase.CustomerServe &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_cube").Success &&
                        session.Economy.GetItemCount(session.State, "rubiks_cube") == 0 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_cube"))
                    {
                        Assert.True(session.StartCommission("comm_city_cube").Success);
                    }
                    if (declineStage == 4 &&
                        session.State.Phase == GamePhase.CustomerServe &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_city_book").Success &&
                        session.Economy.GetItemCount(session.State, "encyclopedia") == 0 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_city_book"))
                    {
                        Assert.True(session.StartCommission("comm_city_book").Success);
                    }
                }
                else
                {
                    session.DeclineCurrentTrade();
                }
            }

            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
            while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    session.SelectDialogueChoice(session.ActiveDialogue.Choices.Last(c => c.IsAvailable).Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
        }

        Assert.True(session.State.Story.HasFlag("sq5_ended"));
        Assert.False(session.State.Story.HasFlag("sq5_completed"));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_cube")!, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_city_book")!, session.Data));

        var ending = session.BuildEndingPresentation();
        Assert.Equal(5, ending.Notes.Count);
        if (declineStage == 2)
        {
            Assert.Equal(new[] { "sq5_linan_stage_1", "sq5_linan_stage_2" }, triggeredSq5Stages);
            Assert.False(session.State.Story.HasFlag("sq5_city_2"));
            Assert.Contains("体谅地道别", ending.Notes[4]);
        }
        else
        {
            Assert.Equal(new[] { "sq5_linan_stage_1", "sq5_linan_stage_2", "sq5_linan_stage_3", "sq5_linan_stage_4" }, triggeredSq5Stages);
            Assert.True(session.State.Story.HasFlag("sq5_city_2"));
            Assert.False(session.State.Story.HasFlag("sq5_city_4"));
            Assert.Contains("彩色魔方", ending.Notes[4]);
        }
    }

    [Fact]
    public void Sq5LiNan_ItemDirectives_ProtectAndSupplyQuestItemsDuringActiveStagesOnly()
    {
        var session = CreateSession(1995);
        session.State.Day = 5;

        // Before sq5_city_1: protection is active, supply boost is inactive.
        var initialDirs = session.Story.GetActiveItemDirectives(session.State, session.Data);
        Assert.Contains(initialDirs, d => d.Id == "sq5_protect_rubiks_cube" && d.ProtectFromOrdinaryBuyers);
        Assert.Contains(initialDirs, d => d.Id == "sq5_protect_encyclopedia" && d.ProtectFromOrdinaryBuyers);
        Assert.DoesNotContain(initialDirs, d => d.Id == "sq5_rubiks_cube_supply");
        Assert.DoesNotContain(initialDirs, d => d.Id == "sq5_encyclopedia_supply");

        // During sq5_city_1 without cube or active commission: supply boost + pity is active.
        session.State.Story.SetFlag("sq5_city_1", 1, 3);
        var stage1Dirs = session.Story.GetActiveItemDirectives(session.State, session.Data);
        Assert.Contains(stage1Dirs, d => d.Id == "sq5_rubiks_cube_supply");

        // Once cube is in inventory, supply directive deactivates while protection remains active.
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "rubiks_cube", out _).Success);
        var withCubeDirs = session.Story.GetActiveItemDirectives(session.State, session.Data);
        Assert.DoesNotContain(withCubeDirs, d => d.Id == "sq5_rubiks_cube_supply");
        Assert.Contains(withCubeDirs, d => d.Id == "sq5_protect_rubiks_cube");

        // Once sq5_city_2 and sq5_city_3 are set, cube protection ends and encyclopedia supply activates.
        session.State.Story.SetFlag("sq5_city_2", 1, 5);
        session.State.Story.SetFlag("sq5_city_3", 1, 7);
        session.State.Day = 9;
        var stage3Dirs = session.Story.GetActiveItemDirectives(session.State, session.Data);
        Assert.DoesNotContain(stage3Dirs, d => d.Id == "sq5_protect_rubiks_cube");
        Assert.Contains(stage3Dirs, d => d.Id == "sq5_encyclopedia_supply");
        Assert.Contains(stage3Dirs, d => d.Id == "sq5_protect_encyclopedia");

        // Ending or completing SQ5 releases encyclopedia protection too.
        session.State.Story.SetFlag("sq5_city_4", 1, 9);
        var stage4DoneDirs = session.Story.GetActiveItemDirectives(session.State, session.Data);
        Assert.DoesNotContain(stage4DoneDirs, d => d.Id == "sq5_encyclopedia_supply");
        Assert.DoesNotContain(stage4DoneDirs, d => d.Id == "sq5_protect_encyclopedia");
    }

    [Fact]
    public void Sq1JiShu_SevenStages_OnboardingVegetablesSnowGlobeAndSonGarden_WorkEndToEnd()
    {
        var session = CreateSession(1995);
        session.State.Cash = 800;

        var sq1Days = new Dictionary<string, int>(StringComparer.Ordinal);
        string? day1Slot1Event = null;
        string? day1Slot2Event = null;
        string? day1TutorialText = null;

        for (int day = 1; day <= 15; day++)
        {
            Assert.Equal(day, session.State.Day);
            session.OpenShopForToday();

            string? lastVisitId = null;
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                    break;
                }
                if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                    continue;
                }
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (lastVisitId != visit.VisitId)
                {
                    lastVisitId = visit.VisitId;
                    if (day == 1 && visit.QueueSlot == 1) day1Slot1Event = evtId;
                    if (day == 1 && visit.QueueSlot == 2)
                    {
                        day1Slot2Event = evtId;
                        day1TutorialText = session.ActiveDialogue?.CurrentNode.Text;
                    }
                    if (evtId.StartsWith("sq1_stage_", StringComparison.Ordinal))
                    {
                        Assert.False(sq1Days.ContainsKey(evtId), $"Stage '{evtId}' triggered twice.");
                        sq1Days[evtId] = day;
                    }
                }

                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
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

            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
            while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    session.SelectDialogueChoice(session.ActiveDialogue.Choices.First(c => c.IsAvailable).Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
        }

        Assert.Equal("main_day1_opening", day1Slot1Event);
        Assert.Equal("sq1_stage_1", day1Slot2Event);
        Assert.NotNull(day1TutorialText);
        Assert.DoesNotContain("新手教程", day1TutorialText);
        Assert.Contains("李霏", day1TutorialText);
        Assert.Contains("十五天", day1TutorialText);

        Assert.Equal(1, sq1Days["sq1_stage_1"]);
        Assert.Equal(3, sq1Days["sq1_stage_2"]);
        Assert.Equal(5, sq1Days["sq1_stage_3"]);
        Assert.Equal(7, sq1Days["sq1_stage_4"]);
        Assert.Equal(9, sq1Days["sq1_stage_5"]);
        Assert.Equal(13, sq1Days["sq1_stage_6"]);
        Assert.Equal(15, sq1Days["sq1_stage_7"]);

        Assert.True(session.State.Story.HasFlag("sq1_completed"));
        Assert.True(session.State.Story.HasFlag("sq1_stage_7"));
        Assert.Equal(5, session.State.Story.GetFlag("sq1_veg_bought"));
        Assert.Contains("memorial_snow_globe", session.State.MemorialIds);
        Assert.Equal(5, session.Economy.GetItemCount(session.State, "vegetables"));

        var ending = session.BuildEndingPresentation();
        Assert.Contains("5 份", ending.Notes[0]);
        Assert.Contains("雪景球", ending.Notes[0]);
    }

    [Fact]
    public void Sq2DuZiyin_FiveStages_CrossArcTimeline_RetryIntroSkip_AndTwoBooksCompletion_WorkEndToEnd()
    {
        var session = CreateSession(1995);
        session.State.Cash = 800;

        // Verify retry-safe intro branching on sq2_du_day3 when out of baijiu first, then stocked on retry
        var retryNotes = new List<SessionNotification>();
        var retryState = new GameState { Day = 8, Cash = 200 };
        var firstTry = session.Narrative.StartDialogue("sq2_du_day3", retryState, session.Data, retryNotes);
        Assert.NotNull(firstTry);
        Assert.Equal("start", firstTry!.CurrentNode.Id);
        while (firstTry.Choices.Count == 0)
        {
            Assert.True(session.Narrative.Advance(firstTry, retryState, session.Data, retryNotes));
        }
        Assert.Equal("other_shop_closed", firstTry.CurrentNode.Id);
        Assert.True(retryState.Story.HasFlag("sq2_day3_intro_seen"));
        Assert.False(firstTry.Choices[0].IsAvailable);
        Assert.True(session.Narrative.SelectChoice(firstTry, 1, retryState, session.Data, retryNotes));
        while (session.Narrative.Advance(firstTry, retryState, session.Data, retryNotes)) { }
        Assert.False(retryState.Story.HasFlag("sq2_stage_3"));

        // Second attempt with baijiu in stock auto-routes directly to retry_order without repeating start, then bridges into empty_feeling
        Assert.True(session.Economy.TryAddItemToWarehouse(retryState, session.Data, "baijiu", out _).Success);
        var secondTry = session.Narrative.StartDialogue("sq2_du_day3", retryState, session.Data, retryNotes);
        Assert.NotNull(secondTry);
        Assert.Equal("retry_order", secondTry!.CurrentNode.Id);
        Assert.True(secondTry.Choices[0].IsAvailable);
        Assert.True(session.Narrative.SelectChoice(secondTry, 0, retryState, session.Data, retryNotes));
        Assert.Equal("retry_bridge", secondTry.CurrentNode.Id);
        Assert.True(session.Narrative.Advance(secondTry, retryState, session.Data, retryNotes));
        Assert.Equal("empty_feeling", secondTry.CurrentNode.Id);
        Assert.True(retryState.Story.HasFlag("sq2_stage_3"));

        // Verify sq2_du_day5 requires 2 novel_book copies (1 copy is insufficient -> MissingItem qty 2)
        var oneBookState = new GameState { Day = 14, Cash = 200 };
        Assert.True(session.Economy.TryAddItemToWarehouse(oneBookState, session.Data, "novel_book", out _).Success);
        var oneBookDlg = session.Narrative.StartDialogue("sq2_du_day5", oneBookState, session.Data, retryNotes);
        Assert.NotNull(oneBookDlg);
        while (oneBookDlg!.Choices.Count == 0)
        {
            Assert.True(session.Narrative.Advance(oneBookDlg, oneBookState, session.Data, retryNotes));
        }
        Assert.False(oneBookDlg.Choices[0].IsAvailable);
        Assert.Equal(ChoiceUnavailableKind.MissingItem, oneBookDlg.Choices[0].UnavailableKind);
        Assert.Equal(2, oneBookDlg.Choices[0].RequiredItemQty);

        // Full 15-day progression: verify Day 2 & Day 4 precede SQ1 Stage 4 (Day 7), commissions lock cleanly, and Stage 5 completes
        var sq2Days = new Dictionary<string, int>(StringComparer.Ordinal);
        int sq1Stage4Day = -1;

        for (int day = 1; day <= 15; day++)
        {
            if (!session.State.Story.HasFlag("sq2_stage_4") &&
                session.Economy.GetItemCount(session.State, "baijiu") == 0 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_baijiu_restock") &&
                session.Commissions.CanStartCommission(session.State, session.Data, "comm_baijiu_restock").Success)
            {
                Assert.True(session.StartCommission("comm_baijiu_restock").Success);
            }
            if (session.State.Story.HasFlag("sq2_stage_4") &&
                !session.State.Story.HasFlag("sq2_completed") &&
                session.Economy.GetItemCount(session.State, "novel_book") < 2 &&
                !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_book_bundle") &&
                session.Commissions.CanStartCommission(session.State, session.Data, "comm_book_bundle").Success)
            {
                Assert.True(session.StartCommission("comm_book_bundle").Success);
            }

            session.OpenShopForToday();

            string? lastVisitId = null;
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                if (session.IsAwaitingCloseShop)
                {
                    session.CloseShopForToday();
                    break;
                }
                if (session.IsInPostTradeDialogue)
                {
                    session.AdvancePostTradeDialogue();
                    continue;
                }
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (lastVisitId != visit.VisitId)
                {
                    lastVisitId = visit.VisitId;
                    if (evtId == "sq1_stage_4") sq1Stage4Day = day;
                    if (evtId.StartsWith("sq2_du_stage_", StringComparison.Ordinal))
                    {
                        sq2Days[evtId] = day;
                    }
                }

                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    if (session.ActiveDialogue.Choices.Count > 0)
                    {
                        var first = session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                        session.SelectDialogueChoice(first.Index);
                    }
                    else
                    {
                        session.AdvanceDialogue();
                    }

                    if (!session.State.Story.HasFlag("sq2_stage_4") &&
                        session.Economy.GetItemCount(session.State, "baijiu") == 0 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_baijiu_restock") &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_baijiu_restock").Success)
                    {
                        Assert.True(session.StartCommission("comm_baijiu_restock").Success);
                    }
                    if (session.State.Story.HasFlag("sq2_stage_4") &&
                        !session.State.Story.HasFlag("sq2_completed") &&
                        session.Economy.GetItemCount(session.State, "novel_book") < 2 &&
                        !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_book_bundle") &&
                        session.Commissions.CanStartCommission(session.State, session.Data, "comm_book_bundle").Success)
                    {
                        Assert.True(session.StartCommission("comm_book_bundle").Success);
                    }
                }
                else
                {
                    session.DeclineCurrentTrade();
                }
            }

            if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                session.ProceedFromSettlement();
            }
            while (session.State.Phase == GamePhase.AfterHours && session.ActiveDialogue is not null)
            {
                if (session.ActiveDialogue.Choices.Count > 0)
                {
                    session.SelectDialogueChoice(session.ActiveDialogue.Choices.First(c => c.IsAvailable).Index);
                }
                else
                {
                    session.AdvanceDialogue();
                }
            }
            if (session.IsAwaitingEndDay)
            {
                session.EndDay();
            }
        }

        Assert.Equal(4, sq2Days["sq2_du_stage_1"]);
        Assert.Equal(6, sq2Days["sq2_du_stage_2"]);
        Assert.Equal(7, sq1Stage4Day);
        Assert.True(sq2Days["sq2_du_stage_3"] > sq1Stage4Day);
        Assert.True(sq2Days["sq2_du_stage_5"] - sq2Days["sq2_du_stage_4"] >= 4);

        Assert.True(session.State.Story.HasFlag("sq2_completed"));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_baijiu_restock")!, session.Data));
        Assert.False(session.Commissions.IsUnlocked(session.State, session.Data.GetCommission("comm_book_bundle")!, session.Data));
        Assert.Contains("改喝起了清茶", session.BuildEndingPresentation().Notes[1]);
    }
}
