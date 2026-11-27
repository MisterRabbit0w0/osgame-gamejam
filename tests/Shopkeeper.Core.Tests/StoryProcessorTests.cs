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
    [InlineData(11, 2)]
    [InlineData(12, 3)]
    [InlineData(13, 4)]
    public void SiminVisits_RespectRelativeDatesStockAndClosingSave(int firstPossibleDay, int lastChapter)
    {
        var session = CreateSession();
        session.State.Day = firstPossibleDay;
        session.State.Cash = 3000;
        var dates = new Dictionary<string, int>();
        bool reloaded = false;
        for (int step = 0; step < 1500 && session.State.Phase != GamePhase.GoodEnding; step++)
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
                    Assert.Equal(0, session.Economy.GetItemCount(session.State, "lollipop"));
                    var orders = session.State.ActiveCommissions.Where(order => order.RecipeId == "comm_snack_order");
                    var cashAfterUtility = cashBefore - session.State.TodayLedger.UtilityCost;
                    if (lastChapter == 2)
                    {
                        Assert.Empty(orders);
                        Assert.Equal(cashAfterUtility, session.State.Cash);
                    }
                    else
                    {
                        var order = Assert.Single(orders);
                        var recipe = session.Data.GetCommission(order.RecipeId)!;
                        Assert.Equal(dates[id] + 1, order.DueDay);
                        Assert.False(order.Claimed);
                        Assert.Equal(cashAfterUtility - recipe.Fee, session.State.Cash);
                        Assert.Equal(recipe.Fee, session.State.TodayLedger.CommissionExpense);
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
        session.State.Story.CompletedVisitDay["sq3_simin_first"] = 7;
        Assert.True(session.Story.IsEventEligible(shop, session.State, session.Data));
        session.State.Story.SetFlag("sq3_snacks_open", 1, 7);
        Assert.False(session.Story.IsEventEligible(followup, session.State, session.Data));

        session.State.Day = 8;
        Assert.False(session.Story.IsEventEligible(shop, session.State, session.Data));
        Assert.True(session.Story.IsEventEligible(followup, session.State, session.Data));
        session.OpenShopForToday();
        Assert.Equal(followup.Id, session.State.TodayQueue[1].ScheduledEventId);

        session.State.Day = 9;
        Assert.False(session.Story.IsEventEligible(followup, session.State, session.Data));

        // sq3_simin_score requires minDaysAfterEvent: { sq3_simin_money: 2 }
        session.State.Story.CompletedVisitDay["sq3_simin_money"] = 8;
        session.State.Story.SetFlag("sq3_candy_gift", 1, 8);
        session.State.Day = 8;
        Assert.False(session.Story.IsEventEligible(score, session.State, session.Data));
        session.State.Day = 9;
        Assert.False(session.Story.IsEventEligible(score, session.State, session.Data));
        session.State.Day = 10;
        Assert.True(session.Story.IsEventEligible(score, session.State, session.Data));

        // sq3_simin_essay requires minDaysAfterEvent: { sq3_simin_score: 2 }
        session.State.Story.CompletedVisitDay["sq3_simin_score"] = 10;
        session.State.Story.SetFlag("sq3_candy_sale", 1, 10);
        session.State.Day = 10;
        Assert.False(session.Story.IsEventEligible(essay, session.State, session.Data));
        session.State.Day = 11;
        Assert.False(session.Story.IsEventEligible(essay, session.State, session.Data));
        session.State.Day = 12;
        Assert.True(session.Story.IsEventEligible(essay, session.State, session.Data));
    }

    [Fact]
    public void CustomerSlotTrigger_SupportsDayNCustomerK_LastSlot_AndConflictShift()
    {
        // Day 1 with paper read: Aunt Wang (customerSlot: 1) MUST still be Customer #1 ahead of Reader Chen!
        var day1Session = CreateSession(1995);
        day1Session.ReadTodayPaper();
        day1Session.OpenShopForToday();

        Assert.Equal("main_day1_opening", day1Session.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal(1, day1Session.State.TodayQueue[0].QueueSlot);
        Assert.Equal("sq5_reader_chat_day1", day1Session.State.TodayQueue[1].ScheduledEventId);
        Assert.Equal(2, day1Session.State.TodayQueue[1].QueueSlot);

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
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 3 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "slot_3_conflict",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 70,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 3 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "slot_last",
                CustomerId = "customer_reader_chen",
                DialogueId = "sq5_chen_paper_chat",
                Priority = 80,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = -1 }
            }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5; // quota = 5
        session.OpenShopForToday();

        Assert.Equal(5, session.State.TodayQueue.Count);
        Assert.Equal("slot_3_high", session.State.TodayQueue[2].ScheduledEventId); // 3rd customer (index 2)
        Assert.Equal(3, session.State.TodayQueue[2].QueueSlot);
        Assert.Equal("slot_3_conflict", session.State.TodayQueue[3].ScheduledEventId); // shifted to nearest free slot #4
        Assert.Equal(4, session.State.TodayQueue[3].QueueSlot);
        Assert.Equal("slot_last", session.State.TodayQueue[4].ScheduledEventId); // last customer (-1 -> slot #5)
        Assert.Equal(5, session.State.TodayQueue[4].QueueSlot);
    }

    [Fact]
    public void MultiDaySideQuest_UnlockRelativeDelayStateInheritanceAndMailHooks_WorkEndToEnd()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.Arcs.Add(new StoryArcDef
        {
            Id = "sq7",
            Title = "扩展支线测试",
            InheritedStateKeys = new() { "sq7_choice" }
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
              - do: SetFlag sq7_started 1, SetStoryVar sq7_choice promise, UnlockStory sq7_mail
            - [如实婉拒] -> no
              - do: SetFlag sq7_started 1, SetStoryVar sq7_choice decline, UnlockStory sq7_mail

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
            entry: start
            route: var:sq7_choice==promise -> promised_entry
            ---

            ## start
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
            Day = 1,
            Time = new StoryTimeTriggerDef { MinDay = 1, MinDaysAfterUnlock = 2 },
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true },
            Sender = "张叔",
            Title = "老同学托我带个话",
            Body = "后天来铺子找你。",
            OnReadUnlocks = new() { "sq7_part2" }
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
                InheritFromEvents = new() { "sq7_part1" },
                Time = new StoryTimeTriggerDef
                {
                    MinDay = 3,
                    MaxDay = 10,
                    CustomerSlot = 2,
                    MinDaysAfterEvent = new() { ["sq7_part1"] = 2 }
                },
                Lock = new StoryPrerequisiteLockDef
                {
                    RequiresUnlock = true,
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

        Assert.Equal(2, session.State.Day);
        session.OpenShopForToday();
        Assert.Equal("sq7_part1", session.State.TodayQueue[0].ScheduledEventId);
        session.SelectDialogueChoice(0); // promise -> unlocks sq7_mail on Day 2
        session.AdvanceDialogue();
        FinishDayPassively(session);
        session.ProceedFromSettlement();

        // Day 3 (only 1 day after unlock -> MinDaysAfterUnlock = 2 blocks sq7_mail!)
        Assert.Equal(3, session.State.Day);
        Assert.DoesNotContain(session.PressAndMail.GetAvailableMails(session.State, session.Data), m => m.Id == "sq7_mail");
        session.OpenShopForToday();
        Assert.DoesNotContain(session.State.TodayQueue, v => v.ScheduledEventId == "sq7_part2");
        FinishDayPassively(session);
        session.ProceedFromSettlement();

        // Day 4 (2 days after unlock -> sq7_mail arrives; reading it unlocks sq7_part2!)
        Assert.Equal(4, session.State.Day);
        var day4Mails = session.PressAndMail.GetAvailableMails(session.State, session.Data);
        Assert.Contains(day4Mails, m => m.Id == "sq7_mail");
        Assert.True(session.ReadMail("sq7_mail").Success);
        Assert.True(session.State.Story.IsUnlocked("sq7_part2"));

        // Open shop on Day 4: sq7_part2 triggers in Customer Slot #2 and inherits sq7_choice=promise -> entry routes to promised_entry!
        session.OpenShopForToday();
        Assert.Equal("sq7_part2", session.State.TodayQueue[1].ScheduledEventId);
        Assert.Equal("promise", session.State.TodayQueue[1].InheritedVars["sq7_choice"]);

        // Step past customer #1 to customer #2
        StepPassivelyOnce(session);
        Assert.Equal("sq7_part2", session.State.CurrentVisit?.ScheduledEventId);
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

            你已经看过你爸留下的那封信了。

            ## unread_fallback
            - speaker: 张叔
            - portrait: town_uncle

            抽空记得拆开桌上的信看看。
            """;

        // 1. Unread mail -> falls back cleanly to unread_fallback
        var unreadSession = CreateSession(1995);
        unreadSession.Data.Dialogues["test_mail_read_branch"] = DialogueMarkdown.Parse(mailBranchMd);
        var unreadNotes = new List<string>();
        var unreadDlg = unreadSession.Narrative.StartDialogue("test_mail_read_branch", unreadSession.State, unreadSession.Data, unreadNotes);
        Assert.NotNull(unreadDlg);
        Assert.True(unreadSession.Narrative.Advance(unreadDlg!, unreadSession.State, unreadSession.Data, unreadNotes));
        Assert.Equal("unread_fallback", unreadDlg.CurrentNode.Id);

        // 2. Read mail_father_day1 -> branches to after_read
        var readSession = CreateSession(1995);
        readSession.Data.Dialogues["test_mail_read_branch"] = DialogueMarkdown.Parse(mailBranchMd);
        Assert.True(readSession.ReadMail("mail_father_day1").Success);
        var readNotes = new List<string>();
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
        fullSession.Story.UnlockStoryId("comm_snack_order", fullSession.State, fullSession.Data);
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

        // Day 6 morning: commission is blocked by full warehouse (not lost!) and lollipops are not yet in inventory.
        Assert.Equal(6, fullSession.State.Day);
        var pendingSnack = Assert.Single(fullSession.GetReadyToClaimCommissions(), c => c.RecipeId == "comm_snack_order");
        Assert.Equal(0, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // Verify PendingDeliveryItemIds interaction: if a lollipop sits in PendingDeliveryItemIds, requireItem: lollipop is satisfied and consumes it cleanly.
        fullSession.State.PendingDeliveryItemIds.Add("lollipop");
        Assert.Equal(1, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));
        var pendingNotes = new List<string>();
        var pendingDlg = fullSession.Narrative.StartDialogue("sq3_simin_money", fullSession.State, fullSession.Data, pendingNotes);
        Assert.NotNull(pendingDlg);
        Assert.True(fullSession.Narrative.Advance(pendingDlg!, fullSession.State, fullSession.Data, pendingNotes));
        Assert.True(fullSession.Narrative.Advance(pendingDlg, fullSession.State, fullSession.Data, pendingNotes));
        Assert.True(pendingDlg.Choices[0].IsAvailable);
        Assert.True(fullSession.Narrative.SelectChoice(pendingDlg, 0, fullSession.State, fullSession.Data, pendingNotes));
        Assert.Empty(fullSession.State.PendingDeliveryItemIds);
        Assert.Equal(0, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // Free 1 warehouse slot + counter slot -> claiming blocked comm_snack_order delivers both lollipops!
        Assert.True(fullSession.DiscardWarehouseItem(fullSession.State.WarehouseItems[0].InstanceId).Success);
        Assert.True(fullSession.DiscardCounterItem().Success);
        Assert.True(fullSession.ClaimCommission(pendingSnack.InstanceId).Success);
        Assert.Equal(2, fullSession.Economy.GetItemCount(fullSession.State, "lollipop"));

        // 2. Cash cliff at closing scene (Cash = ¥26 before utility ¥25):
        //    Case A: ordering comm_snack_order (-¥2 -> ¥24) then utility (-¥25 -> -¥1) triggers Bankruptcy.
        var cliffOrder = CreateSession(1995);
        cliffOrder.State.Day = 5;
        cliffOrder.State.Cash = 26;
        cliffOrder.State.Phase = GamePhase.CustomerServe;
        cliffOrder.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "d5_closing",
                ScheduledEventId = "sq3_simin_shop",
                StoryArcId = "sq3",
                CustomerId = "npc_male_001",
                DisplayName = "周师傅",
                PortraitKey = "npc_male_001",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq3_simin_shop"
            }
        };
        cliffOrder.State.CurrentCustomerIndex = 0;
        cliffOrder.LoadState(cliffOrder.State);
        cliffOrder.AdvanceDialogue(); // start -> supplier
        cliffOrder.AdvanceDialogue(); // supplier -> hobby
        Assert.True(cliffOrder.ActiveDialogue!.Choices[0].IsAvailable);
        cliffOrder.SelectDialogueChoice(0); // -¥2 -> ¥24, enters ClosingSettlement (-¥25 -> -¥1)
        Assert.Equal(GamePhase.ClosingSettlement, cliffOrder.State.Phase);
        Assert.Equal(-1, cliffOrder.State.Cash);
        cliffOrder.ProceedFromSettlement();
        Assert.Equal(GamePhase.Bankruptcy, cliffOrder.State.Phase);

        //    Case B: declining at Cash = ¥26 keeps ¥26 -> utility (-¥25 -> ¥1), sets sq3_snacks_declined, locks comm_snack_order, and survives!
        var cliffDecline = CreateSession(1995);
        cliffDecline.State.Day = 5;
        cliffDecline.State.Cash = 26;
        cliffDecline.State.Phase = GamePhase.CustomerServe;
        cliffDecline.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "d5_closing",
                ScheduledEventId = "sq3_simin_shop",
                StoryArcId = "sq3",
                CustomerId = "npc_male_001",
                DisplayName = "周师傅",
                PortraitKey = "npc_male_001",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq3_simin_shop"
            }
        };
        cliffDecline.State.CurrentCustomerIndex = 0;
        cliffDecline.LoadState(cliffDecline.State);
        cliffDecline.AdvanceDialogue(); // start -> supplier
        cliffDecline.AdvanceDialogue(); // supplier -> hobby
        cliffDecline.SelectDialogueChoice(1); // decline
        Assert.Equal(GamePhase.ClosingSettlement, cliffDecline.State.Phase);
        Assert.Equal(1, cliffDecline.State.Cash);
        Assert.True(cliffDecline.State.Story.HasFlag("sq3_snacks_declined"));
        Assert.False(cliffDecline.Commissions.IsUnlocked(cliffDecline.State, cliffDecline.Data.GetCommission("comm_snack_order")!, cliffDecline.Data));
        cliffDecline.ProceedFromSettlement();
        Assert.Equal(GamePhase.MorningBriefing, cliffDecline.State.Phase);
        Assert.Equal(6, cliffDecline.State.Day);

        // 3. Choosing decline in sq3_simin_money while holding 2 lollipops ends SQ3 without consuming lollipops and locks comm_snack_order.
        var declineWithStock = CreateSession(1995);
        declineWithStock.Story.UnlockStoryId("comm_snack_order", declineWithStock.State, declineWithStock.Data);
        Assert.True(declineWithStock.Economy.TryAddItemToWarehouse(declineWithStock.State, declineWithStock.Data, "lollipop", out _).Success);
        Assert.True(declineWithStock.Economy.TryAddItemToWarehouse(declineWithStock.State, declineWithStock.Data, "lollipop", out _).Success);
        var dwsNotes = new List<string>();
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

        // 4. Regression: Day 4 comm_fix_radio (working_radio delivered Day 6) + Day 5 Simin (sq3_simin_money on Day 6)
        //    must NOT lock out sq1_oldman_visit_3 on Day 6 or sq1_oldman_visit_5 on Day 10!
        var day6Session = CreateSession(1995);
        day6Session.State.Cash = 500;
        var sq1Days = new Dictionary<string, int>();
        bool startedRadioOnDay4 = false;

        while (day6Session.State.Day <= 10 && day6Session.State.Phase != GamePhase.Bankruptcy)
        {
            if (day6Session.State.Phase == GamePhase.MorningBriefing)
            {
                if (day6Session.State.Day == 4)
                {
                    if (day6Session.Economy.GetItemCount(day6Session.State, "broken_radio") == 0)
                        Assert.True(day6Session.Economy.TryAddItemToWarehouse(day6Session.State, day6Session.Data, "broken_radio", out _).Success);
                    if (day6Session.Economy.GetItemCount(day6Session.State, "radio_parts") == 0)
                        Assert.True(day6Session.Economy.TryAddItemToWarehouse(day6Session.State, day6Session.Data, "radio_parts", out _).Success);
                    Assert.True(day6Session.StartCommission("comm_fix_radio").Success);
                    startedRadioOnDay4 = true;
                }
                if (day6Session.State.Day == 6)
                {
                    Assert.Equal(1, day6Session.Economy.GetItemCount(day6Session.State, "working_radio"));
                    Assert.Equal(2, day6Session.Economy.GetItemCount(day6Session.State, "lollipop"));
                }
                day6Session.OpenShopForToday();
                foreach (var v in day6Session.State.TodayQueue)
                {
                    if (v.ScheduledEventId is not null && v.ScheduledEventId.StartsWith("sq1_oldman_", StringComparison.Ordinal))
                    {
                        sq1Days[v.ScheduledEventId] = day6Session.State.Day;
                    }
                }
                if (day6Session.State.Day == 6)
                {
                    Assert.Contains(day6Session.State.TodayQueue, v => v.ScheduledEventId == "sq1_oldman_visit_3");
                    Assert.Contains(day6Session.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");
                    Assert.Contains(day6Session.State.TodayQueue, v => v.ScheduledEventId == "sq3_simin_money");
                }
            }
            else if (day6Session.State.Phase == GamePhase.CustomerServe)
            {
                var v = day6Session.State.CurrentVisit!;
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
        }

        Assert.True(startedRadioOnDay4);
        Assert.Equal(2, sq1Days["sq1_oldman_even_visit"]);
        Assert.Equal(4, sq1Days["sq1_oldman_visit_2"]);
        Assert.Equal(6, sq1Days["sq1_oldman_visit_3"]);
        Assert.Equal(8, sq1Days["sq1_oldman_visit_4"]);
        Assert.Equal(10, sq1Days["sq1_oldman_visit_5"]);
        Assert.True(day6Session.State.Story.HasFlag("sq1_visit_5"));
        Assert.True(day6Session.State.Story.HasFlag("sq2_got_radio"));
        Assert.True(day6Session.State.Story.HasFlag("sq3_candy_gift"));
    }

    [Fact]
    public void SilentRouterNode_AndRouterCycleGuard_ExecuteSafelyWithoutInfiniteLoop()
    {
        var session = CreateSession(1995);
        session.State.Story.SetFlag("sq1_visit_1", 1, 2);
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
                    Branches = new() { new DialogueBranchDef { Condition = "sq1_visit_1", NextNodeId = "routed" } },
                    NextNodeId = "fallback"
                },
                ["routed"] = new() { Id = "routed", Speaker = "周老伯", Text = "自动路由成功。" },
                ["fallback"] = new() { Id = "fallback", Speaker = "周老伯", Text = "兜底节点。" }
            }
        };

        var notes = new List<string>();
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
    public void Full20DayDailyPaperPlaythrough_TriggersAllFiveReaderChenChatsWithoutSqueezeLoss()
    {
        var session = CreateSession(2026);
        int guard = 0;
        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               guard++ < 1500)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                if (session.State.CounterItem is not null)
                {
                    session.TryStoreCounterItemInWarehouse();
                }
                session.ReadTodayPaper();
                session.OpenShopForToday();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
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
                else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
                {
                    var items = session.Economy.GetSellableItemsInCategory(session.State, session.Data, visit.RequestCategory.Value);
                    if (items.Count == 0 || !TryStageAndSellItem(session, items[0].Id))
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
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Equal(5, session.State.Story.GetFlag("sq5_chats"));
        Assert.True(session.State.Story.HasFlag("sq5_chat_4")); // Day 12 color_tv no longer squeezed out!
    }

    [Fact]
    public void TopicExpiryUrgency_PreventsSq5ColorTvFromBeingSqueezedOutOnDay12()
    {
        var session = CreateSession(1995);
        session.State.Day = 12; // quota = 6, maxStoryPerDay = 2
        session.State.Story.SetFlag("sq2_met", 1, 3);
        session.State.Story.SetFlag("sq3_candy_gift", 1, 9);
        session.State.Story.CompletedVisitDay["sq3_simin_money"] = 9;
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "working_radio", out _).Success);

        // Read Day 12 paper (unlocks 'color_tv', which ONLY exists on Day 12!)
        session.ReadTodayPaper();
        session.OpenShopForToday();

        // Day 12 has: sq1_oldman_son_farewell (prio 100), sq2_neighbor_radio_ready (prio 96),
        // sq3_simin_score (prio 85, non-urgent), AND sq5_reader_chat_colortv (prio 77, today-only topic!).
        // Reader Chen MUST NOT be squeezed out by the non-urgent cap!
        Assert.Contains(session.State.TodayQueue, v => v.ScheduledEventId == "sq1_oldman_son_farewell");
        Assert.Contains(session.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");
        Assert.Contains(session.State.TodayQueue, v => v.ScheduledEventId == "sq5_reader_chat_colortv");
        // Non-urgent sq3_simin_score gracefully defers to preserve trade slots.
        Assert.DoesNotContain(session.State.TodayQueue, v => v.ScheduledEventId == "sq3_simin_score");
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

        var notes = new List<string>();
        var active = session.Narrative.StartDialogue("locked_choices_test", session.State, session.Data, notes);
        Assert.NotNull(active);
        Assert.Equal(3, active!.Choices.Count); // 2 unavailable + 1 emergency fallback
        Assert.False(active.Choices[0].IsAvailable);
        Assert.False(active.Choices[1].IsAvailable);
        Assert.True(active.Choices[2].IsAvailable);
        Assert.True(active.Choices[2].IsFallback);

        bool staysOpen = session.Narrative.SelectChoice(active, 2, session.State, session.Data, notes);
        Assert.False(staysOpen);

        // 2. SQ2 sq2_neighbor_radio_ready uses CompleteOnFlags -> declining 'wait' does NOT permanently burn it!
        var sq2Session = CreateSession(1995);
        sq2Session.State.Cash = 200;
        sq2Session.State.Day = 7;
        sq2Session.State.Story.SetFlag("sq2_met", 1, 3);
        Assert.True(sq2Session.Economy.TryAddItemToWarehouse(sq2Session.State, sq2Session.Data, "working_radio", out _).Success);

        sq2Session.OpenShopForToday();
        Assert.Contains(sq2Session.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");

        while (sq2Session.State.Phase == GamePhase.CustomerServe &&
               sq2Session.State.CurrentVisit?.ScheduledEventId != "sq2_neighbor_radio_ready")
        {
            StepPassivelyOnce(sq2Session);
        }

        // Player clicks choice 1 ("wait", declining to deliver right now)
        sq2Session.SelectDialogueChoice(1);
        sq2Session.AdvanceDialogue();
        Assert.False(sq2Session.State.Story.HasFlag("sq2_got_radio"));
        Assert.False(sq2Session.State.Story.HasCompletedEvent("sq2_neighbor_radio_ready"));

        FinishDayPassively(sq2Session);
        sq2Session.ProceedFromSettlement();

        // Day 8 (after 1-day cooldown): sq2_neighbor_radio_ready is STILL available so player isn't soft-locked!
        Assert.Equal(8, sq2Session.State.Day);
        sq2Session.OpenShopForToday();
        Assert.Contains(sq2Session.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");
    }

    [Fact]
    public void LegacyVersion2Save_MigratesLegacyIds_UpgradesV2ToV3_AndResumesMidDialogueWithoutReExecutingOnEnter()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shopkeeper_v2_compat_{Guid.NewGuid():N}");
        var savesDir = Path.Combine(tempRoot, "saves");
        Directory.CreateDirectory(savesDir);

        try
        {
            var store = new SaveSlotStore(savesDir);
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
            repo.Mails["mail_father_day1"].LegacyIds.Add("legacy_mail_father_v1");
            repo.GetScheduledVisit("sq2_neighbor_intro")!.LegacyIds.Add("legacy_sq2_intro_v1");

            // 1. Version 2 save carrying legacy mail & event IDs rewrites them via LegacyIds during LoadState hydration.
            const string v2LegacyIdsJson = """
                {
                  "Version": 2,
                  "State": {
                    "Day": 6,
                    "Phase": "MorningBriefing",
                    "Cash": 240,
                    "Inventory": { "enamel_mug": 2 },
                    "UnlockedCommissions": ["comm_cloth_shoes", "comm_fix_radio", "comm_refurb_lamp"],
                    "Story": {
                      "Flags": { "sq2_met": 1 },
                      "ReadMailIds": ["legacy_mail_father_v1"],
                      "ClaimedMailAttachments": ["legacy_mail_father_v1"],
                      "CompletedVisitDay": { "main_day1_opening": 1, "legacy_sq2_intro_v1": 3 }
                    }
                  }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_1"), v2LegacyIdsJson);
            var loadedV2 = store.LoadSlot("slot_1");
            Assert.NotNull(loadedV2);

            var session = new GameSession(repo);
            session.LoadState(loadedV2!);
            Assert.Contains("mail_father_day1", session.State.Story.ReadMailIds);
            Assert.DoesNotContain("legacy_mail_father_v1", session.State.Story.ReadMailIds);
            Assert.Contains("mail_father_day1", session.State.Story.ClaimedMailAttachments);
            Assert.True(session.State.Story.DeliveredMailDays.ContainsKey("mail_father_day1"));
            Assert.True(session.State.Story.HasCompletedEvent("sq2_neighbor_intro"));
            Assert.Equal(3, session.State.Story.GetEventCompletedDay("sq2_neighbor_intro"));
            Assert.False(session.State.Story.CompletedVisitDay.ContainsKey("legacy_sq2_intro_v1"));

            // 2. Re-saving upgrades Version 2 -> Version 3 cleanly and round-trips migrated StoryState fields.
            store.SaveManual(2, session.State);
            var rawV3 = File.ReadAllText(store.GetSlotFilePath("slot_2"));
            using (var doc = JsonDocument.Parse(rawV3))
            {
                Assert.Equal(SaveSlotFile.CurrentVersion, doc.RootElement.GetProperty("Version").GetInt32());
            }
            var roundTripped = store.LoadSlot("slot_2");
            Assert.NotNull(roundTripped);
            Assert.Contains("mail_father_day1", roundTripped!.Story.ReadMailIds);
            Assert.True(roundTripped.Story.HasCompletedEvent("sq2_neighbor_intro"));

            // 3. Version 2 save paused mid-dialogue on a node with OnEnterActions resumes without re-executing OnEnter.
            repo.Dialogues["v2_onenter_resume_dlg"] = new DialogueGraphDef
            {
                Id = "v2_onenter_resume_dlg",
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
                            new DialogueActionDef { Type = DialogueActionType.AddFlagCounter, Target = "v2_resume_counter", Amount = 1 }
                        }
                    }
                }
            };
            const string v2MidDialogueJson = """
                {
                  "Version": 2,
                  "State": {
                    "Day": 6,
                    "Phase": "CustomerServe",
                    "Cash": 275,
                    "Story": {
                      "Flags": { "v2_resume_counter": 1 }
                    },
                    "TodayQueue": [
                      {
                        "VisitId": "d6_v1",
                        "ScheduledEventId": "legacy_sq2_intro_v1",
                        "CustomerId": "town_aunt_wang",
                        "DisplayName": "王婶",
                        "PortraitKey": "town_aunt",
                        "Kind": "StoryDialogue",
                        "DialogueId": "v2_onenter_resume_dlg"
                      }
                    ],
                    "CurrentCustomerIndex": 0,
                    "ActiveDialogueNodeId": "reward_node"
                  }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_3"), v2MidDialogueJson);
            var loadedMid = store.LoadSlot("slot_3");
            Assert.NotNull(loadedMid);

            var midSession = new GameSession(repo);
            midSession.LoadState(loadedMid!);
            Assert.Equal("reward_node", midSession.ActiveDialogue?.CurrentNode.Id);
            Assert.Equal("sq2_neighbor_intro", midSession.State.TodayQueue[0].ScheduledEventId);
            Assert.Equal(275, midSession.State.Cash);
            Assert.Equal(1, midSession.State.Story.GetFlag("v2_resume_counter"));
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
    public void OldSq3Save_SkipsRetiredVisits_HandlesLastQueueSlot_AndAllowsSiminOnDays5To13()
    {
        // 1. Retired SQ3 visits mid-queue and later in queue are skipped while preserving cash, stock, and remaining visits.
        const string legacyMidQueueJson = """
            {
              "Day": 8,
              "Phase": "CustomerServe",
              "Cash": 270,
              "Inventory": { "cloth_bundle": 1 },
              "Story": {
                "Flags": { "sq3_resolved": 1 },
                "QuestStages": { "sq3": 1 }
              },
              "TodayQueue": [
                { "VisitId": "past", "CustomerId": "npc_male_001", "Resolved": true },
                { "VisitId": "retired", "CustomerId": "customer_poor_zhou", "Kind": "StoryDialogue", "DialogueId": "sq3_zhou_return" },
                { "VisitId": "next", "CustomerId": "town_uncle_zhang", "Kind": "StoryDialogue", "DialogueId": "main_day9_midgame" },
                { "VisitId": "retired_later", "ScheduledEventId": "sq3_thief_strict_followup", "Kind": "StoryDialogue" }
              ],
              "CurrentCustomerIndex": 1,
              "ActiveDialogueNodeId": "repay"
            }
            """;

        var session = CreateSession(1995);
        var state = SaveManager.Deserialize(legacyMidQueueJson, session.Data);
        Assert.NotNull(state);
        session.LoadState(state!);
        Assert.Equal(new[] { "past", "next" }, state.TodayQueue.Select(visit => visit.VisitId));
        Assert.Equal("next", state.CurrentVisit?.VisitId);
        Assert.NotNull(session.ActiveDialogue);
        Assert.NotEqual("repay", state.ActiveDialogueNodeId);
        Assert.Equal(270, state.Cash);
        Assert.Equal(1, session.Economy.GetItemCount(state, "cloth_bundle"));
        Assert.Equal(0, state.Story.QuestStages.GetValueOrDefault("sq3"));

        session.LoadState(state);
        Assert.Equal("next", state.CurrentVisit?.VisitId);
        Assert.Equal(270, state.Cash);

        // 2. Retired SQ3 visit as the LAST/ONLY visit in TodayQueue cleanly enters ClosingSettlement without soft-lock.
        const string legacyLastSlotJson = """
            {
              "Day": 6,
              "Phase": "CustomerServe",
              "Cash": 180,
              "Story": {
                "Flags": { "sq3_resolved": 1, "sq3_helped": 1 },
                "QuestStages": { "sq3": 1 }
              },
              "TodayQueue": [
                { "VisitId": "only_retired", "ScheduledEventId": "sq3_thief_incident", "CustomerId": "customer_poor_zhou", "Kind": "StoryDialogue", "DialogueId": "sq3_zhou_steal" }
              ],
              "CurrentCustomerIndex": 0,
              "ActiveDialogueNodeId": "decide"
            }
            """;
        var lastSlotSession = CreateSession(1995);
        var lastSlotState = SaveManager.Deserialize(legacyLastSlotJson, lastSlotSession.Data);
        Assert.NotNull(lastSlotState);
        lastSlotSession.LoadState(lastSlotState!);
        Assert.Empty(lastSlotSession.State.TodayQueue);
        Assert.Equal(GamePhase.ClosingSettlement, lastSlotSession.State.Phase);
        Assert.Null(lastSlotSession.ActiveDialogue);
        Assert.Null(lastSlotSession.State.ActiveVisitSnapshot);
        Assert.Equal(180 - lastSlotSession.Data.Config.DailyUtilityCost, lastSlotSession.State.Cash);

        // 3. V2 SaveSlotStore load in MorningBriefing with legacy sq3 flags & retired Zhou mails still triggers Simin on Days 5-13.
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shopkeeper_old_sq3_v2_{Guid.NewGuid():N}");
        var savesDir = Path.Combine(tempRoot, "saves");
        Directory.CreateDirectory(savesDir);
        try
        {
            var store = new SaveSlotStore(savesDir);
            const string v2MorningOldSq3Json = """
                {
                  "Version": 2,
                  "State": {
                    "Day": 5,
                    "Phase": "MorningBriefing",
                    "Cash": 240,
                    "Inventory": { "enamel_mug": 1 },
                    "Story": {
                      "Flags": { "sq3_resolved": 1, "sq3_helped": 1, "sq3_strict": 1 },
                      "QuestStages": { "sq3": 2 },
                      "ReadMailIds": ["mail_father_day1", "mail_sq3_zhou_strict_day12", "mail_sq3_zhou_helped_day15"],
                      "DeliveredMailDays": { "mail_sq3_zhou_strict_day12": 12, "mail_sq3_zhou_helped_day15": 15 },
                      "CompletedVisitDay": { "main_day1_opening": 1, "sq3_thief_incident": 4 }
                    }
                  }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_1"), v2MorningOldSq3Json);
            var loadedMorning = store.LoadSlot("slot_1");
            Assert.NotNull(loadedMorning);

            var siminSession = CreateSession(1995);
            siminSession.LoadState(loadedMorning!);
            Assert.Equal(GamePhase.MorningBriefing, siminSession.State.Phase);
            Assert.False(siminSession.State.Story.QuestStages.ContainsKey("sq3"));
            Assert.DoesNotContain(
                siminSession.PressAndMail.GetAvailableMails(siminSession.State, siminSession.Data),
                m => m.Id.StartsWith("mail_sq3_zhou_", StringComparison.Ordinal));

            siminSession.OpenShopForToday();
            Assert.Contains(siminSession.State.TodayQueue, v => v.ScheduledEventId == "sq3_simin_first");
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
    public void GameDataValidator_DetectsStaticStoryBugsAndMarkdownRoundTripsNewSyntax()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        // Inject multiple static bugs: duplicate event, unreachable topic, temporal contradiction,
        // unknown flag producer, never-unlocked event, soft-lock choice node, unreachable node & cycle
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "main_day1_opening", // duplicate!
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            MinDay = 1,
            MaxDay = 1
        });
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "bad_schedule_event",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 5 },
            Lock = new StoryPrerequisiteLockDef
            {
                RequiresUnlock = true,
                RequiredFlags = new() { "ghost_never_set_flag" },
                RequiredTodayTopics = new() { "color_tv" }, // color_tv is only on Day 12, outside Days 2..5!
                RequiredDeliveredMails = new() { "mail_father_day19" } // Day 19 > maxDay 5!
            }
        });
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
        Assert.Contains(errors, e => e.Contains("mail_father_day19") && e.Contains("temporally impossible"));
        Assert.Contains(errors, e => e.Contains("bad_schedule_event") && e.Contains("never unlocked"));
        Assert.Contains(errors, e => e.Contains("soft-lock risk"));
        Assert.Contains(errors, e => e.Contains("orphan") && e.Contains("unreachable"));
        Assert.Contains(errors, e => e.Contains("loop_a") && e.Contains("infinite dialogue cycle"));

        // Verify Markdown round-trip of all new syntax extensions
        const string extendedMd = """
            ---
            id: ext_syntax_test
            entry: start
            route: var:route_key==alt & event:sq3_simin_first -> alt_entry
            ---

            ## start
            - speaker: 余思敏
            - portrait: t3
            - expression: warm
            - enter: UnlockStory sq3_simin_score, SetStoryVar route_key primary
            - branch: sq3_candy_gift -> branch_a
            - next: end_node

            主线入口台词。

            ## alt_entry
            - speaker: 余思敏
            - portrait: t3
            - expression: smile

            条件入口台词。

            ### Choices
            - [检查继承变量和前置事件] -> end_node
              - requireVars: route_key=alt
              - requireEvents: sq3_simin_first
              - forbidEvents: sq3_simin_score
              - requireUnlocked: sq3_simin_score
              - do: ClearStoryVar route_key, CompleteEvent sq3_simin_score
            - [结束]

            ## branch_a
            - speaker: 余思敏
            - portrait: t3
            - next: end_node

            分支节点。

            ## end_node
            - speaker: 余思敏
            - portrait: t3

            结束。
            """;

        var parsed = DialogueMarkdown.Parse(extendedMd);
        Assert.Single(parsed.EntryBranches);
        Assert.Equal("alt_entry", parsed.EntryBranches[0].NextNodeId);
        Assert.Single(parsed.Nodes["start"].Branches);
        Assert.Equal("branch_a", parsed.Nodes["start"].Branches[0].NextNodeId);
        Assert.Equal("primary", parsed.Nodes["start"].OnEnterActions[1].Value);

        var c0 = parsed.Nodes["alt_entry"].Choices[0];
        Assert.Equal("alt", c0.RequiredVars["route_key"]);
        Assert.Equal(["sq3_simin_first"], c0.RequiredEvents);
        Assert.Equal(["sq3_simin_score"], c0.ForbiddenEvents);
        Assert.Equal(["sq3_simin_score"], c0.RequiredUnlocked);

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
                    { "id": "sq6", "title": "支线六 · 遗落的信件", "inheritedStateKeys": ["sq6_found_letter"] }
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
            Assert.Contains(repo.StoryRules.ItemDirectives, d => d.Id == "sq2_broken_radio_supply");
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
    public void RelativeDelayTriggers_RejectWhenPrerequisiteMissing_AndLockUnlockKeyGatesWithoutExplicitFlag()
    {
        var session = CreateSession(1995);
        session.State.Day = 5;

        // 1. MinDaysAfterEvent MUST reject when event has never completed
        var afterEvtTime = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MinDaysAfterEvent = new() { ["sq3_simin_first"] = 2 }
        };
        Assert.False(session.Story.EvaluateTimeTrigger(afterEvtTime, null, null, session.State, session.Data));

        session.State.Story.CompletedVisitDay["sq3_simin_first"] = 4;
        Assert.False(session.Story.EvaluateTimeTrigger(afterEvtTime, null, null, session.State, session.Data)); // 5 - 4 < 2
        session.State.Day = 6;
        Assert.True(session.Story.EvaluateTimeTrigger(afterEvtTime, null, null, session.State, session.Data)); // 6 - 4 >= 2

        // 2. MinDaysAfterFlag MUST reject when flag is not set
        var afterFlagTime = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MinDaysAfterFlag = new() { ["sq3_candy_sale"] = 1 }
        };
        Assert.False(session.Story.EvaluateTimeTrigger(afterFlagTime, null, null, session.State, session.Data));
        session.State.Story.SetFlag("sq3_candy_sale", 1, 6);
        Assert.False(session.Story.EvaluateTimeTrigger(afterFlagTime, null, null, session.State, session.Data)); // same day
        session.State.Day = 7;
        Assert.True(session.Story.EvaluateTimeTrigger(afterFlagTime, null, null, session.State, session.Data));

        // 3. MinDaysAfterUnlock MUST reject when key is not unlocked
        var afterUnlockTime = new StoryTimeTriggerDef { MinDay = 1, MinDaysAfterUnlock = 2 };
        Assert.False(session.Story.EvaluateTimeTrigger(afterUnlockTime, null, "custom_key", session.State, session.Data));
        session.Story.UnlockStoryId("custom_key", session.State, session.Data); // Day 7
        Assert.False(session.Story.EvaluateTimeTrigger(afterUnlockTime, null, "custom_key", session.State, session.Data));
        session.State.Day = 9;
        Assert.True(session.Story.EvaluateTimeTrigger(afterUnlockTime, null, "custom_key", session.State, session.Data));

        // 4. Setting Lock.UnlockKey without RequiresUnlock=true STILL gates on that UnlockKey
        var implicitUnlockLock = new StoryPrerequisiteLockDef { UnlockKey = "secret_gate" };
        Assert.True(implicitUnlockLock.NeedsUnlock);
        Assert.False(session.Story.EvaluateLock(implicitUnlockLock, null, session.State, session.Data));
        session.Story.UnlockStoryId("secret_gate", session.State, session.Data);
        Assert.True(session.Story.EvaluateLock(implicitUnlockLock, null, session.State, session.Data));
    }

    [Fact]
    public void MailDeliveryDay_ComputesAccuratePrereqDay_AndGuardsCyclicMailDependencies()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Mails["mail_chain_a"] = new MailDef
        {
            Id = "mail_chain_a",
            Day = 12,
            Sender = "张叔",
            Title = "链式信A",
            Body = "A"
        };
        repo.Mails["mail_chain_b"] = new MailDef
        {
            Id = "mail_chain_b",
            Day = 5,
            Time = new StoryTimeTriggerDef
            {
                MinDay = 5,
                MinDaysAfterMailDelivered = new() { ["mail_chain_a"] = 2 }
            },
            Lock = new StoryPrerequisiteLockDef
            {
                RequiredDeliveredMails = new() { "mail_chain_a" }
            },
            Sender = "张叔",
            Title = "链式信B",
            Body = "B"
        };
        repo.Mails["mail_unlock_only"] = new MailDef
        {
            Id = "mail_unlock_only",
            Day = 1,
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true },
            Sender = "张叔",
            Title = "即时解锁信",
            Body = "U"
        };
        // Cyclic mails must NOT stack-overflow
        repo.Mails["mail_cycle_a"] = new MailDef
        {
            Id = "mail_cycle_a",
            Day = 1,
            Lock = new StoryPrerequisiteLockDef { RequiredDeliveredMails = new() { "mail_cycle_b" } },
            Sender = "环A",
            Title = "环A",
            Body = "A"
        };
        repo.Mails["mail_cycle_b"] = new MailDef
        {
            Id = "mail_cycle_b",
            Day = 1,
            Lock = new StoryPrerequisiteLockDef { RequiredDeliveredMails = new() { "mail_cycle_a" } },
            Sender = "环B",
            Title = "环B",
            Body = "B"
        };

        var session = new GameSession(repo);
        session.StartNewGame(1995);

        // Unlock mail_unlock_only on Day 8 -> display day must be 8, not 1
        session.State.Day = 8;
        session.Story.UnlockStoryId("mail_unlock_only", session.State, session.Data);
        var day8Mails = session.PressAndMail.GetAvailableMails(session.State, session.Data);
        var unlockedMail = Assert.Single(day8Mails, m => m.Id == "mail_unlock_only");
        Assert.Equal(8, session.PressAndMail.GetMailDisplayDay(session.State, unlockedMail));

        // Cyclic mails are simply unavailable and never crash
        Assert.DoesNotContain(day8Mails, m => m.Id is "mail_cycle_a" or "mail_cycle_b");

        // Mail B waits for Mail A (Day 12) + 2 days -> unavailable Day 13, delivered Day 14 with display day 14
        session.State.Day = 13;
        Assert.DoesNotContain(session.PressAndMail.GetAvailableMails(session.State, session.Data), m => m.Id == "mail_chain_b");

        session.State.Day = 14;
        var day14Mails = session.PressAndMail.GetAvailableMails(session.State, session.Data);
        var chainB = Assert.Single(day14Mails, m => m.Id == "mail_chain_b");
        Assert.Equal(14, session.PressAndMail.GetMailDisplayDay(session.State, chainB));

        // First wooden_toy sale on Day 15 (before sq4_stage_5) -> mail_yy_toy_thanks_day10 displays Day 15 (not Day 10)
        session.State.Day = 15;
        session.State.Story.AddFlag("sq4_toy_sales", 1, 15);
        var day15Mails = session.PressAndMail.GetAvailableMails(session.State, session.Data);
        var yyMail = Assert.Single(day15Mails, m => m.Id == "mail_yy_toy_thanks_day10");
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

        // Malformed expressions fail closed at runtime
        Assert.False(session.Story.EvaluateConditionExpression("sq3_candy_gift &", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("(sq3_candy_gift", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("sq3_candy_gift) & true", session.State, session.Data));
        Assert.False(session.Story.EvaluateConditionExpression("vars:route_key==cash", session.State, session.Data));

        // Static validator catches condition syntax/reference errors, parity impossibility, cycles, and directive/milestone errors
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.Dialogues["cond_validation_test"] = new DialogueGraphDef
        {
            Id = "cond_validation_test",
            EntryNodeId = "start",
            EntryBranches = new()
            {
                new DialogueBranchDef { Condition = "(sq3_candy_gift", NextNodeId = "end" },
                new DialogueBranchDef { Condition = "vars:route_key==cash", NextNodeId = "end" },
                new DialogueBranchDef { Condition = "event:missing_evt | mail_read:missing_mail | item:missing_item>=1", NextNodeId = "end" },
                new DialogueBranchDef { Condition = "unlocked:never_unlocked_cond | ghost_cond_flag", NextNodeId = "end" }
            },
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Text = "互补纯条件选项不应误报软锁",
                    Choices = new()
                    {
                        new DialogueChoiceDef { Text = "已送过棒棒糖", RequiredFlags = new() { "sq3_candy_gift" }, NextNodeId = "end" },
                        new DialogueChoiceDef { Text = "未送过棒棒糖", ForbiddenFlags = new() { "sq3_candy_gift" }, NextNodeId = "end" }
                    }
                },
                ["end"] = new() { Id = "end", Text = "结束" }
            }
        };
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "parity_impossible_evt",
            CustomerId = "town_aunt_wang",
            DialogueId = "cond_validation_test",
            Time = new StoryTimeTriggerDef { Day = 5, EvenDaysOnly = true }
        });
        repo.Mails["cyclic_mail_1"] = new MailDef
        {
            Id = "cyclic_mail_1",
            Day = 2,
            Time = new StoryTimeTriggerDef { MinDay = 2, MaxDay = 3 },
            Lock = new StoryPrerequisiteLockDef
            {
                RequiredDeliveredMails = new() { "cyclic_mail_2" },
                RequiredCompletedEvents = new() { "main_day20_inheritance" } // Day 20 > MaxDay 3!
            },
            Sender = "测",
            Title = "测1",
            Body = "1"
        };
        repo.Mails["cyclic_mail_2"] = new MailDef
        {
            Id = "cyclic_mail_2",
            Day = 2,
            Lock = new StoryPrerequisiteLockDef { RequiredDeliveredMails = new() { "cyclic_mail_1" } },
            Sender = "测",
            Title = "测2",
            Body = "2"
        };
        repo.StoryRules.ItemDirectives.Add(new StoryItemDirectiveDef
        {
            Id = "bad_pity_directive",
            ItemId = "broken_radio",
            PityDays = new() { 25 },
            Lock = new StoryPrerequisiteLockDef { UnlockKey = "never_unlocked_directive_key" }
        });

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("unclosed '('"));
        Assert.Contains(errors, e => e.Contains("unknown prefix") && e.Contains("vars:route_key==cash"));
        Assert.Contains(errors, e => e.Contains("unknown event 'missing_evt'"));
        Assert.Contains(errors, e => e.Contains("unknown mail 'missing_mail'"));
        Assert.Contains(errors, e => e.Contains("unknown item 'missing_item'"));
        Assert.Contains(errors, e => e.Contains("never_unlocked_cond"));
        Assert.Contains(errors, e => e.Contains("ghost_cond_flag"));
        Assert.Contains(errors, e => e.Contains("parity_impossible_evt") && e.Contains("evenDaysOnly"));
        Assert.Contains(errors, e => e.Contains("cyclic_mail_") && e.Contains("circular prerequisite dependency cycle"));
        Assert.Contains(errors, e => e.Contains("cyclic_mail_1") && e.Contains("temporally impossible"));
        Assert.Contains(errors, e => e.Contains("bad_pity_directive") && e.Contains("pityDay 25"));
        Assert.Contains(errors, e => e.Contains("never_unlocked_directive_key"));
        Assert.DoesNotContain(errors, e => e.Contains("cond_validation_test") && e.Contains("soft-lock risk"));
    }

    [Fact]
    public void MidDialogueSaveReload_PreservesSnapshot_OnCompleteRecords_AndFixesLegacyV1V2EdgeCases()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"shopkeeper_v3_edge_{Guid.NewGuid():N}");
        var savesDir = Path.Combine(tempRoot, "saves");
        Directory.CreateDirectory(savesDir);

        try
        {
            var store = new SaveSlotStore(savesDir);
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

            // 1. V3 mid-dialogue save/load preserves PreVisitSnapshot so RecordedFlags/RecordedVars are NOT lost!
            repo.Dialogues["sq3_simin_first"].Nodes["goodbye"].OnEnterActions.Add(
                new DialogueActionDef { Type = DialogueActionType.SetStoryVar, Target = "test_route", Value = "greeted" });
            var session = new GameSession(repo);
            session.StartNewGame(1995);
            session.State.Cash = 200;
            session.State.Day = repo.GetScheduledVisit("sq3_simin_first")!.GetEffectiveTimeTrigger().MinDay!.Value;
            session.State.Phase = GamePhase.MorningBriefing;
            session.State.Story.SetFlag("sq1_visit_1", 1, 2);
            session.OpenShopForToday();

            while (session.State.Phase == GamePhase.CustomerServe &&
                   session.State.CurrentVisit?.ScheduledEventId != "sq3_simin_first")
            {
                StepPassivelyOnce(session);
            }
            Assert.Equal("sq3_simin_first", session.State.CurrentVisit?.ScheduledEventId);
            while (session.ActiveDialogue is { } dialogue && dialogue.CurrentNode.Id != "goodbye")
            {
                if (dialogue.Choices.Count > 0) session.SelectDialogueChoice(0);
                else session.AdvanceDialogue();
            }
            Assert.Equal("goodbye", session.ActiveDialogue?.CurrentNode.Id);

            store.SaveManual(1, session.State);
            var reloadedState = store.LoadSlot("slot_1");
            Assert.NotNull(reloadedState);
            Assert.NotNull(reloadedState!.ActiveVisitSnapshot);

            var reloadedSession = new GameSession(repo);
            reloadedSession.LoadState(reloadedState);
            Assert.Equal("goodbye", reloadedSession.ActiveDialogue?.CurrentNode.Id);
            reloadedSession.AdvanceDialogue();

            Assert.True(reloadedSession.State.Story.EventRecords.TryGetValue("sq3_simin_first", out var incRec));
            Assert.Equal("greeted", incRec!.RecordedVars["test_route"]);
            Assert.Equal(1, incRec.RecordedFlags["sq3_simin_met"]);

            // 2. evt.OnComplete.Actions mutations are captured into EventRecords.RecordedVars
            repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
            {
                Id = "oncomplete_record_evt",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                OnComplete = new StoryOutcomeDef
                {
                    Actions = new() { new DialogueActionDef { Type = DialogueActionType.SetStoryVar, Target = "oncomplete_tag", Value = "captured" } }
                }
            });
            var ocVisit = new CustomerVisit
            {
                ScheduledEventId = "oncomplete_record_evt",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                QueueSlot = 1
            };
            var ocSnap = reloadedSession.Story.CaptureVisitSnapshot(ocVisit, reloadedSession.State);
            reloadedSession.Story.CompleteStoryVisit(ocVisit, ocSnap, reloadedSession.State, repo, new List<string>());
            Assert.Equal("captured", reloadedSession.State.Story.EventRecords["oncomplete_record_evt"].RecordedVars["oncomplete_tag"]);

            // 3. V2 save with burned sq2_neighbor_radio_ready (CompletedVisitDay set without sq2_got_radio) is rescued!
            //    AND Day 14 sq1_oldman_son_farewell backfills FlagSetDay so mail_sq1_zhou_son_day13 waits for Day 15!
            const string v2RescueAndBackfillJson = """
                {
                  "Version": 2,
                  "State": {
                    "Day": 14,
                    "Phase": "MorningBriefing",
                    "Cash": 220,
                    "Inventory": { "working_radio": 1 },
                    "Story": {
                      "Flags": { "sq2_met": 1, "sq1_completed": 1 },
                      "CompletedVisitDay": {
                        "sq2_neighbor_radio_ready": 7,
                        "sq1_oldman_son_farewell": 14
                      }
                    }
                  }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_3"), v2RescueAndBackfillJson);
            var rescueState = store.LoadSlot("slot_3");
            Assert.NotNull(rescueState);
            var rescueSession = new GameSession(repo);
            rescueSession.LoadState(rescueState!);

            Assert.False(rescueSession.State.Story.HasCompletedEvent("sq2_neighbor_radio_ready"));
            Assert.Equal(14, rescueSession.State.Story.FlagSetDay["sq1_completed"]);
            // mail_sq1_zhou_son_day13 requires minDaysAfterFlag=1 -> MUST NOT arrive on Day 14!
            Assert.DoesNotContain(
                rescueSession.PressAndMail.GetAvailableMails(rescueSession.State, repo),
                m => m.Id == "mail_sq1_zhou_son_day13");

            rescueSession.OpenShopForToday();
            Assert.Contains(rescueSession.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");
            FinishDayPassively(rescueSession);
            rescueSession.ProceedFromSettlement();

            // Day 15: mail_sq1_zhou_son_day13 arrives and displays Day 15!
            Assert.Equal(15, rescueSession.State.Day);
            var sonMail = Assert.Single(
                rescueSession.PressAndMail.GetAvailableMails(rescueSession.State, repo),
                m => m.Id == "mail_sq1_zhou_son_day13");
            Assert.Equal(15, rescueSession.PressAndMail.GetMailDisplayDay(rescueSession.State, sonMail));

            // 4. Unsupported future Version=99 save is cleanly rejected
            const string futureVersionJson = """
                {
                  "Version": 99,
                  "State": { "Day": 5, "Phase": "MorningBriefing", "Cash": 200 }
                }
                """;
            File.WriteAllText(store.GetSlotFilePath("slot_4"), futureVersionJson);
            Assert.Null(store.LoadSlot("slot_4"));
            Assert.True(store.GetSlot("slot_4").IsCorrupted);

            // 5. Version 1 raw GameState remains readable and hydrates FlagSetDay cleanly
            const string realV1RawJson = """
                {
                  "Day": 5,
                  "Phase": "MorningBriefing",
                  "Cash": 187,
                  "Inventory": { "broken_radio": 1, "enamel_mug": 1, "radio_parts": 1 },
                  "UnlockedCommissions": ["comm_cloth_shoes", "comm_fix_radio", "comm_refurb_lamp"],
                  "Story": {
                    "Flags": { "sq2_met": 1 },
                    "ReadMailIds": ["mail_father_day1"],
                    "ClaimedMailAttachments": ["mail_father_day1"],
                    "CompletedVisitDay": { "main_day1_opening": 1, "sq2_neighbor_intro": 3 }
                  },
                  "RngSeed": 1995,
                  "RngStep": 26,
                  "CurrentVisit": null
                }
                """;
            var v1State = SaveManager.Deserialize(realV1RawJson);
            Assert.NotNull(v1State);
            var v1Session = new GameSession(repo);
            v1Session.LoadState(v1State!);
            Assert.True(v1Session.State.Story.HasCompletedEvent("sq2_neighbor_intro"));
            Assert.Equal(3, v1Session.State.Story.FlagSetDay["sq2_met"]);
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
    public void SchedulerAndCommissions_RespectPinnedRecurringSlot_QueueSaturation_ParityUrgency_AndDynamicCommissionLocks()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());

        // 1. Pinned recurring visit at Slot #1 must not be displaced by an unpinned story visit
        repo.ScheduledVisits.Clear();
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "unpinned_story",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Priority = 95,
            Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }
        });
        repo.StoryRules.RecurringVisits.Clear();
        repo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "pinned_slot1_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            Time = new StoryTimeTriggerDef { CustomerSlot = 1 }
        });

        var slotSession = new GameSession(repo);
        slotSession.StartNewGame(1995);
        slotSession.State.Day = 5;
        slotSession.OpenShopForToday();

        Assert.Equal("pinned_slot1_recurring", slotSession.State.TodayQueue[0].RecurringRuleId);
        Assert.Equal("unpinned_story", slotSession.State.TodayQueue[1].ScheduledEventId);

        // 2. Parity-aware last-chance urgency: minDay 10, maxDay 11, evenDaysOnly -> Day 10 IS last chance!
        var parityEvt = new ScheduledStoryVisitDef
        {
            Id = "parity_evt",
            CustomerId = "customer_oldman",
            DialogueId = "sq1_oldman_regular",
            Priority = 70,
            Time = new StoryTimeTriggerDef { MinDay = 10, MaxDay = 11, EvenDaysOnly = true }
        };
        Assert.True(slotSession.Story.IsEventUrgent(
            parityEvt,
            parityEvt.GetEffectiveTimeTrigger(),
            parityEvt.GetEffectiveLock(),
            currentDay: 10,
            repo));

        // 3. Queue saturation: 5 urgent non-pinned stories on a quota=5 day still reserve recurring buyer + >=1 ordinary trade slot
        var satRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        satRepo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "sq4_test_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            SalesCounterFlag = "sq4_toy_sales"
        });
        satRepo.ScheduledVisits.Clear();
        string[] customers = ["town_aunt_wang", "town_uncle_zhang", "customer_oldman", "customer_neighbor_li", "customer_simin"];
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

        Assert.Equal(5, satSession.State.TodayQueue.Count);
        Assert.Contains(satSession.State.TodayQueue, v => v.RecurringRuleId == "sq4_test_recurring");
        Assert.Contains(satSession.State.TodayQueue, v => v.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);

        // 4. End-to-end locked commission with Time + Lock + OnCompleteUnlocks + OnCompleteActions
        var commRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        commRepo.Mails["comm_done_mail"] = new MailDef
        {
            Id = "comm_done_mail",
            Day = 1,
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true },
            Sender = "林婆婆",
            Title = "特制布鞋做好了",
            Body = "多谢照顾。"
        };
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
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true, RequiredFlags = new() { "sq2_met" } },
            OnCompleteUnlocks = new() { "comm_done_mail" },
            OnCompleteActions = new() { new DialogueActionDef { Type = DialogueActionType.SetStoryVar, Target = "secret_crafted", Value = "yes" } }
        };
        var commSession = new GameSession(commRepo);
        commSession.StartNewGame(1995);
        Assert.True(commSession.Economy.TryAddItemToWarehouse(commSession.State, commSession.Data, "cloth_bundle", out _).Success);

        // Locked initially (Day 1, not unlocked, no sq2_met)
        Assert.False(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        commSession.Story.UnlockStoryId("comm_secret_craft", commSession.State, commRepo);
        commSession.State.Story.SetFlag("sq2_met", 1, 2);
        // Still locked on Day 2 (Time.MinDay = 3)
        commSession.State.Day = 2;
        Assert.False(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        // Unlocked on Day 3 -> start commission -> completes on Day 4 morning -> unlocks mail & sets story var!
        commSession.State.Day = 3;
        Assert.True(commSession.Commissions.IsUnlocked(commSession.State, commRepo.Commissions["comm_secret_craft"], commRepo));
        Assert.True(commSession.StartCommission("comm_secret_craft").Success);
        commSession.OpenShopForToday();
        FinishDayPassively(commSession);
        commSession.ProceedFromSettlement();

        Assert.Equal(4, commSession.State.Day);
        Assert.Equal("yes", commSession.State.Story.GetVar("secret_crafted"));
        Assert.True(commSession.State.Story.IsUnlocked("comm_done_mail"));
        Assert.Contains(commSession.PressAndMail.GetAvailableMails(commSession.State, commRepo), m => m.Id == "comm_done_mail");
    }

    [Fact]
    public void MidDayPaperRead_InjectsReaderChenIntoRemainingQueueWithoutMutatingPastOrRecurringSlots()
    {
        // 1. Day 1: open shop WITHOUT reading newspaper, then read newspaper during CustomerServe (on Customer #1).
        var paperRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        paperRepo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "sq4_test_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            SalesCounterFlag = "sq4_toy_sales"
        });
        var session = new GameSession(paperRepo);
        session.StartNewGame(1995);
        session.OpenShopForToday();

        Assert.Equal(5, session.State.TodayQueue.Count);
        Assert.Equal("main_day1_opening", session.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal("sq4_test_recurring", session.State.TodayQueue[1].RecurringRuleId);
        Assert.DoesNotContain(session.State.TodayQueue, v => v.CustomerId == "customer_reader_chen");

        var activeNodeBefore = session.ActiveDialogue?.CurrentNode.Id;
        session.ReadTodayPaper();

        Assert.Equal(5, session.State.TodayQueue.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, session.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
        Assert.Equal(0, session.State.CurrentCustomerIndex);
        Assert.Equal("main_day1_opening", session.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal(activeNodeBefore, session.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal("sq4_test_recurring", session.State.TodayQueue[1].RecurringRuleId);

        int chenIdx = session.State.TodayQueue.FindIndex(v => v.ScheduledEventId == "sq5_reader_chat_day1");
        Assert.True(chenIdx > session.State.CurrentCustomerIndex, $"Expected Reader Chen after index 0, got {chenIdx}");
        Assert.Equal(chenIdx + 1, session.State.TodayQueue[chenIdx].QueueSlot);

        // Advance through the rest of Day 1 and verify Reader Chen's dialogue actually triggers and completes.
        FinishDayPassively(session);
        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        Assert.True(session.State.Story.HasFlag("sq5_chat_1"));
        Assert.Equal(1, session.State.Story.GetFlag("sq5_chats"));

        // 2. Reading paper on the VERY LAST customer cannot mutate current/past slots or grow queue.
        var lateSession = new GameSession(paperRepo);
        lateSession.StartNewGame(1995);
        lateSession.OpenShopForToday();
        while (lateSession.State.Phase == GamePhase.CustomerServe &&
               lateSession.State.CurrentCustomerIndex < lateSession.State.TodayQueue.Count - 1)
        {
            StepPassivelyOnce(lateSession);
        }
        Assert.Equal(lateSession.State.TodayQueue.Count - 1, lateSession.State.CurrentCustomerIndex);
        var lastVisitBefore = lateSession.State.CurrentVisit!;
        lateSession.ReadTodayPaper();
        Assert.Equal(5, lateSession.State.TodayQueue.Count);
        Assert.Same(lastVisitBefore, lateSession.State.CurrentVisit);
        Assert.DoesNotContain(lateSession.State.TodayQueue, v => v.CustomerId == "customer_reader_chen");

        // 3. Day 12: mid-day paper read unlocks last-chance 'color_tv' even when 2 stories are already queued,
        //    while still preserving recurring buyer and ordinary trade slots.
        var day12Session = new GameSession(paperRepo);
        day12Session.StartNewGame(1995);
        day12Session.State.Day = 12; // quota = 6, maxStoryPerDay = 2, maxUrgentNonPinned = 4
        day12Session.State.Story.SetFlag("sq2_met", 1, 3);
        Assert.True(day12Session.Economy.TryAddItemToWarehouse(day12Session.State, day12Session.Data, "working_radio", out _).Success);
        day12Session.OpenShopForToday();

        Assert.Equal(6, day12Session.State.TodayQueue.Count);
        Assert.Contains(day12Session.State.TodayQueue, v => v.ScheduledEventId == "sq1_oldman_son_farewell");
        Assert.Contains(day12Session.State.TodayQueue, v => v.ScheduledEventId == "sq2_neighbor_radio_ready");
        Assert.DoesNotContain(day12Session.State.TodayQueue, v => v.ScheduledEventId == "sq5_reader_chat_colortv");

        day12Session.ReadTodayPaper();
        Assert.Equal(6, day12Session.State.TodayQueue.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, day12Session.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
        Assert.Contains(day12Session.State.TodayQueue, v => v.ScheduledEventId == "sq5_reader_chat_colortv");
        Assert.Contains(day12Session.State.TodayQueue, v => v.RecurringRuleId == "sq4_test_recurring");
        Assert.Contains(day12Session.State.TodayQueue, v => v.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);
    }

    [Fact]
    public void MidDaySameDayUnlock_Slot1CustomerUnlocksSlot3Customer_AndHonorsFallbackCapAndDedup()
    {
        // 1. Same-day Slot #1 customer unlocks Slot #3 customer via UnlockStory + SetStoryVar,
        //    preserving TodayQueue.Count, QueueSlot, and inherited state.
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.StoryRules.Arcs.Add(new StoryArcDef
        {
            Id = "same_day_arc",
            Title = "同日联动测试",
            InheritedStateKeys = new() { "same_day_token" }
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
            - enter: UnlockStory same_day_slot3, SetStoryVar same_day_token relayed

            待会儿第三位来的张叔，我让他顺道来找你。
            """);
        repo.Dialogues["same_day_s3_dlg"] = DialogueMarkdown.Parse("""
            ---
            id: same_day_s3_dlg
            entry: start
            route: var:same_day_token==relayed -> relayed_node
            ---

            ## start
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
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "same_day_slot3",
                StoryArcId = "same_day_arc",
                CustomerId = "town_uncle_zhang",
                DialogueId = "same_day_s3_dlg",
                Priority = 90,
                InheritFromEvents = new() { "same_day_slot1" },
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 3 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            }
        });

        repo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "sq4_test_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            SalesCounterFlag = "sq4_toy_sales"
        });
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5; // quota = 5
        session.OpenShopForToday();

        Assert.Equal(5, session.State.TodayQueue.Count);
        Assert.Equal("same_day_slot1", session.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal("sq4_test_recurring", session.State.TodayQueue[1].RecurringRuleId);
        Assert.DoesNotContain(session.State.TodayQueue, v => v.ScheduledEventId == "same_day_slot3");

        // Finish Slot #1 customer -> triggers CompleteStoryVisit + RefreshRemainingQueue before moving to Slot #2.
        session.AdvanceDialogue();

        Assert.Equal(1, session.State.CurrentCustomerIndex);
        Assert.Equal(5, session.State.TodayQueue.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, session.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
        Assert.Equal("same_day_slot3", session.State.TodayQueue[2].ScheduledEventId);
        Assert.Equal(3, session.State.TodayQueue[2].QueueSlot);
        Assert.Equal("relayed", session.State.TodayQueue[2].InheritedVars["same_day_token"]);

        // Step past Slot #2 (recurring buyer) -> Slot #3 opens directly on inherited route!
        session.DeclineCurrentTrade();
        Assert.Equal(2, session.State.CurrentCustomerIndex);
        Assert.Equal("same_day_slot3", session.State.CurrentVisit?.ScheduledEventId);
        Assert.Equal("relayed_node", session.ActiveDialogue?.CurrentNode.Id);
        Assert.True(session.State.Story.HasFlag("same_day_s3_done"));

        // 2. Mid-day ReadMail unlocks: fallback when CustomerSlot collides with SQ4 recurring slot,
        //    windowed MinCustomerSlot/MaxCustomerSlot, character dedup, and non-urgent daily story cap.
        var mailRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        mailRepo.Mails["midday_unlock_mail"] = new MailDef
        {
            Id = "midday_unlock_mail",
            Day = 5,
            Sender = "张叔",
            Title = "今日加急安排",
            Body = "读完信后安排后续街坊登门。",
            OnReadUnlocks = new()
            {
                "mail_slot2_fallback",
                "mail_window_4_5",
                "mail_same_customer_blocked",
                "mail_non_urgent_cap_blocked"
            }
        };
        mailRepo.ScheduledVisits.Clear();
        mailRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "opening_s1",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "mail_slot2_fallback",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 90,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 2 }, // slot 2 is SQ4 collector -> shifts to slot 3!
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            },
            new ScheduledStoryVisitDef
            {
                Id = "mail_window_4_5",
                CustomerId = "customer_reader_chen",
                DialogueId = "sq5_chen_paper_chat",
                Priority = 85,
                Urgent = true,
                Time = new StoryTimeTriggerDef { Day = 5, MinCustomerSlot = 4, MaxCustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            },
            new ScheduledStoryVisitDef
            {
                Id = "mail_same_customer_blocked",
                CustomerId = "town_aunt_wang", // already at slot 1, AllowSameCustomerMultipleVisits = false!
                DialogueId = "main_day1_opening",
                Priority = 99,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            },
            new ScheduledStoryVisitDef
            {
                Id = "mail_non_urgent_cap_blocked",
                CustomerId = "customer_oldman",
                DialogueId = "sq1_oldman_regular",
                Priority = 60,
                Urgent = false,
                Time = new StoryTimeTriggerDef { MinDay = 5, MaxDay = 10 }, // non-urgent -> blocked once storyCount >= 2!
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            }
        });

        mailRepo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "sq4_test_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            SalesCounterFlag = "sq4_toy_sales"
        });
        var mailSession = new GameSession(mailRepo);
        mailSession.StartNewGame(1995);
        mailSession.State.Day = 5; // quota = 5, maxStoryPerDay = 2, maxUrgentNonPinned = 3
        mailSession.OpenShopForToday();

        Assert.Equal("opening_s1", mailSession.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal("sq4_test_recurring", mailSession.State.TodayQueue[1].RecurringRuleId);

        Assert.True(mailSession.ReadMail("midday_unlock_mail").Success);

        Assert.Equal(5, mailSession.State.TodayQueue.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, mailSession.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
        Assert.Equal("opening_s1", mailSession.State.TodayQueue[0].ScheduledEventId);
        Assert.Equal("sq4_test_recurring", mailSession.State.TodayQueue[1].RecurringRuleId);
        Assert.Equal("mail_slot2_fallback", mailSession.State.TodayQueue[2].ScheduledEventId); // shifted from slot 2 -> slot 3
        Assert.Equal("mail_window_4_5", mailSession.State.TodayQueue[3].ScheduledEventId); // placed in window [4..5] -> slot 4
        Assert.DoesNotContain(mailSession.State.TodayQueue, v => v.ScheduledEventId == "mail_same_customer_blocked");
        Assert.DoesNotContain(mailSession.State.TodayQueue, v => v.ScheduledEventId == "mail_non_urgent_cap_blocked");
        Assert.True(mailSession.State.TodayQueue[4].Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);
    }

    [Fact]
    public void Sq2Epilogue_RequiresTwoDaysAfterRadioDelivery()
    {
        var session = CreateSession(1995);
        var epilogueEvt = session.Data.GetScheduledVisit("sq2_neighbor_epilogue");
        Assert.NotNull(epilogueEvt);

        // Simulate delivering working_radio on Day 8
        session.State.Story.SetFlag("sq2_met", 1, 3);
        session.State.Story.SetFlag("sq2_got_radio", 1, 8);

        // Day 8 (0 days elapsed) -> not eligible
        session.State.Day = 8;
        Assert.False(session.Story.IsEventEligible(epilogueEvt!, session.State, session.Data));

        // Day 9 (1 day elapsed) -> STILL not eligible (requires 2 days!)
        session.State.Day = 9;
        Assert.False(session.Story.IsEventEligible(epilogueEvt!, session.State, session.Data));

        // Day 10 (2 days elapsed) -> eligible!
        session.State.Day = 10;
        Assert.True(session.Story.IsEventEligible(epilogueEvt!, session.State, session.Data));
    }

    [Fact]
    public void MidDayRefresh_SaveReloadPreservesInjectedVisit_AndLiveContextUpdatesBeforeEnter()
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
                Title = "营业中热刷新与存档测试",
                InheritedStateKeys = new() { "live_token", "oncomplete_token" }
            });
            repo.Dialogues["live_s1_dlg"] = DialogueMarkdown.Parse("""
                ---
                id: live_s1_dlg
                entry: start
                ---

                ## start
                - speaker: 王婶
                - portrait: town_aunt
                - enter: UnlockStory live_s3, SetStoryVar live_token initial
                - next: closing

                先打声招呼。

                ## closing
                - speaker: 王婶
                - portrait: town_aunt
                - enter: SetStoryVar live_token final

                临走前再托你一句话。
                """);
            repo.Dialogues["live_s3_dlg"] = DialogueMarkdown.Parse("""
                ---
                id: live_s3_dlg
                entry: start
                route: var:live_token==final & var:oncomplete_token==sealed -> live_routed
                ---

                ## start
                - speaker: 张叔
                - portrait: town_uncle

                如果继承上下文过时就会落到这里。

                ## live_routed
                - speaker: 张叔
                - portrait: town_uncle
                - enter: SetFlag live_s3_routed 1

                拿到最新上下文啦！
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
                    Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 1 },
                    OnComplete = new StoryOutcomeDef
                    {
                        Actions = new() { new DialogueActionDef { Type = DialogueActionType.SetStoryVar, Target = "oncomplete_token", Value = "sealed" } }
                    }
                },
                new ScheduledStoryVisitDef
                {
                    Id = "live_s3",
                    StoryArcId = "live_ctx_arc",
                    CustomerId = "town_uncle_zhang",
                    DialogueId = "live_s3_dlg",
                    Priority = 90,
                    InheritFromEvents = new() { "live_s1" },
                    Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 3 },
                    Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
                }
            });

            var session = new GameSession(repo);
            session.StartNewGame(1995);
            session.State.Day = 5;
            session.OpenShopForToday();

            // Slot #1 is paused on 'start' (which already unlocked live_s3 with live_token=initial, BEFORE 'closing' & OnComplete!).
            Assert.Equal("start", session.ActiveDialogue?.CurrentNode.Id);

            // Reading paper mid-dialogue triggers RefreshRemainingQueue right now, injecting live_s3 early.
            session.ReadTodayPaper();
            Assert.Equal(5, session.State.TodayQueue.Count);
            Assert.Equal("live_s3", session.State.TodayQueue[2].ScheduledEventId);
            Assert.Equal(3, session.State.TodayQueue[2].QueueSlot);

            // Save & reload right after mid-day injection!
            store.SaveManual(1, session.State);
            var reloadedState = store.LoadSlot("slot_1");
            Assert.NotNull(reloadedState);

            var reloaded = new GameSession(repo);
            reloaded.LoadState(reloadedState!);
            Assert.Equal(5, reloaded.State.TodayQueue.Count);
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, reloaded.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
            Assert.Equal("live_s3", reloaded.State.TodayQueue[2].ScheduledEventId);
            Assert.Equal("initial", reloaded.State.TodayQueue[2].InheritedVars["live_token"]);

            // Finish Slot #1 ('start' -> 'closing' -> OnComplete sets oncomplete_token=sealed):
            // must NOT duplicate live_s3 in remaining queue!
            reloaded.AdvanceDialogue();
            Assert.Equal("closing", reloaded.ActiveDialogue?.CurrentNode.Id);
            reloaded.AdvanceDialogue();
            Assert.Equal(1, reloaded.State.TodayQueue.Count(v => v.ScheduledEventId == "live_s3"));
            Assert.Equal(5, reloaded.State.TodayQueue.Count);

            // Step past Slot #2 (SQ4 collector) into Slot #3: EnterCurrentCustomer MUST refresh live InheritedVars & route!
            reloaded.DeclineCurrentTrade();
            Assert.Equal("live_s3", reloaded.State.CurrentVisit?.ScheduledEventId);
            Assert.Equal("final", reloaded.State.CurrentVisit!.InheritedVars["live_token"]);
            Assert.Equal("sealed", reloaded.State.CurrentVisit.InheritedVars["oncomplete_token"]);
            Assert.Equal("5", reloaded.State.CurrentVisit.InheritedVars["event.live_s1.day"]);
            Assert.Equal("live_routed", reloaded.ActiveDialogue?.CurrentNode.Id);
            Assert.True(reloaded.State.Story.HasFlag("live_s3_routed"));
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
    public void MidDayRefresh_DeduplicatesOrdinaryNpc_ProtectsPityOffers_AndHonorsWindowAndSlotFallbacks()
    {
        // 1. Ordinary NPC story injection must NOT leave the same NPC in another unserved ordinary slot.
        var npcRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        npcRepo.Mails["npc_story_mail"] = new MailDef
        {
            Id = "npc_story_mail",
            Day = 5,
            Sender = "周师傅",
            Title = "一会儿来铺子聊两句",
            Body = "第五位来找你。",
            OnReadUnlocks = new() { "npc_male_001_story" }
        };
        npcRepo.ScheduledVisits.Clear();
        npcRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "s1_open",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "npc_male_001_story",
                CustomerId = "npc_male_001", // ordinary NPC (IsStoryCharacter == false)!
                DialogueId = "main_day9_midgame",
                Priority = 90,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            }
        });

        var npcSession = new GameSession(npcRepo);
        npcSession.StartNewGame(1995);
        npcSession.State.Day = 5;
        npcSession.OpenShopForToday();

        // Force replaceable Slot #4 (index 3) to be npc_male_001 before mid-day injection at Slot #5 (index 4).
        var zhouShifu = npcRepo.Customers["npc_male_001"];
        npcSession.State.TodayQueue[3] = new CustomerVisit
        {
            VisitId = "d5_v4",
            QueueSlot = 4,
            CustomerId = zhouShifu.Id,
            DisplayName = zhouShifu.Name,
            RoleTitle = zhouShifu.RoleTitle,
            PortraitKey = zhouShifu.PortraitKey,
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "flashlight",
            FixedPrice = 15,
            Greeting = "测试"
        };

        Assert.True(npcSession.ReadMail("npc_story_mail").Success);
        Assert.Equal("npc_male_001_story", npcSession.State.TodayQueue[4].ScheduledEventId);
        Assert.Equal("npc_male_001", npcSession.State.TodayQueue[4].CustomerId);
        Assert.NotEqual("npc_male_001", npcSession.State.TodayQueue[3].CustomerId); // colliding ordinary slot reassigned!
        Assert.Equal(4, npcSession.State.TodayQueue[3].QueueSlot);
        Assert.Equal("d5_v4", npcSession.State.TodayQueue[3].VisitId);
        Assert.Equal(1, npcSession.State.TodayQueue.Count(v => v.CustomerId == "npc_male_001"));

        // 2. Pity-item protection: Day 4 (broken_radio pity day)
        //    (a) Windowed [4..5] prefers non-pity Slot #5 over pity Slot #4;
        //    (b) Pinned Slot #4 relocates pity offer to a remaining free non-pity slot (preserving QueueSlot/VisitId).
        var pityRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        pityRepo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "sq4_test_recurring",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            SalesCounterFlag = "sq4_toy_sales"
        });
        pityRepo.Mails["pity_test_mail"] = new MailDef
        {
            Id = "pity_test_mail",
            Day = 4,
            Sender = "张叔",
            Title = "插队测试",
            Body = "测试保底道具迁移。",
            OnReadUnlocks = new() { "pity_pin_slot4", "pity_win_4_5" }
        };
        pityRepo.ScheduledVisits.Clear();
        pityRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "d4_s1",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { Day = 4, CustomerSlot = 1 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "pity_pin_slot4",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 92,
                Time = new StoryTimeTriggerDef { Day = 4, CustomerSlot = 4 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            },
            new ScheduledStoryVisitDef
            {
                Id = "pity_win_4_5",
                CustomerId = "customer_reader_chen",
                DialogueId = "sq5_chen_paper_chat",
                Priority = 88,
                Urgent = true,
                Time = new StoryTimeTriggerDef { Day = 4, MinCustomerSlot = 4, MaxCustomerSlot = 5 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            }
        });

        var pitySession = new GameSession(pityRepo);
        pitySession.StartNewGame(1995);
        pitySession.State.Day = 4; // broken_radio pity day
        pitySession.OpenShopForToday();

        // Ensure deterministic ordinary slots: Slot #3 non-pity, Slot #4 pity broken_radio, Slot #5 non-pity.
        pitySession.State.TodayQueue[2] = new CustomerVisit
        {
            VisitId = "d4_v3",
            QueueSlot = 3,
            CustomerId = "npc_child_001",
            DisplayName = "小梅",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "milk_candy",
            FixedPrice = 4
        };
        pitySession.State.TodayQueue[3] = new CustomerVisit
        {
            VisitId = "d4_v4",
            QueueSlot = 4,
            CustomerId = "npc_male_001",
            DisplayName = "周师傅",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "broken_radio",
            FixedPrice = 20
        };
        pitySession.State.TodayQueue[4] = new CustomerVisit
        {
            VisitId = "d4_v5",
            QueueSlot = 5,
            CustomerId = "npc_female_001",
            DisplayName = "林老师",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "enamel_mug",
            FixedPrice = 12
        };

        Assert.True(pitySession.ReadMail("pity_test_mail").Success);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, pitySession.State.TodayQueue.Select(v => v.QueueSlot).ToArray());
        Assert.Equal("pity_pin_slot4", pitySession.State.TodayQueue[3].ScheduledEventId);
        Assert.Equal("pity_win_4_5", pitySession.State.TodayQueue[4].ScheduledEventId);
        // Pity broken_radio offer was relocated cleanly to Slot #3 instead of overwritten!
        Assert.Equal("broken_radio", pitySession.State.TodayQueue[2].OfferItemId);
        Assert.Equal(3, pitySession.State.TodayQueue[2].QueueSlot);
        Assert.Equal("d4_v3", pitySession.State.TodayQueue[2].VisitId);

        // 3. Two competing pinned unlocks after CurrentCustomerIndex passed their target slot with only 1 free slot left,
        //    PLUS symmetric nearest-slot window fallback when window [3..5] on quota=6 is full (picks Slot #6, not Slot #1).
        var competeRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        competeRepo.Mails["compete_mail"] = new MailDef
        {
            Id = "compete_mail",
            Day = 5,
            Sender = "张叔",
            Title = "竞争槽位测试",
            Body = "测试仅剩一空位时的优先级竞争。",
            OnReadUnlocks = new() { "pinned_high", "pinned_low" }
        };
        competeRepo.ScheduledVisits.Clear();
        competeRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "pinned_high",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 95,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 2, MinCustomerSlot = 2, MaxCustomerSlot = 3 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            },
            new ScheduledStoryVisitDef
            {
                Id = "pinned_low",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day9_midgame",
                Priority = 80,
                Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 2, MinCustomerSlot = 2, MaxCustomerSlot = 3 },
                Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true }
            }
        });
        var competeSession = new GameSession(competeRepo);
        competeSession.StartNewGame(1995);
        competeSession.State.Day = 5;
        competeSession.OpenShopForToday();
        // Advance to index 3 (Slot #4, past MinCustomerSlot=2 and MaxCustomerSlot=3), leaving ONLY Slot #5 replaceable.
        while (competeSession.State.CurrentCustomerIndex < 3)
        {
            StepPassivelyOnce(competeSession);
        }
        var currentBefore = competeSession.State.CurrentVisit!;
        Assert.True(competeSession.ReadMail("compete_mail").Success);
        Assert.Equal(5, competeSession.State.TodayQueue.Count);
        Assert.Same(currentBefore, competeSession.State.CurrentVisit);
        Assert.Equal("pinned_high", competeSession.State.TodayQueue[4].ScheduledEventId);
        Assert.DoesNotContain(competeSession.State.TodayQueue, v => v.ScheduledEventId == "pinned_low");

        // Symmetric window fallback on BuildDailyQueue (quota=6, Day 12): window [3..5] occupied by pinned events ->
        // free slots are #1 (index 0, distance 2) and #6 (index 5, distance 1) -> windowed event picks Slot #6!
        var winRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        winRepo.StoryRules.RecurringVisits.Clear();
        winRepo.ScheduledVisits.Clear();
        winRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef { Id = "pin2", CustomerId = "town_aunt_wang", DialogueId = "main_day1_opening", Priority = 99, Time = new StoryTimeTriggerDef { Day = 12, CustomerSlot = 2 } },
            new ScheduledStoryVisitDef { Id = "pin3", CustomerId = "town_uncle_zhang", DialogueId = "main_day9_midgame", Priority = 98, Time = new StoryTimeTriggerDef { Day = 12, CustomerSlot = 3 } },
            new ScheduledStoryVisitDef { Id = "pin4", CustomerId = "customer_oldman", DialogueId = "sq1_oldman_regular", Priority = 97, Time = new StoryTimeTriggerDef { Day = 12, CustomerSlot = 4 } },
            new ScheduledStoryVisitDef { Id = "pin5", CustomerId = "customer_neighbor_li", DialogueId = "sq2_li_intro", Priority = 96, Time = new StoryTimeTriggerDef { Day = 12, CustomerSlot = 5 } },
            new ScheduledStoryVisitDef { Id = "win_3_5", CustomerId = "customer_reader_chen", DialogueId = "sq5_chen_paper_chat", Priority = 90, Urgent = true, Time = new StoryTimeTriggerDef { Day = 12, MinCustomerSlot = 3, MaxCustomerSlot = 5 } }
        });
        var winSession = new GameSession(winRepo);
        winSession.StartNewGame(1995);
        winSession.State.Day = 12; // quota = 6
        winSession.OpenShopForToday();
        Assert.Equal(6, winSession.State.TodayQueue.Count);
        Assert.Equal("win_3_5", winSession.State.TodayQueue[5].ScheduledEventId); // distance 1 from [3..5], NOT index 0 (distance 2)!

        // 4. Locked recurring visit trade-slot protection even if the recurring rule's lock flips false mid-day.
        var recRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        recRepo.StoryRules.RecurringVisits.Clear();
        recRepo.StoryRules.RecurringVisits.Add(new RecurringTradeVisitDef
        {
            Id = "gated_recurring_buyer",
            CustomerId = "customer_yangyi",
            Kind = VisitKind.TradeBuyCategoryFromShop,
            RequestCategory = ItemCategory.Collectible,
            Priority = 50,
            Lock = new StoryPrerequisiteLockDef { ForbiddenFlags = new() { "stop_recurring_today" } }
        });
        recRepo.Mails["flip_and_flood_mail"] = new MailDef
        {
            Id = "flip_and_flood_mail",
            Day = 5,
            Sender = "张叔",
            Title = "翻锁测试",
            Body = "测试常驻锁变化后仍保护普通交易位。",
            OnReadActions = new() { new DialogueActionDef { Type = DialogueActionType.SetFlag, Target = "stop_recurring_today", Amount = 1 } },
            OnReadUnlocks = new() { "urgent_a", "urgent_b" }
        };
        recRepo.ScheduledVisits.Clear();
        recRepo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef { Id = "m_s1", CustomerId = "town_aunt_wang", DialogueId = "main_day1_opening", Priority = 95, Urgent = true, Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 1 } },
            new ScheduledStoryVisitDef { Id = "m_s2", CustomerId = "town_uncle_zhang", DialogueId = "main_day9_midgame", Priority = 94, Urgent = true, Time = new StoryTimeTriggerDef { Day = 5, CustomerSlot = 2 } },
            new ScheduledStoryVisitDef { Id = "urgent_a", CustomerId = "customer_oldman", DialogueId = "sq1_oldman_regular", Priority = 90, Urgent = true, Time = new StoryTimeTriggerDef { Day = 5 }, Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true } },
            new ScheduledStoryVisitDef { Id = "urgent_b", CustomerId = "customer_neighbor_li", DialogueId = "sq2_li_intro", Priority = 85, Urgent = true, Time = new StoryTimeTriggerDef { Day = 5 }, Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true } }
        });
        var recSession = new GameSession(recRepo);
        recSession.StartNewGame(1995);
        recSession.State.Day = 5; // quota = 5: 2 stories + 1 recurring + 2 ordinary
        recSession.OpenShopForToday();
        Assert.True(recSession.ReadMail("flip_and_flood_mail").Success);
        // Existing recurring visit is still locked in TodayQueue -> maxUrgentNonPinned = 5 - (1 + 1) = 3 -> only 1 urgent injected, 1 ordinary preserved!
        Assert.Contains(recSession.State.TodayQueue, v => v.ScheduledEventId == "urgent_a");
        Assert.DoesNotContain(recSession.State.TodayQueue, v => v.ScheduledEventId == "urgent_b");
        Assert.Contains(recSession.State.TodayQueue, v => v.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop);
    }

    [Fact]
    public void GameDataValidator_ValidatesMinDaysAfterUnlock_MinDaysAfterFlagSyntax_AndLegacyUnlockProducers()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = "implicit_unlock_delay_evt",
            CustomerId = "town_aunt_wang",
            DialogueId = "main_day1_opening",
            Time = new StoryTimeTriggerDef
            {
                MinDay = 2,
                MaxDay = 10,
                MinDaysAfterUnlock = 2, // implicitly requires unlock even without Lock.RequiresUnlock!
                MinDaysAfterFlag = new() { ["sq2_got_radio>=1"] = 1 }
            }
        });

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("implicit_unlock_delay_evt") && e.Contains("never unlocked"));
        Assert.Contains(errors, e => e.Contains("sq2_got_radio>=1") && e.Contains("plain flag name"));

        // Producing a legacy mail ID via UnlockStory satisfies canonical mail unlock requirement
        var legacyRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        legacyRepo.Mails["canonical_mail_new"] = new MailDef
        {
            Id = "canonical_mail_new",
            LegacyIds = new() { "legacy_mail_old" },
            Day = 5,
            Lock = new StoryPrerequisiteLockDef { RequiresUnlock = true },
            Sender = "张叔",
            Title = "旧ID解锁测试",
            Body = "内容"
        };
        legacyRepo.ScheduledVisits[0].OnComplete = new StoryOutcomeDef
        {
            UnlockIds = new() { "legacy_mail_old" }
        };
        Assert.Empty(GameDataValidator.Validate(legacyRepo));
    }

    private static void StepPassivelyOnce(GameSession session)
    {
        if (session.State.Phase != GamePhase.CustomerServe) return;
        var visit = session.State.CurrentVisit!;
        if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
        {
            int guard = 0;
            var startIdx = session.State.CurrentCustomerIndex;
            while (session.State.Phase == GamePhase.CustomerServe &&
                   session.State.CurrentCustomerIndex == startIdx &&
                   session.ActiveDialogue is not null &&
                   guard++ < 30)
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
        int day20MainSlotIndex = -1;
        bool? sq4CompletedBeforeEnding = null;

        for (int day = 1; day <= 20; day++)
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
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    var evtId = visit.ScheduledEventId ?? string.Empty;
                    if (lastTrackedVisitId != visit.VisitId)
                    {
                        lastTrackedVisitId = visit.VisitId;
                        if (day == 20 && evtId == "main_day20_inheritance")
                        {
                            day20MainSlotIndex = session.State.CurrentCustomerIndex;
                        }
                        if (evtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                        {
                            Assert.False(stageTriggerDays.ContainsKey(evtId), $"Stage '{evtId}' triggered twice.");
                            stageTriggerDays[evtId] = day;
                            if (evtId == "sq4_yy_stage_6")
                            {
                                stage6SlotIndex = session.State.CurrentCustomerIndex;
                                stage6QueueCount = session.State.TodayQueue.Count;
                            }
                            else if (evtId == "sq4_yy_stage_7")
                            {
                                stage7SlotIndex = session.State.CurrentCustomerIndex;
                                stage7QueueCount = session.State.TodayQueue.Count;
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
                if (day == 20)
                {
                    sq4CompletedBeforeEnding = session.GetEndingSummary().Sq4MilestoneReached &&
                                               session.State.Story.HasFlag("sq4_completed");
                }
                session.ProceedFromSettlement();
            }
        }

        for (int s = 1; s <= 7; s++)
        {
            var id = $"sq4_yy_stage_{s}";
            Assert.True(stageTriggerDays.ContainsKey(id), $"Expected '{id}' to trigger during 20-day run.");
        }
        for (int s = 2; s <= 7; s++)
        {
            Assert.True(stageTriggerDays[$"sq4_yy_stage_{s}"] > stageTriggerDays[$"sq4_yy_stage_{s - 1}"],
                $"Stage {s} (Day {stageTriggerDays[$"sq4_yy_stage_{s}"]}) must occur after Stage {s - 1} (Day {stageTriggerDays[$"sq4_yy_stage_{s - 1}"]}).");
        }

        Assert.True(stageTriggerDays["sq4_yy_stage_3"] - stageTriggerDays["sq4_yy_stage_2"] >= 2);
        Assert.True(stageTriggerDays["sq4_yy_stage_6"] > session.State.Story.FlagSetDay["sq1_completed"]);
        Assert.Equal(stage6QueueCount - 1, stage6SlotIndex);
        Assert.Equal(20, stageTriggerDays["sq4_yy_stage_7"]);
        Assert.Equal(0, day20MainSlotIndex);
        Assert.Equal(stage7QueueCount - 1, stage7SlotIndex);
        Assert.True(stageTriggerDays["sq4_yy_stage_7"] - stageTriggerDays["sq4_yy_stage_6"] >= 2);
        Assert.True(sq4CompletedBeforeEnding == true);

        Assert.True(session.State.Story.HasFlag("sq4_completed"));
        Assert.Equal(7, session.State.Story.QuestStages["sq4"]);
        Assert.Equal(5, session.State.Story.GetFlag("sq4_toy_sales"));
    }

    [Fact]
    public void Sq4YangYi_NaturalSupply_ReachesMilestonesAndDay20Stage7WithoutInjection()
    {
        int[] seeds = [1995, 1996, 1997, 2001, 2024, 2026, 3141, 4242, 7777, 9999];
        int fiveSalesCount = 0;

        foreach (var seed in seeds)
        {
            var session = CreateSession(seed);
            int stage7Day = -1;
            int stage7Slot = -1;
            int day20QueueCount = 0;
            int mainDay20Slot = -1;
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
                else if (session.State.Phase == GamePhase.CustomerServe)
                {
                    var visit = session.State.CurrentVisit!;
                    if (visit.ScheduledEventId == "main_day20_inheritance" && session.State.Day == 20)
                    {
                        mainDay20Slot = session.State.CurrentCustomerIndex;
                    }
                    if (visit.ScheduledEventId == "sq4_yy_stage_7")
                    {
                        stage7Day = session.State.Day;
                        stage7Slot = session.State.CurrentCustomerIndex;
                        day20QueueCount = session.State.TodayQueue.Count;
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
                                            case DialogueActionType.SetFlag when a.Target == "sq2_got_radio":
                                                score += 900;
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
                        bool needSq2 = (visit.OfferItemId is "broken_radio" or "radio_parts") &&
                                       !session.State.Story.HasFlag("sq2_got_radio") &&
                                       session.Economy.GetItemCount(session.State, visit.OfferItemId) == 0 &&
                                       session.Economy.GetItemCount(session.State, "working_radio") == 0 &&
                                       !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_fix_radio");
                        bool needSq4 = visit.OfferItemId == "wooden_toy" &&
                                       !session.State.Story.HasFlag("sq4_stage_5") &&
                                       session.Economy.GetItemCount(session.State, "wooden_toy") == 0;
                        int buffer = needSq2 ? 15 : (needSq4 ? 20 : 30);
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
                        bool reserveSq2 = !session.State.Story.HasFlag("sq2_got_radio") &&
                                          visit.RequestItemId is "working_radio" or "broken_radio" or "radio_parts" &&
                                          session.Economy.GetItemCount(session.State, visit.RequestItemId) <= 1;
                        bool reserveSq4 = !session.State.Story.HasFlag("sq4_stage_5") &&
                                          visit.RequestItemId == "wooden_toy" &&
                                          session.Economy.GetItemCount(session.State, "wooden_toy") <= 1;
                        if (reserveSq2 || reserveSq4 || !TryStageAndSellItem(session, visit.RequestItemId))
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
                    if (session.State.Day == 20)
                    {
                        sq4CompletedBeforeEnding = session.State.Story.HasFlag("sq4_completed") &&
                                                   session.GetEndingSummary().Sq4MilestoneReached;
                    }
                    session.ProceedFromSettlement();
                }
            }

            var summary = session.GetEndingSummary();
            Assert.Equal(GamePhase.GoodEnding, summary.Phase);
            Assert.Equal(20, stage7Day);
            Assert.Equal(0, mainDay20Slot);
            Assert.Equal(day20QueueCount - 1, stage7Slot);
            Assert.True(sq4CompletedBeforeEnding, $"Seed {seed}: expected sq4_completed before Day 20 ending evaluation.");
            Assert.True(summary.Sq4SalesCount >= 3, $"Seed {seed}: expected natural sq4_toy_sales >= 3, got {summary.Sq4SalesCount}.");
            Assert.True(session.State.Story.HasFlag("sq4_milestone_3"), $"Seed {seed}: sq4_milestone_3 missing.");

            if (summary.Sq4SalesCount == 5)
            {
                Assert.True(session.State.Story.HasFlag("sq4_milestone_5"), $"Seed {seed}: sq4_milestone_5 missing at 5 sales.");
                fiveSalesCount++;
            }
        }

        Assert.True(fiveSalesCount >= 8, $"Expected >= 8/10 seeds to reach 5 wooden_toy sales naturally under normal trading budgets, got {fiveSalesCount}/10.");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(18)]
    public void Sq4YangYi_LateSq1Completion_Day16AndDay18_StillCompletesStages6And7WithoutDeadlock(int sq1Day)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var sq1Son = repo.GetScheduledVisit("sq1_oldman_son_farewell");
        Assert.NotNull(sq1Son);
        Assert.Equal(18, sq1Son!.Time!.MaxDay);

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
        int day20MainSlot = -1;

        while (session.State.Phase != GamePhase.GoodEnding && session.State.Phase != GamePhase.Bankruptcy)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                session.ReadTodayPaper();
                session.OpenShopForToday();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                var evtId = visit.ScheduledEventId ?? string.Empty;
                if (session.State.Day == 20 && evtId == "main_day20_inheritance")
                {
                    day20MainSlot = session.State.CurrentCustomerIndex;
                }
                if (evtId.StartsWith("sq4_yy_stage_", StringComparison.Ordinal))
                {
                    stageDays[evtId] = session.State.Day;
                    if (evtId == "sq4_yy_stage_6")
                    {
                        stage6Slot = session.State.CurrentCustomerIndex;
                        stage6QueueCount = session.State.TodayQueue.Count;
                    }
                    else if (evtId == "sq4_yy_stage_7")
                    {
                        stage7Slot = session.State.CurrentCustomerIndex;
                        stage7QueueCount = session.State.TodayQueue.Count;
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
        }

        Assert.Equal(GamePhase.GoodEnding, session.State.Phase);
        Assert.Equal(sq1Day, session.State.Story.FlagSetDay["sq1_completed"]);
        Assert.Equal(sq1Day + 1, stageDays["sq4_yy_stage_6"]);
        Assert.Equal(stage6QueueCount - 1, stage6Slot);
        Assert.Equal(20, stageDays["sq4_yy_stage_7"]);
        Assert.Equal(0, day20MainSlot);
        Assert.Equal(stage7QueueCount - 1, stage7Slot);
        Assert.True(session.State.Story.HasFlag("sq4_completed"));
        Assert.True(session.GetEndingSummary().Sq4MilestoneReached);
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
            s.State.TodayQueue = new List<CustomerVisit>
            {
                new() { VisitId = "d1", CustomerId = "customer_yangyi", DisplayName = "杨易", PortraitKey = "t4", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day1" }
            };
            s.State.CurrentCustomerIndex = 0;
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
    [InlineData("sq4_yy_day2", "n39", "n40_sold", "n40_pass")]
    [InlineData("sq4_yy_day4", "n119", "n119_sold", "n119_pass")]
    [InlineData("sq4_yy_day5", "n135", "n136_sold", "n136_pass")]
    public void Sq4YangYi_Stages2_4_5_GateToyChoiceOnStock_AndPlayReactionNodes(
        string dialogueId,
        string choiceNodeId,
        string soldReactionNodeId,
        string passReactionNodeId)
    {
        GameSession AdvanceToChoice(bool withToy)
        {
            var s = CreateSession(1995);
            if (!withToy)
            {
                s.State.WarehouseItems.RemoveAll(w => w.ItemId == "wooden_toy");
            }
            s.State.Day = 6;
            s.State.Phase = GamePhase.CustomerServe;
            s.State.TodayQueue = new List<CustomerVisit>
            {
                new() { VisitId = "stage_test", CustomerId = "customer_yangyi", DisplayName = "杨易", PortraitKey = "t4", Kind = VisitKind.StoryDialogue, DialogueId = dialogueId }
            };
            s.State.CurrentCustomerIndex = 0;
            s.LoadState(s.State);
            int guard = 0;
            while (s.ActiveDialogue is not null && s.ActiveDialogue.CurrentNode.Id != choiceNodeId && guard++ < 30)
            {
                s.AdvanceDialogue();
            }
            Assert.Equal(choiceNodeId, s.ActiveDialogue?.CurrentNode.Id);
            return s;
        }

        // Without wooden_toy: sell choice is disabled; decline choice routes through pass reaction node
        var withoutToy = AdvanceToChoice(withToy: false);
        Assert.False(withoutToy.ActiveDialogue!.Choices[0].IsAvailable);
        Assert.True(withoutToy.ActiveDialogue!.Choices[1].IsAvailable);
        withoutToy.SelectDialogueChoice(1);
        Assert.Equal(passReactionNodeId, withoutToy.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal(0, withoutToy.State.Story.GetFlag("sq4_toy_sales"));

        // With wooden_toy: sell choice is enabled and routes through sold reaction node
        var withToy = AdvanceToChoice(withToy: true);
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
        hasTraded.State.TodayQueue = new List<CustomerVisit>
        {
            new() { VisitId = "d3_1", CustomerId = "customer_yangyi", DisplayName = "杨易", PortraitKey = "t4", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" }
        };
        hasTraded.State.CurrentCustomerIndex = 0;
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
        hasKept.State.TodayQueue = new List<CustomerVisit>
        {
            new() { VisitId = "d3_2", CustomerId = "customer_yangyi", DisplayName = "杨易", PortraitKey = "t4", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" }
        };
        hasKept.State.CurrentCustomerIndex = 0;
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
        noToy.State.TodayQueue = new List<CustomerVisit>
        {
            new() { VisitId = "d3_3", CustomerId = "customer_yangyi", DisplayName = "杨易", PortraitKey = "t4", Kind = VisitKind.StoryDialogue, DialogueId = "sq4_yy_day3" }
        };
        noToy.State.CurrentCustomerIndex = 0;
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
    public void Sq4YangYi_Mails_RespectStage5AndStage6TimelineGuards()
    {
        // 1. mail_yy_toy_thanks_day10 arrives on Day 10 when sq4_toy_sales >= 1 and !sq4_stage_5, and persists after Stage 5
        var normal = CreateSession(1995);
        normal.State.Day = 10;
        normal.State.Story.AddFlag("sq4_toy_sales", 1, 2);
        Assert.Contains(normal.PressAndMail.GetAvailableMails(normal.State, normal.Data), m => m.Id == "mail_yy_toy_thanks_day10");
        normal.State.Day = 13;
        normal.State.Story.SetFlag("sq4_stage_5", 1, 13);
        Assert.Contains(normal.PressAndMail.GetAvailableMails(normal.State, normal.Data), m => m.Id == "mail_yy_toy_thanks_day10");

        // 2. If first wooden_toy sale occurs at Stage 5 (sq4_stage_5 already set), mail_yy_toy_thanks_day10 MUST NOT fire stale
        var lateFirstSale = CreateSession(1995);
        lateFirstSale.State.Day = 13;
        lateFirstSale.State.Story.SetFlag("sq4_stage_5", 1, 13);
        lateFirstSale.State.Story.AddFlag("sq4_toy_sales", 1, 13);
        Assert.DoesNotContain(lateFirstSale.PressAndMail.GetAvailableMails(lateFirstSale.State, lateFirstSale.Data), m => m.Id == "mail_yy_toy_thanks_day10");

        // 3. mail_yy_painting_day17 waits for sq4_stage_6 (+1 day) so it never clashes with Stage 6 pastries
        var painting = CreateSession(1995);
        painting.State.Day = 17;
        painting.State.Story.SetFlag("sq4_stage_5", 1, 13);
        Assert.DoesNotContain(painting.PressAndMail.GetAvailableMails(painting.State, painting.Data), m => m.Id == "mail_yy_painting_day17");

        painting.State.Story.SetFlag("sq4_stage_6", 1, 14);
        var day17Mail = Assert.Single(painting.PressAndMail.GetAvailableMails(painting.State, painting.Data), m => m.Id == "mail_yy_painting_day17");
        Assert.Equal(17, painting.PressAndMail.GetMailDisplayDay(painting.State, day17Mail));

        // 4. Late Stage 6 on Day 17 -> mail_yy_painting_day17 waits for Day 18
        var lateStage6 = CreateSession(1995);
        lateStage6.State.Day = 17;
        lateStage6.State.Story.SetFlag("sq4_stage_6", 1, 17);
        Assert.DoesNotContain(lateStage6.PressAndMail.GetAvailableMails(lateStage6.State, lateStage6.Data), m => m.Id == "mail_yy_painting_day17");
        lateStage6.State.Day = 18;
        var day18Mail = Assert.Single(lateStage6.PressAndMail.GetAvailableMails(lateStage6.State, lateStage6.Data), m => m.Id == "mail_yy_painting_day17");
        Assert.Equal(18, lateStage6.PressAndMail.GetMailDisplayDay(lateStage6.State, day18Mail));
    }

    [Fact]
    public void RetiredSq4CollectorSave_MigratesQueueClearsAminFlagsRefreshesPortraitAndUnblocksDay20Stage7()
    {
        // 1. Pre-PR save in CustomerServe where CurrentVisit is retired customer_collector followed by a valid visit + stale t4_yy portrait
        var session = CreateSession(1995);
        var state = session.State;
        state.Day = 6;
        state.Phase = GamePhase.CustomerServe;
        state.Story.SetFlag("collector_sales_count", 5, 5);
        state.Story.SetFlag("sq4_milestone_3", 1, 4);
        state.Story.SetFlag("sq4_milestone_5", 1, 5);
        state.Story.SetFlag("sq4_completed", 1, 4);
        state.Story.QuestStages["sq4"] = 2;
        state.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "d6_v1",
                RecurringRuleId = "sq4_daily_collector",
                CustomerId = "customer_collector",
                DisplayName = "阿明",
                PortraitKey = "collector",
                Kind = VisitKind.TradeBuyCategoryFromShop,
                RequestCategory = ItemCategory.Collectible,
                SalesCounterFlag = "collector_sales_count"
            },
            new()
            {
                VisitId = "d6_v2",
                CustomerId = "customer_yangyi",
                DisplayName = "杨易",
                PortraitKey = "t4_yy",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq4_yy_day1"
            }
        };
        state.CurrentCustomerIndex = 0;

        session.LoadState(state);

        // Retired collector visit removed, Yang Yi became CurrentVisit, stale "t4_yy" refreshed to "t4", dialogue entered!
        Assert.Single(session.State.TodayQueue);
        Assert.Equal("customer_yangyi", session.State.CurrentVisit?.CustomerId);
        Assert.Equal("t4", session.State.CurrentVisit?.PortraitKey);
        Assert.NotNull(session.ActiveDialogue);
        Assert.Equal("sq4_yy_day1", session.ActiveDialogue!.Graph.Id);

        // Legacy Amin SQ4 completion/milestone flags cleared so Day 20 Stage 7 is NEVER locked out
        Assert.False(session.State.Story.HasFlag("sq4_completed"));
        Assert.False(session.State.Story.HasFlag("sq4_milestone_3"));
        Assert.False(session.State.Story.HasFlag("sq4_milestone_5"));
        Assert.Equal(1, session.State.Story.QuestStages["sq4"]); // freshly set by sq4_yy_day1 entry, not Amin's stage 2

        // Confirm Day 20 sq4_yy_stage_7 is eligible once Stage 6 completes
        session.State.Day = 20;
        session.State.Story.SetFlag("sq4_stage_6", 1, 19);
        session.State.Story.CompletedVisitDay["sq4_yy_stage_6"] = 19;
        var stage7Evt = session.Data.GetScheduledVisit("sq4_yy_stage_7")!;
        Assert.True(session.Story.IsEventEligible(stage7Evt, session.State, session.Data));

        // 2. Pre-PR save where retired collector is the ONLY/LAST visit in TodayQueue -> cleanly enters ClosingSettlement
        var lastVisitSession = CreateSession(1995);
        var lastState = lastVisitSession.State;
        lastState.Day = 7;
        lastState.Phase = GamePhase.CustomerServe;
        lastState.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "d7_v1",
                RecurringRuleId = "sq4_daily_collector",
                CustomerId = "customer_collector",
                DisplayName = "阿明",
                Kind = VisitKind.TradeBuyCategoryFromShop,
                RequestCategory = ItemCategory.Collectible,
                SalesCounterFlag = "collector_sales_count"
            }
        };
        lastState.CurrentCustomerIndex = 0;
        lastState.Story.SetFlag("sq4_completed", 1, 6);
        lastState.Story.QuestStages["sq4"] = 1;

        lastVisitSession.LoadState(lastState);

        Assert.Empty(lastVisitSession.State.TodayQueue);
        Assert.Equal(GamePhase.ClosingSettlement, lastVisitSession.State.Phase);
        Assert.False(lastVisitSession.State.Story.HasFlag("sq4_completed"));
        Assert.False(lastVisitSession.State.Story.QuestStages.ContainsKey("sq4"));
    }

    [Fact]
    public void Sq4YangYi_500SeedNaturalWoodenToySupply_100PercentReachFiveSalesAndNeverStealSq2Pity()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        int idxSq2Broken = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq2_broken_radio_supply");
        int idxSq2Parts = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq2_radio_parts_supply");
        int idxSq4Supply = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq4_wooden_toy_supply");
        int idxSq4Protect = repo.StoryRules.ItemDirectives.FindIndex(d => d.Id == "sq4_protect_wooden_toy");
        Assert.True(idxSq2Broken >= 0 && idxSq2Parts >= 0 && idxSq4Supply > idxSq2Parts && idxSq4Protect > idxSq2Parts,
            "SQ4 wooden_toy directives must come AFTER SQ2 broken_radio/radio_parts directives.");

        var failedSeeds = new List<string>();
        for (int seed = 1900; seed < 2400; seed++)
        {
            var session = new GameSession(repo);
            session.StartNewGame(seed);
            session.State.Cash = 500; // isolate wooden_toy natural supply availability

            for (int day = 1; day <= 16 && session.State.Phase != GamePhase.GoodEnding && session.State.Phase != GamePhase.Bankruptcy; day++)
            {
                if (session.State.Phase == GamePhase.MorningBriefing)
                {
                    if (session.State.CounterItem is not null) session.TryStoreCounterItemInWarehouse();
                    session.ReadTodayPaper();
                    session.OpenShopForToday();
                }

                while (session.State.Phase == GamePhase.CustomerServe)
                {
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
}
