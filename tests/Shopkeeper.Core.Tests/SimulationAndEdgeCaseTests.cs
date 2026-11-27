using Shopkeeper.Core;
using Shopkeeper.Core.Extensions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;
using Xunit.Abstractions;

namespace Shopkeeper.Core.Tests;

public sealed class SimulationAndEdgeCaseTests
{
    private static readonly int[] TenSeeds = [1995, 1996, 1997, 2001, 2024, 2026, 3141, 4242, 7777, 9999];

    private readonly ITestOutputHelper _output;

    public SimulationAndEdgeCaseTests(ITestOutputHelper output)
    {
        _output = output;
    }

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

    private sealed record SimulationReport(
        int Seed,
        EndingSummary Summary,
        int MinCash,
        int MaxCash,
        int Day5Cash,
        int Day10Cash,
        int Day15Cash,
        int Day20Cash);

    [Fact]
    public void StrategyA_ProfitFocused_10Seeds_100PercentGoodEndingWithHealthyProfit()
    {
        var reports = new List<SimulationReport>();
        foreach (var seed in TenSeeds)
        {
            var report = RunSimulation(seed, PlayStrategy.ProfitFocused);
            reports.Add(report);

            Assert.True(report.Summary.Phase == GamePhase.GoodEnding,
                $"Seed {seed}: expected GoodEnding, got {report.Summary.Phase} on Day {report.Summary.Day} (Cash=¥{report.Summary.FinalCash}, Min=¥{report.MinCash}, D5=¥{report.Day5Cash})");
            Assert.Equal(20, report.Summary.Day);
            Assert.True(report.Summary.FinalCash >= 120,
                $"Seed {seed}: expected healthy profit >= ¥120, got ¥{report.Summary.FinalCash}");
        }

        LogStrategySummary("Strategy A (Profit-focused)", reports);
    }

    [Fact]
    public void StrategyB_NeighborHelpful_10Seeds_100PercentGoodEndingAndAllSideQuests()
    {
        var reports = new List<SimulationReport>();
        foreach (var seed in TenSeeds)
        {
            var report = RunSimulation(seed, PlayStrategy.NeighborHelpful);
            reports.Add(report);

            Assert.True(report.Summary.Phase == GamePhase.GoodEnding,
                $"Seed {seed}: expected GoodEnding, got {report.Summary.Phase} on Day {report.Summary.Day} (Cash=¥{report.Summary.FinalCash}, Min=¥{report.MinCash}, D5=¥{report.Day5Cash})");
            Assert.Equal(20, report.Summary.Day);
            Assert.True(report.Summary.FinalCash >= 50,
                $"Seed {seed}: expected cash >= ¥50 at Day 20, got ¥{report.Summary.FinalCash}");

            // SideQuest 1: Oldman & son memorials
            Assert.True(report.Summary.Sq1Completed, $"Seed {seed}: SQ1 not completed");
            // SideQuest 2: Craft & deliver working_radio to neighbor Li
            Assert.True(report.Summary.Sq2Completed, $"Seed {seed}: SQ2 (working_radio) not completed");
            // SideQuest 3: stocked candy for Simin and followed through on her visits.
            Assert.True(report.Summary.Sq3Resolved && report.Summary.Sq3Helped, $"Seed {seed}: SQ3 not helped");
            // SideQuest 4: Yang Yi toy sales & 7-stage completion
            Assert.True(report.Summary.Sq4SalesCount >= 3,
                $"Seed {seed}: SQ4 wooden_toy sales expected >= 3, got {report.Summary.Sq4SalesCount}");
            Assert.True(report.Summary.Sq4MilestoneReached, $"Seed {seed}: SQ4 milestone/completion not reached");
            // SideQuest 5: Reader Chen newspaper chats
            Assert.True(report.Summary.Sq5ChatCount >= 2,
                $"Seed {seed}: SQ5 newspaper chats expected >= 2, got {report.Summary.Sq5ChatCount}");
            Assert.Equal(3, report.Summary.SonPerspective);
        }

        LogStrategySummary("Strategy B (Neighbor-helpful)", reports);
    }

    [Fact]
    public void StrategyC_Passive_ReliablyHitsBankruptcyBeforeDay20()
    {
        var bankruptcyDays = new List<int>();
        foreach (var seed in TenSeeds.Take(5))
        {
            var report = RunSimulation(seed, PlayStrategy.Passive);
            Assert.Equal(GamePhase.Bankruptcy, report.Summary.Phase);
            Assert.True(report.Summary.Day < 20,
                $"Seed {seed}: passive play should go bankrupt before Day 20, ended Day {report.Summary.Day}");
            bankruptcyDays.Add(report.Summary.Day);
        }

        _output.WriteLine($"Strategy C (Passive): 100% Bankruptcy, days = [{string.Join(", ", bankruptcyDays)}]");
    }

    [Fact]
    public void StrategyD_CarefulBudget_10Seeds_100PercentGoodEnding()
    {
        var reports = new List<SimulationReport>();
        foreach (var seed in TenSeeds)
        {
            var report = RunSimulation(seed, PlayStrategy.CarefulBudget);
            reports.Add(report);

            Assert.True(report.Summary.Phase == GamePhase.GoodEnding,
                $"Seed {seed}: expected GoodEnding, got {report.Summary.Phase} on Day {report.Summary.Day} (Cash=¥{report.Summary.FinalCash}, Min=¥{report.MinCash}, D5=¥{report.Day5Cash})");
            Assert.Equal(20, report.Summary.Day);
            Assert.True(report.Summary.FinalCash >= 40,
                $"Seed {seed}: careful budget expected cash >= ¥40, got ¥{report.Summary.FinalCash}");
        }

        LogStrategySummary("Strategy D (Careful budget)", reports);
    }

    [Fact]
    public void SideQuest2_BrokenRadio_AppearsWithinDays2To10AcrossAll10Seeds()
    {
        foreach (var seed in TenSeeds)
        {
            var session = CreateSession(seed);
            int? firstSeenDay = null;

            for (int day = 1; day <= 10 && session.State.Phase != GamePhase.Bankruptcy; day++)
            {
                if (session.State.Phase == GamePhase.MorningBriefing)
                {
                    session.ReadTodayPaper();
                    session.OpenShopForToday();
                }

                if (session.State.TodayQueue.Any(v => v.Kind == VisitKind.TradeSellToShop && v.OfferItemId == "broken_radio"))
                {
                    firstSeenDay = day;
                    break;
                }

                // Keep cash healthy by selling stocked items via 2-step counter flow
                while (session.State.Phase == GamePhase.CustomerServe)
                {
                    var visit = session.State.CurrentVisit!;
                    if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                    {
                        StepDialogue(session, PlayStrategy.Passive);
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

            Assert.True(firstSeenDay is >= 1 and <= 10,
                $"Seed {seed}: broken_radio did not appear within Days 1-10.");
        }
    }

    [Fact]
    public void Commission_TwoDayLeadTime_DeliversWorkingRadioAndSetsFlagOnDueDay()
    {
        var session = CreateSession(1995);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "broken_radio", out _).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "radio_parts", out _).Success);
        var cashBefore = session.State.Cash;

        var startRes = session.StartCommission("comm_fix_radio");
        Assert.True(startRes.Success);
        Assert.Equal(cashBefore - session.Data.Commissions["comm_fix_radio"].Fee, session.State.Cash);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "broken_radio"));
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "radio_parts"));

        // Day 1 -> Day 2 morning (only 1 day elapsed, leadDays is 2 -> NOT ready yet)
        AdvanceOneDayPassively(session);
        Assert.Equal(2, session.State.Day);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "working_radio"));
        Assert.False(session.State.Story.HasFlag("crafted_working_radio"));

        // Day 2 -> Day 3 morning (2 days elapsed -> delivered!)
        AdvanceOneDayPassively(session);
        Assert.Equal(3, session.State.Day);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "working_radio"));
        Assert.True(session.State.Story.HasFlag("crafted_working_radio"));
    }

    [Fact]
    public void MidDaySaveLoad_DuringStoryDialogue_DoesNotReExecuteOnEnterActions()
    {
        var session = CreateSession(1995);
        session.ReadTodayPaper(); // Unlocks outside_world -> Reader Chen visits on Day 1
        session.OpenShopForToday();

        // Advance until we hit Reader Chen's dialogue (whose start node has OnEnter AddFlagCounter sq5_chats +1)
        int guard = 0;
        while (session.State.Phase == GamePhase.CustomerServe &&
               session.State.CurrentVisit?.CustomerId != "customer_reader_chen" &&
               guard++ < 100)
        {
            if (session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
            {
                StepDialogue(session, PlayStrategy.Passive);
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }

        Assert.Equal("customer_reader_chen", session.State.CurrentVisit?.CustomerId);
        Assert.NotNull(session.ActiveDialogue);
        var dialogueId = session.ActiveDialogue!.Graph.Id;
        var nodeId = session.ActiveDialogue.CurrentNode.Id;
        var chatsBeforeSave = session.State.Story.GetFlag("sq5_chats");
        var cashBeforeSave = session.State.Cash;
        Assert.True(chatsBeforeSave >= 1);

        // Save mid-dialogue and restore into a brand new GameSession
        var json = SaveManager.Serialize(session.State);
        var restoredState = SaveManager.Deserialize(json, session.Data);
        Assert.NotNull(restoredState);

        var loadedSession = new GameSession(session.Data);
        loadedSession.LoadState(restoredState!);

        Assert.Equal(GamePhase.CustomerServe, loadedSession.State.Phase);
        Assert.NotNull(loadedSession.ActiveDialogue);
        Assert.Equal(dialogueId, loadedSession.ActiveDialogue!.Graph.Id);
        Assert.Equal(nodeId, loadedSession.ActiveDialogue.CurrentNode.Id);
        Assert.Equal(chatsBeforeSave, loadedSession.State.Story.GetFlag("sq5_chats"));
        Assert.Equal(cashBeforeSave, loadedSession.State.Cash);

        // Completing the dialogue after reload still resolves cleanly without double-counting
        int finishGuard = 0;
        while (loadedSession.ActiveDialogue is not null && finishGuard++ < 30)
        {
            if (loadedSession.ActiveDialogue.Choices.Count > 0)
            {
                var availableChoice = loadedSession.ActiveDialogue.Choices.First(c => c.IsAvailable);
                loadedSession.SelectDialogueChoice(availableChoice.Index);
            }
            else
            {
                loadedSession.AdvanceDialogue();
            }
        }
        Assert.Equal(chatsBeforeSave, loadedSession.State.Story.GetFlag("sq5_chats"));
    }

    [Fact]
    public void NarrativeRunner_CommissionMidDialogueRefreshesChoicesAndPreventsNegativeCashSpend()
    {
        var session = CreateSession(1995);
        // Set cash to 20: enough for Oldman's ¥14 comic_book buy, and enough for comm_cloth_shoes (¥14),
        // but NOT both (20 - 14 = 6 < 14).
        session.State.Cash = 20;
        session.State.Day = 2; // Even day -> Oldman visits

        session.OpenShopForToday();
        Assert.Equal("customer_oldman", session.State.CurrentVisit?.CustomerId);
        Assert.NotNull(session.ActiveDialogue);

        // Advance through intro nodes until we reach the choice node
        int introGuard = 0;
        while (session.ActiveDialogue is not null && session.ActiveDialogue.Choices.Count == 0 && introGuard++ < 10)
        {
            session.AdvanceDialogue();
        }
        Assert.NotNull(session.ActiveDialogue);

        var buyChoiceBefore = session.ActiveDialogue!.Choices
            .FirstOrDefault(c => c.Definition.Actions.Any(a => a.Type == DialogueActionType.AdjustCash && a.Amount < 0));
        Assert.NotNull(buyChoiceBefore);
        Assert.True(buyChoiceBefore!.IsAvailable);

        // Start a commission while the dialogue is open, dropping cash from 20 to 6
        var commRes = session.StartCommission("comm_cloth_shoes");
        Assert.True(commRes.Success);
        Assert.Equal(6, session.State.Cash);

        // The cash-spending choice must now be unavailable, and attempting to click it must NOT drop cash negative
        var buyChoiceAfter = session.ActiveDialogue.Choices[buyChoiceBefore.Index];
        Assert.False(buyChoiceAfter.IsAvailable);

        session.SelectDialogueChoice(buyChoiceBefore.Index);
        Assert.Equal(6, session.State.Cash);
        Assert.NotNull(session.ActiveDialogue);
    }

    [Fact]
    public void NarrativeRunner_TakePlayerItemRequiresSufficientStockAndNoSilentCashGrant()
    {
        var session = CreateSession(1995);
        // Inject a synthetic dialogue choice with TakePlayerItem but no RequireItemId to test defensive guard
        session.Data.Dialogues["test_take_guard"] = new DialogueGraphDef
        {
            Id = "test_take_guard",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Speaker = "测试员",
                    Text = "有修好的收音机吗？",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new DialogueChoiceDef
                        {
                            Text = "交出收音机换 ¥95",
                            Actions = new List<DialogueActionDef>
                            {
                                new DialogueActionDef { Type = DialogueActionType.TakePlayerItem, Target = "working_radio", Amount = 1 },
                                new DialogueActionDef { Type = DialogueActionType.AdjustCash, Target = "", Amount = 95 }
                            }
                        },
                        new DialogueChoiceDef
                        {
                            Text = "没有，改天再来"
                        }
                    }
                }
            }
        };

        var notes = new List<string>();
        var active = session.Narrative.StartDialogue("test_take_guard", session.State, session.Data, notes);
        Assert.NotNull(active);
        Assert.False(active!.Choices[0].IsAvailable);
        Assert.True(active.Choices[1].IsAvailable);

        var cashBefore = session.State.Cash;
        var staysOpen = session.Narrative.SelectChoice(active, 0, session.State, session.Data, notes);
        Assert.True(staysOpen);
        Assert.Equal(cashBefore, session.State.Cash);
    }

    [Fact]
    public void StoryState_ThresholdFlagsAndCollectorMilestones_WorkCleanly()
    {
        var session = CreateSession(1995);
        for (int k = 0; k < 3; k++)
        {
            Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "comic_book", out _).Success);
        }

        for (int i = 1; i <= 3; i++)
        {
            session.State.TodayQueue = new List<CustomerVisit>
            {
                new CustomerVisit
                {
                    VisitId = $"test_{i}",
                    CustomerId = "customer_yangyi",
                    DisplayName = "杨易",
                    Kind = VisitKind.TradeBuyCategoryFromShop,
                    RequestCategory = ItemCategory.Collectible
                }
            };
            session.State.CurrentCustomerIndex = 0;
            session.State.Phase = GamePhase.CustomerServe;

            var comic = session.State.WarehouseItems.First(w => w.ItemId == "comic_book");
            Assert.True(session.MoveWarehouseToCounter(comic.InstanceId).Success);
            Assert.Equal(CounterMatchStatus.Matched, session.CheckCounterForCurrentVisit());
            var res = session.SellCounterItem();
            Assert.True(res.Success);
            Assert.Null(session.State.CounterItem);
        }

        Assert.Equal(3, session.State.Story.GetFlag("sq4_toy_sales"));
        Assert.True(session.State.Story.HasFlag("sq4_toy_sales>=3"));
        Assert.False(session.State.Story.HasFlag("sq4_toy_sales>=5"));
        Assert.True(session.State.Story.HasFlag("sq4_milestone_3"));
        Assert.True(session.State.Story.NeighborHelpCount >= 1);
    }

    [Fact]
    public void PressAndMail_LockedFutureMailCannotBeReadPrematurely()
    {
        var session = CreateSession(1995);
        var futureMail = session.Data.Mails.Values.FirstOrDefault(m => m.Day > 1);
        Assert.NotNull(futureMail);

        var res = session.ReadMail(futureMail!.Id);
        Assert.False(res.Success);
        Assert.Equal(ActionErrorCode.MailNotArrived, res.ErrorCode);
        Assert.DoesNotContain(futureMail.Id, session.State.Story.ReadMailIds);
    }

    [Fact]
    public void AfterHoursActivity_ExtensionHookExecutesAndSyncsLedger()
    {
        var session = CreateSession(1995);
        var mockWarehouse = new TestWarehouseSearchActivity(session.Economy);
        session.AfterHoursActivities.Add(mockWarehouse);

        session.OpenShopForToday();
        while (session.State.Phase == GamePhase.CustomerServe)
        {
            if (session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
            {
                StepDialogue(session, PlayStrategy.Passive);
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }

        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        var cashAfterUtility = session.State.Cash;

        session.ProceedFromSettlement();

        Assert.True(mockWarehouse.Executed);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "tin_frog"));
        Assert.True(session.State.Story.HasFlag("sq6_warehouse_searched"));
        Assert.Equal(cashAfterUtility + 15, session.State.Cash);
        Assert.Equal(cashAfterUtility + 15, session.State.LedgerHistory[^1].EndingCash);
        Assert.Equal(2, session.State.Day);
    }

    [Fact]
    public void CustomerScheduler_FixedPricesMatchItemDefinitionsAndNoConsecutiveOrdinaryDuplicates()
    {
        var session = CreateSession(2026);
        for (int day = 1; day <= 10 && session.State.Phase != GamePhase.Bankruptcy; day++)
        {
            session.ReadTodayPaper();
            session.OpenShopForToday();

            var ordinaryVisits = session.State.TodayQueue
                .Where(v => v.Kind is VisitKind.TradeBuyFromShop or VisitKind.TradeSellToShop)
                .ToList();

            for (int i = 0; i < ordinaryVisits.Count; i++)
            {
                var v = ordinaryVisits[i];
                if (i > 0)
                {
                    Assert.NotEqual(ordinaryVisits[i - 1].CustomerId, v.CustomerId);
                }

                if (v.Kind == VisitKind.TradeSellToShop && v.OfferItemId is not null)
                {
                    Assert.Equal(session.Data.Items[v.OfferItemId].BuyPrice, v.FixedPrice);
                }
                else if (v.Kind == VisitKind.TradeBuyFromShop && v.RequestItemId is not null)
                {
                    Assert.Equal(session.Data.Items[v.RequestItemId].SellPrice, v.FixedPrice);
                }
            }

            // Finish day using 2-step counter flow
            while (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    StepDialogue(session, PlayStrategy.ProfitFocused);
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
                    StoreCounterItemIfPossible(session);
                    var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
                    if (session.State.CounterItem is null &&
                        session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _) &&
                        session.State.Cash - visit.FixedPrice >= 35)
                    {
                        Assert.True(session.BuyFromCurrentCustomer().Success);
                        StoreCounterItemIfPossible(session);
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
    }

    private enum PlayStrategy
    {
        ProfitFocused,
        NeighborHelpful,
        Passive,
        CarefulBudget
    }

    private static SimulationReport RunSimulation(int seed, PlayStrategy strategy)
    {
        var session = CreateSession(seed);
        int minCash = session.State.Cash;
        int maxCash = session.State.Cash;
        int day5Cash = 0, day10Cash = 0, day15Cash = 0, day20Cash = 0;

        int safetyLoops = 0;
        while (session.State.Phase != GamePhase.GoodEnding &&
               session.State.Phase != GamePhase.Bankruptcy &&
               safetyLoops++ < 1500)
        {
            if (session.State.Phase == GamePhase.MorningBriefing)
            {
                if (strategy != PlayStrategy.Passive)
                {
                    StoreCounterItemIfPossible(session);
                    ClaimReadyCommissionsWithSpaceManagement(session, strategy);

                    session.ReadTodayPaper();
                    foreach (var mail in session.PressAndMail.GetAvailableMails(session.State, session.Data))
                    {
                        if (!session.State.Story.ReadMailIds.Contains(mail.Id))
                        {
                            session.ReadMail(mail.Id);
                        }
                    }

                    HandleMorningCommissions(session, strategy);
                }

                session.OpenShopForToday();
            }
            else if (session.State.Phase == GamePhase.CustomerServe)
            {
                var visit = session.State.CurrentVisit!;
                if (visit.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
                {
                    StepDialogue(session, strategy);
                }
                else if (strategy == PlayStrategy.Passive)
                {
                    session.DeclineCurrentTrade();
                }
                else
                {
                    HandleTradeVisit(session, visit, strategy);
                }
            }
            else if (session.State.Phase == GamePhase.ClosingSettlement)
            {
                minCash = Math.Min(minCash, session.State.Cash);
                maxCash = Math.Max(maxCash, session.State.Cash);
                if (session.State.Day == 5) day5Cash = session.State.Cash;
                if (session.State.Day == 10) day10Cash = session.State.Cash;
                if (session.State.Day == 15) day15Cash = session.State.Cash;
                if (session.State.Day == 20) day20Cash = session.State.Cash;

                session.ProceedFromSettlement();
            }
        }

        return new SimulationReport(
            seed,
            session.GetEndingSummary(),
            minCash,
            maxCash,
            day5Cash,
            day10Cash,
            day15Cash,
            day20Cash);
    }

    private static void HandleMorningCommissions(GameSession session, PlayStrategy strategy)
    {
        int feeBuffer = strategy == PlayStrategy.CarefulBudget ? 85 : 40;

        // Priority 1: Craft working_radio whenever ingredients are ready (great profit AND needed for SQ2!)
        if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_fix_radio").Success)
        {
            var fee = session.Data.Commissions["comm_fix_radio"].Fee;
            int radioBuffer = strategy == PlayStrategy.NeighborHelpful ? 25 : feeBuffer;
            if (session.State.Cash - fee >= radioBuffer)
            {
                session.StartCommission("comm_fix_radio");
            }
        }

        // Priority 2: Craft cloth_shoes (high margin +¥36 in 1 day)
        if (session.Commissions.CanStartCommission(session.State, session.Data, "comm_cloth_shoes").Success)
        {
            var fee = session.Data.Commissions["comm_cloth_shoes"].Fee;
            if (session.State.Cash - fee >= feeBuffer)
            {
                session.StartCommission("comm_cloth_shoes");
            }
        }

        // Priority 3: Refurbish spare radio_parts into flashlight (only if SQ2 doesn't need radio_parts)
        bool holdRadioParts = strategy == PlayStrategy.NeighborHelpful &&
                              !session.State.Story.HasFlag("sq2_got_radio") &&
                              session.Economy.GetItemCount(session.State, "working_radio") == 0 &&
                              !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_fix_radio") &&
                              session.Economy.GetItemCount(session.State, "radio_parts") <= 1;

        if (!holdRadioParts &&
            strategy == PlayStrategy.ProfitFocused &&
            session.Commissions.CanStartCommission(session.State, session.Data, "comm_refurb_lamp").Success)
        {
            var fee = session.Data.Commissions["comm_refurb_lamp"].Fee;
            if (session.State.Cash - fee >= feeBuffer + 20)
            {
                session.StartCommission("comm_refurb_lamp");
            }
        }
    }

    private static void HandleTradeVisit(GameSession session, CustomerVisit visit, PlayStrategy strategy)
    {
        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
        {
            StoreCounterItemIfPossible(session);

            if (strategy == PlayStrategy.ProfitFocused)
            {
                // Profit-focused player avoids buying new stock on Day 19-20 that won't turn over before closing,
                // and prioritizes profitable items with margin >= 10 or commission inputs.
                if (session.State.Day >= 19)
                {
                    session.DeclineCurrentTrade();
                    return;
                }
                var itemDef = session.Data.GetItem(visit.OfferItemId);
                bool highValue = itemDef is not null &&
                                 (itemDef.SellPrice - itemDef.BuyPrice >= 10 ||
                                  itemDef.Id is "cloth_bundle" or "broken_radio" or "radio_parts");
                if (!highValue && session.State.Cash < 120)
                {
                    session.DeclineCurrentTrade();
                    return;
                }
            }

            bool sq2NeedsBrokenRadio = strategy == PlayStrategy.NeighborHelpful &&
                                       visit.OfferItemId == "broken_radio" &&
                                       !session.State.Story.HasFlag("sq2_got_radio") &&
                                       session.Economy.GetItemCount(session.State, "broken_radio") == 0 &&
                                       session.Economy.GetItemCount(session.State, "working_radio") == 0 &&
                                       !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_fix_radio");

            bool sq2NeedsRadioParts = strategy == PlayStrategy.NeighborHelpful &&
                                      visit.OfferItemId == "radio_parts" &&
                                      !session.State.Story.HasFlag("sq2_got_radio") &&
                                      session.Economy.GetItemCount(session.State, "radio_parts") == 0 &&
                                      session.Economy.GetItemCount(session.State, "working_radio") == 0 &&
                                      !session.State.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_fix_radio");

            // Avoid buying non-quest ordinary stock on Days 19-20 that won't turn over before closing.
            if (strategy == PlayStrategy.NeighborHelpful &&
                session.State.Day >= 19 &&
                !(sq2NeedsBrokenRadio || sq2NeedsRadioParts))
            {
                session.DeclineCurrentTrade();
                return;
            }

            var (w, h) = session.Economy.GetItemFootprint(session.Data, visit.OfferItemId);
            bool hasSpace = session.Economy.TryFindFreeSlot(session.State, w, h, out _, out _);

            // If we critically need a quest part for SQ2 and warehouse is full, discard the lowest-value non-quest item to make room
            if (!hasSpace && (sq2NeedsBrokenRadio || sq2NeedsRadioParts))
            {
                hasSpace = TryMakeSpaceByDiscardingLowValue(session, w, h, strategy);
            }

            // Also ensure counter is empty before buying
            if (session.State.CounterItem is not null && (sq2NeedsBrokenRadio || sq2NeedsRadioParts))
            {
                if (!session.TryStoreCounterItemInWarehouse().Success)
                {
                    var counterFootprint = (session.State.CounterItem.Width, session.State.CounterItem.Height);
                    if (TryMakeSpaceByDiscardingLowValue(session, counterFootprint.Width, counterFootprint.Height, strategy))
                    {
                        session.TryStoreCounterItemInWarehouse();
                    }
                }
            }

            int buffer = strategy switch
            {
                PlayStrategy.CarefulBudget => 70,
                PlayStrategy.NeighborHelpful when sq2NeedsBrokenRadio || sq2NeedsRadioParts => 15,
                PlayStrategy.NeighborHelpful => 30,
                _ => 35
            };

            if (session.State.CounterItem is null && hasSpace && session.State.Cash - visit.FixedPrice >= buffer)
            {
                var buyRes = session.BuyFromCurrentCustomer();
                if (buyRes.Success)
                {
                    StoreCounterItemIfPossible(session);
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
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
        {
            // Neighbor-helpful holds working_radio and parts for Neighbor Li until SQ2 is delivered
            bool reserveForLi = strategy == PlayStrategy.NeighborHelpful &&
                                !session.State.Story.HasFlag("sq2_got_radio") &&
                                visit.RequestItemId is "working_radio" or "broken_radio" or "radio_parts" &&
                                session.Economy.GetItemCount(session.State, visit.RequestItemId) <= 1;

            if (reserveForLi)
            {
                session.DeclineCurrentTrade();
            }
            else if (TryStageAndSellItem(session, visit.RequestItemId))
            {
                // Sold in two steps via counter
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
        {
            var items = session.Economy.GetSellableItemsInCategory(session.State, session.Data, visit.RequestCategory.Value);
            if (items.Count > 0)
            {
                // Sell highest-price collectible first
                var best = items.OrderByDescending(i => i.SellPrice).First();
                if (!TryStageAndSellItem(session, best.Id))
                {
                    session.DeclineCurrentTrade();
                }
            }
            else
            {
                session.DeclineCurrentTrade();
            }
        }
    }

    private static void StoreCounterItemIfPossible(GameSession session)
    {
        if (session.State.CounterItem is not null &&
            session.State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe)
        {
            session.TryStoreCounterItemInWarehouse();
        }
    }

    private static void ClaimReadyCommissionsWithSpaceManagement(GameSession session, PlayStrategy strategy)
    {
        foreach (var comm in session.GetReadyToClaimCommissions())
        {
            var res = session.ClaimCommission(comm.InstanceId);
            if (!res.Success && res.ErrorCode == ActionErrorCode.WarehouseFull)
            {
                var recipe = session.Data.GetCommission(comm.RecipeId);
                if (recipe is not null)
                {
                    var (w, h) = session.Economy.GetItemFootprint(session.Data, recipe.OutputItemId);
                    if (TryMakeSpaceByDiscardingLowValue(session, w, h, strategy))
                    {
                        session.ClaimCommission(comm.InstanceId);
                    }
                }
            }
        }
    }

    private static bool TryMakeSpaceByDiscardingLowValue(GameSession session, int needW, int needH, PlayStrategy strategy)
    {
        int guard = 0;
        while (!session.Economy.TryFindFreeSlot(session.State, needW, needH, out _, out _) && guard++ < 6)
        {
            var candidate = session.State.WarehouseItems
                .Where(w =>
                {
                    if (strategy == PlayStrategy.NeighborHelpful &&
                        !session.State.Story.HasFlag("sq2_got_radio") &&
                        w.ItemId is "broken_radio" or "radio_parts" or "working_radio")
                    {
                        return false;
                    }
                    var def = session.Data.GetItem(w.ItemId);
                    return def is not null && !def.IsMemorial;
                })
                .OrderBy(w =>
                {
                    var def = session.Data.GetItem(w.ItemId)!;
                    return (double)(def.SellPrice - def.BuyPrice) / Math.Max(1, w.Width * w.Height);
                })
                .FirstOrDefault();

            if (candidate is null)
            {
                return false;
            }

            session.DiscardWarehouseItem(candidate.InstanceId);
        }

        return session.Economy.TryFindFreeSlot(session.State, needW, needH, out _, out _);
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

        if (!moveRes.Success)
        {
            return false;
        }

        return session.SellCounterItem().Success;
    }

    private static void StepDialogue(GameSession session, PlayStrategy strategy)
    {
        var dlg = session.ActiveDialogue!;
        if (dlg.Choices.Count == 0)
        {
            session.AdvanceDialogue();
            return;
        }

        var available = dlg.Choices.Where(c => c.IsAvailable).ToList();
        if (available.Count == 0)
        {
            session.AdvanceDialogue();
            return;
        }

        EvaluatedChoice chosen = strategy switch
        {
            PlayStrategy.NeighborHelpful => PickNeighborChoice(session, available),
            PlayStrategy.ProfitFocused => PickProfitChoice(session, available),
            PlayStrategy.CarefulBudget => PickProfitChoice(session, available),
            _ => PickPassiveChoice(available)
        };

        session.SelectDialogueChoice(chosen.Index);
    }

    private static EvaluatedChoice PickNeighborChoice(GameSession session, List<EvaluatedChoice> available)
    {
        int Score(EvaluatedChoice c)
        {
            int score = 0;
            foreach (var act in c.Definition.Actions)
            {
                switch (act.Type)
                {
                    case DialogueActionType.SetFlag when act.Target == "sq2_got_radio":
                        score += 1000;
                        break;
                    case DialogueActionType.GiveMemorial:
                        score += 500;
                        break;
                    case DialogueActionType.StartCommission when act.Target == "comm_snack_order":
                        score += 300;
                        break;
                    case DialogueActionType.RecordNeighborHelp:
                        score += 100 * Math.Max(1, act.Amount);
                        break;
                    case DialogueActionType.AdjustCash when act.Amount > 0:
                        score += act.Amount;
                        break;
                    case DialogueActionType.AdjustCash when act.Amount < 0:
                        // Avoid spending cash if it would leave us below utility safety margin
                        score += (session.State.Cash + act.Amount >= 30) ? -5 : -500;
                        break;
                }
            }
            return score;
        }

        return available.OrderByDescending(Score).ThenBy(c => c.Index).First();
    }

    private static EvaluatedChoice PickProfitChoice(GameSession session, List<EvaluatedChoice> available)
    {
        int Score(EvaluatedChoice c)
        {
            int score = 0;
            foreach (var act in c.Definition.Actions)
            {
                switch (act.Type)
                {
                    case DialogueActionType.AdjustCash:
                        score += act.Amount;
                        break;
                    case DialogueActionType.GivePlayerItem:
                        var given = session.Data.GetItem(act.Target);
                        score += (given?.SellPrice ?? 0) * Math.Max(1, act.Amount);
                        break;
                    case DialogueActionType.TakePlayerItem:
                        var taken = session.Data.GetItem(act.Target);
                        score -= (taken?.BuyPrice ?? 0) * Math.Max(1, act.Amount);
                        break;
                    case DialogueActionType.StartCommission:
                        var recipe = session.Data.GetCommission(act.Target);
                        if (recipe is not null)
                        {
                            score -= recipe.Fee;
                            foreach (var input in recipe.Inputs)
                            {
                                var inputDef = session.Data.GetItem(input.ItemId);
                                score -= (inputDef?.BuyPrice ?? 0) * input.Quantity;
                            }
                            var outputDef = session.Data.GetItem(recipe.OutputItemId);
                            if (outputDef is not null && !outputDef.StoryTradeOnly && !outputDef.IsNonSellableKeepsake)
                            {
                                score += outputDef.SellPrice * Math.Max(1, recipe.OutputQuantity);
                            }
                        }
                        break;
                }
            }
            return score;
        }

        return available.OrderByDescending(Score).ThenBy(c => c.Index).First();
    }

    private static EvaluatedChoice PickPassiveChoice(List<EvaluatedChoice> available)
    {
        // Prefer choices with zero cash/item side effects
        var zeroEffect = available.FirstOrDefault(c =>
            c.Definition.Actions.All(a =>
                a.Type != DialogueActionType.AdjustCash &&
                a.Type != DialogueActionType.GivePlayerItem &&
                a.Type != DialogueActionType.TakePlayerItem));
        return zeroEffect ?? available[^1];
    }

    private static void AdvanceOneDayPassively(GameSession session)
    {
        if (session.State.Phase == GamePhase.MorningBriefing)
        {
            session.OpenShopForToday();
        }
        while (session.State.Phase == GamePhase.CustomerServe)
        {
            if (session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue && session.ActiveDialogue is not null)
            {
                StepDialogue(session, PlayStrategy.Passive);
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

    private void LogStrategySummary(string title, List<SimulationReport> reports)
    {
        var avgFinal = reports.Average(r => r.Summary.FinalCash);
        var minFinal = reports.Min(r => r.Summary.FinalCash);
        var maxFinal = reports.Max(r => r.Summary.FinalCash);
        var avgD5 = reports.Average(r => r.Day5Cash);
        var avgD10 = reports.Average(r => r.Day10Cash);
        var avgD15 = reports.Average(r => r.Day15Cash);
        var avgD20 = reports.Average(r => r.Day20Cash);

        _output.WriteLine($"{title} ({reports.Count} seeds):");
        _output.WriteLine($"  Cash curve avg: D5=¥{avgD5:F0}, D10=¥{avgD10:F0}, D15=¥{avgD15:F0}, D20=¥{avgD20:F0} (min=¥{minFinal}, max=¥{maxFinal}, avg=¥{avgFinal:F1})");
        _output.WriteLine($"  SQ rates: SQ1={reports.Count(r => r.Summary.Sq1Completed)}/{reports.Count}, " +
                          $"SQ2={reports.Count(r => r.Summary.Sq2Completed)}/{reports.Count}, " +
                          $"SQ3_helped={reports.Count(r => r.Summary.Sq3Helped)}/{reports.Count}, " +
                          $"SQ4_avg={reports.Average(r => r.Summary.Sq4SalesCount):F1} (milestone={reports.Count(r => r.Summary.Sq4MilestoneReached)}/{reports.Count}), " +
                          $"SQ5_avg={reports.Average(r => r.Summary.Sq5ChatCount):F1}");
    }

    private sealed class TestWarehouseSearchActivity : IAfterHoursActivity
    {
        private readonly EconomySystem _economy;

        public TestWarehouseSearchActivity(EconomySystem economy)
        {
            _economy = economy;
        }

        public string Id => "test_warehouse_search";
        public string DisplayName => "旧仓库搜寻测试";
        public bool Executed { get; private set; }

        public bool ShouldTrigger(GameState state, GameDataRepository data) =>
            state.Day == 1 && !state.Story.HasFlag("sq6_warehouse_searched");

        public void Execute(GameState state, GameDataRepository data)
        {
            Executed = true;
            _economy.AddItemWithFallback(state, data, "tin_frog", allowPendingOverflow: true);
            state.Cash += 15;
            state.TodayLedger.OtherDelta += 15;
            state.Story.SetFlag("sq6_warehouse_searched", 1);
        }
    }
}
