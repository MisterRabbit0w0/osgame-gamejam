using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class InventoryEncounterDirectorTests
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

    private static GameDataRepository LoadRepo() => GameDataRepository.LoadFromDirectory(LocateDataDir());

    private static void SuppressAllSideQuests(GameState state)
    {
        state.Story.SetFlag("sq1_completed", 1);
        state.Story.SetFlag("sq1_stage_7", 1);
        state.Story.SetFlag("sq2_stage_4", 1);
        state.Story.SetFlag("sq2_completed", 1);
        state.Story.SetFlag("sq3_simin_met", 1);
        state.Story.SetFlag("sq3_simin_ended", 1);
        state.Story.SetFlag("sq4_stage_5", 1);
        state.Story.SetFlag("sq4_completed", 1);
        state.Story.SetFlag("sq5_ended", 1);
        state.Story.SetFlag("crafted_working_radio", 1);
    }

    [Fact]
    public void BuildSnapshot_CapturesAgingInFlightCommissionsAndExactStorageLayoutCapacity_WithoutMutation()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.StoragePlacements.Clear();
        session.State.Day = 5;
        session.State.Cash = 120;

        // Place an old item (AcquiredDay = 1 -> age 4) and a same-day ordinary purchase (AcquiredDay = 5).
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "thermos", out var oldThermos, 0, 0).Success);
        oldThermos!.AcquiredDay = 1;
        oldThermos.AcquiredFromOrdinaryPurchase = false;

        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var todayMug, 2, 0).Success);
        todayMug!.AcquiredDay = 5;
        todayMug.AcquiredFromOrdinaryPurchase = true;

        // Place cloth_bundle and start comm_cloth_shoes so cloth_shoes is in-flight!
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "cloth_bundle", out _, 3, 0).Success);
        Assert.True(session.StartCommission("comm_cloth_shoes").Success);

        // Place radio_parts so comm_fix_radio has a partial-recipe deficit for broken_radio!
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "radio_parts", out _, 4, 0).Success);

        int rngBefore = session.State.RngStep;
        int serialBefore = session.State.NextItemSerial;
        int placementsBefore = session.State.StoragePlacements.Count;

        var snap = session.Director.BuildSnapshot(session.State, repo);

        // Read-only invariant: BuildSnapshot must never mutate state.
        Assert.Equal(rngBefore, session.State.RngStep);
        Assert.Equal(serialBefore, session.State.NextItemSerial);
        Assert.Equal(placementsBefore, session.State.StoragePlacements.Count);

        Assert.Equal(4, snap.StockProfiles["thermos"].OldestAgeDays);
        Assert.False(snap.StockProfiles["thermos"].AllAcquiredTodayByPurchase);
        Assert.True(snap.StockProfiles["enamel_mug"].AllAcquiredTodayByPurchase);
        Assert.Equal(1, snap.InFlightCommissionOutputs.GetValueOrDefault("cloth_shoes"));
        Assert.Equal(1, snap.EffectiveStock.GetValueOrDefault("cloth_shoes"));

        // Because comm_cloth_shoes is already active/in-flight, cloth_bundle is NOT a deficit;
        // whereas comm_fix_radio is missing broken_radio while owning radio_parts (partial-recipe synergy).
        Assert.False(snap.CommissionInputDeficits.ContainsKey("cloth_bundle"));
        Assert.Equal(1, snap.CommissionInputDeficits.GetValueOrDefault("broken_radio"));
        Assert.Contains("broken_radio", snap.PartialRecipeAffinityItemIds);

        // Verify StorageCapacitySnapshot matches StorageLayout.CanReceive across all footprints!
        var layout = new StorageLayout(session.State, repo.GetItem);
        Assert.Equal(layout.CanReceive("enamel_mug"), snap.Space.CanReceive1x1);
        Assert.Equal(layout.CanReceive("comic_book"), snap.Space.CanReceive2x1);
        Assert.Equal(layout.CanReceive("thermos"), snap.Space.CanReceive2x1);
        Assert.Equal(layout.CanReceive("broken_radio"), snap.Space.CanReceive2x2);
    }

    [Fact]
    public void AnalyzeCapacity_MatchesCanReceive_OnCheckerboardFragmentedAndOverflowGrids()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var state = new GameState { Day = 3, Cash = 100 };

        // Fill 6x5 cabinet completely with 30 1x1 items + fill 3x3 counter with 8 1x1 items (leaving only a 1x1 hole on counter).
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _, x, y).Success);
            }
        }
        // Add 8 more 1x1 items via PendingDelivery so StorageLayout packs them onto the 3x3 counter (8/9 cells used -> 1x1 fits, 2x1/2x2 don't).
        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();
        for (int i = 0; i < 8; i++)
        {
            state.WarehouseItems.Add(new WarehouseItem
            {
                InstanceId = eco.NextInstanceId(state),
                ItemId = "milk_candy",
                X = 0,
                Y = 0,
                Width = 1,
                Height = 1,
                AcquiredDay = 3
            });
        }
        layout.Sync();

        var cap = StorageLayout.AnalyzeCapacity(state, repo.GetItem);
        Assert.Equal(layout.CanReceive("enamel_mug"), cap.CanReceive1x1);
        Assert.Equal(layout.CanReceive("comic_book"), cap.CanReceive2x1);
        Assert.Equal(layout.CanReceive("broken_radio"), cap.CanReceive2x2);
        Assert.True(cap.CanReceive1x1);
        Assert.False(cap.CanReceive2x1);
        Assert.False(cap.CanReceive2x2);
        Assert.True(cap.CabinetOccupancy >= 0.99);
    }

    [Fact]
    public void ShuffleBag_InsideDeadband_EliminatesLongStreaksAndMaintainsBalanced5050Ratio()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        var state = new GameState
        {
            Day = 8,
            Cash = 200, // Well above low-cash deadband (28 * 1.6 = 44.8)
            RngSeed = 4242
        };
        SuppressAllSideQuests(state);
        // 3 items -> ~17% cabinet occupancy (well inside deadband < 70%).
        eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _);
        eco.TryAddItemToWarehouse(state, repo, "thermos", out _);
        eco.TryAddItemToWarehouse(state, repo, "flashlight", out _);

        int buyCount = 0;
        int sellCount = 0;
        int maxRun = 0;
        int currentRun = 0;
        VisitKind? lastKind = null;

        for (int step = 0; step < 240; step++)
        {
            state.DayQuota = 6;
            state.TodayLedger = new DailyLedger { Day = state.Day };
            state.ResetDailyVisitorTracking();

            var visit = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(visit);
            Assert.Equal("ShuffleBag", scheduler.LastDecisionTrace!.IntentReason);
            Assert.Equal(0.0, scheduler.LastDecisionTrace.CashRiskSignal, precision: 6);
            Assert.Equal(0.0, scheduler.LastDecisionTrace.SpacePressureSignal, precision: 6);
            Assert.Equal(0.0, scheduler.LastDecisionTrace.ClampedBuyDelta, precision: 6);

            if (visit!.Kind == VisitKind.TradeBuyFromShop) buyCount++;
            else if (visit.Kind == VisitKind.TradeSellToShop) sellCount++;

            if (visit.Kind == lastKind)
            {
                currentRun++;
            }
            else
            {
                lastKind = visit.Kind;
                currentRun = 1;
            }
            maxRun = Math.Max(maxRun, currentRun);
        }

        double buyRatio = (double)buyCount / (buyCount + sellCount);
        Assert.InRange(buyRatio, 0.48, 0.52);
        // With bagSize=4 (2B, 2S), max streak across bag boundaries is mathematically <= 4.
        Assert.True(maxRun <= repo.Config.EncounterDirector.BuySellBagSize,
            $"Expected max consecutive streak <= {repo.Config.EncounterDirector.BuySellBagSize}, got {maxRun}.");
    }

    [Fact]
    public void DdaResponseCurves_RespectBiasCapAndAdaptationBounds()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);
        var cfg = repo.Config.EncounterDirector;

        int lowCashBuys = 0;
        int lowCashTotal = 0;
        for (int trial = 0; trial < 200; trial++)
        {
            var state = new GameState
            {
                Day = 8,
                Cash = 10, // Far below daily utility ¥28
                RngSeed = 7000 + trial * 17
            };
            state.Director.AdaptationFactor = cfg.MaxAdaptationFactor;
            SuppressAllSideQuests(state);
            eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _);
            eco.TryAddItemToWarehouse(state, repo, "thermos", out _);

            state.DayQuota = 6;
            state.TodayLedger = new DailyLedger { Day = 8 };
            state.ResetDailyVisitorTracking();

            var visit = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(visit);
            var trace = scheduler.LastDecisionTrace!;
            Assert.True(trace.CashRiskSignal > 0.5);
            Assert.True(trace.ClampedBuyDelta <= cfg.MaxBuyBiasDelta + 1e-9,
                $"Bias Cap violated: ClampedBuyDelta={trace.ClampedBuyDelta} > {cfg.MaxBuyBiasDelta}");

            lowCashTotal++;
            if (visit!.Kind == VisitKind.TradeBuyFromShop) lowCashBuys++;
        }

        double lowCashBuyRatio = (double)lowCashBuys / lowCashTotal;
        // Elevated above 50%, yet strictly capped below 100% (Bias Cap prevents deterministic rescue exploit).
        Assert.InRange(lowCashBuyRatio, 0.60, 0.85);

        // Verify AdaptationFactor rises only on genuine stockout declines, NOT manual seller/in-stock declines.
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5;
        session.State.Cash = 100;
        session.State.Director.AdaptationFactor = 1.0;

        var stockoutVisit = new CustomerVisit
        {
            VisitId = "d5_v1",
            Kind = VisitKind.TradeBuyFromShop,
            CustomerId = "npc_male_001",
            RequestItemId = "working_radio" // Not owned -> genuine stockout!
        };
        session.Director.OnOrdinaryTradeDeclined(session.State, repo, stockoutVisit);
        Assert.True(session.State.Director.AdaptationFactor > 1.0);

        double afterStockout = session.State.Director.AdaptationFactor;
        var sellerDecline = new CustomerVisit
        {
            VisitId = "d5_v2",
            Kind = VisitKind.TradeSellToShop,
            CustomerId = "npc_male_001",
            OfferItemId = "enamel_mug"
        };
        session.Director.OnOrdinaryTradeDeclined(session.State, repo, sellerDecline);
        Assert.Equal(afterStockout, session.State.Director.AdaptationFactor, precision: 6);
    }

    [Fact]
    public void SmartDrop_HardSpatialFilter_Prevents2x2SellerOffersWhenOnly1x1Fits()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 0.0; // Force sellers
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        for (int trial = 0; trial < 80; trial++)
        {
            var state = new GameState
            {
                Day = 8,
                Cash = 200,
                RngSeed = 12000 + trial * 13
            };
            SuppressAllSideQuests(state);

            // Fill 6x5 cabinet + 8/9 counter slots so ONLY 1x1 fits (CanReceive2x2 == false, CanReceive2x1 == false).
            for (int y = 0; y < 5; y++)
            {
                for (int x = 0; x < 6; x++)
                {
                    eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _, x, y);
                }
            }
            for (int i = 0; i < 8; i++)
            {
                state.WarehouseItems.Add(new WarehouseItem
                {
                    InstanceId = eco.NextInstanceId(state),
                    ItemId = "milk_candy",
                    X = 0,
                    Y = 0,
                    Width = 1,
                    Height = 1,
                    AcquiredDay = 6
                });
            }

            state.DayQuota = 6;
            state.TodayLedger = new DailyLedger { Day = 8 };
            state.ResetDailyVisitorTracking();

            var visit = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(visit);
            Assert.Equal(VisitKind.TradeSellToShop, visit!.Kind);
            var offerDef = repo.Items[visit.OfferItemId!];
            Assert.Equal(1, offerDef.GridWidth);
            Assert.Equal(1, offerDef.GridHeight);
            Assert.True(scheduler.LastDecisionTrace!.SpatialFilteredOutCount > 0);
            Assert.False(scheduler.LastDecisionTrace.Snapshot.CanReceive2x2);
        }
    }

    [Fact]
    public void BuyerUtility_PrioritizesStagnantOldStockAndCraftedOutputsOverSameDayPurchases()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 1.0; // Force buyers
        repo.Config.EncounterDirector.BuyerContextSplitProbability = 0.95;
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        int oldThermosPicks = 0;
        int todayMugPicks = 0;
        bool sawCooldownTrace = false;
        bool sawAgingTrace = false;

        for (int trial = 0; trial < 200; trial++)
        {
            var state = new GameState
            {
                Day = 7,
                Cash = 150,
                RngSeed = 30000 + trial * 11
            };
            SuppressAllSideQuests(state);

            eco.TryAddItemToWarehouse(state, repo, "thermos", out var oldThermos, 0, 0);
            oldThermos!.AcquiredDay = 1; // 6 days stagnant -> triggers StagnantHardPity + aging response curve

            eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out var freshMug, 2, 0);
            freshMug!.AcquiredDay = 7; // Bought today -> anti-script cooldown!
            freshMug.AcquiredFromOrdinaryPurchase = true;

            state.DayQuota = 6;
            state.TodayLedger = new DailyLedger { Day = 7 };
            state.ResetDailyVisitorTracking();

            var visit = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(visit);
            if (visit!.RequestItemId == "thermos") oldThermosPicks++;
            else if (visit.RequestItemId == "enamel_mug") todayMugPicks++;

            var trace = scheduler.LastDecisionTrace!;
            if (trace.PoolChannel == "ContextSmartDrop")
            {
                var mugTrace = trace.CandidateWeights.FirstOrDefault(c => c.ItemId == "enamel_mug");
                var thermosTrace = trace.CandidateWeights.FirstOrDefault(c => c.ItemId == "thermos");
                if (mugTrace is not null && mugTrace.CooldownMultiplier < 0.99) sawCooldownTrace = true;
                if (thermosTrace is not null && thermosTrace.AgingMultiplier > 1.2) sawAgingTrace = true;
            }
        }

        Assert.True(sawCooldownTrace, "Expected DecisionTrace to record same-day purchase cooldown.");
        Assert.True(sawAgingTrace, "Expected DecisionTrace to record stagnant aging boost.");
        Assert.True(oldThermosPicks > todayMugPicks * 2,
            $"Expected stagnant 6-day thermos ({oldThermosPicks}) to strongly outdraw same-day purchased mug ({todayMugPicks}).");
    }

    [Fact]
    public void StatefulPity_StockoutHardPityAndDirectiveStatefulHardPityTriggerAndReset()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        // 1. Stockout Hard Pity guarantees an in-stock request and resets ConsecutiveStockoutCount to 0.
        repo.Config.NormalNpcBuyProbability = 1.0;
        var stockState = new GameState { Day = 6, Cash = 150, RngSeed = 5151 };
        SuppressAllSideQuests(stockState);
        eco.TryAddItemToWarehouse(stockState, repo, "enamel_mug", out _);
        stockState.Director.ConsecutiveStockoutCount = repo.Config.EncounterDirector.StockoutHardPityThreshold;
        stockState.DayQuota = 6;
        stockState.TodayLedger = new DailyLedger { Day = 6 };
        stockState.ResetDailyVisitorTracking();

        var pityBuy = scheduler.PickNextVisitor(stockState, repo);
        Assert.NotNull(pityBuy);
        Assert.Equal("enamel_mug", pityBuy!.RequestItemId);
        Assert.Equal(0, stockState.Director.ConsecutiveStockoutCount);
        Assert.StartsWith("StockoutHardPity", scheduler.LastDecisionTrace!.PityTriggered);

        // 2. Directive Stateful Hard Pity triggers on a non-calendar-pity day (Day 5, not in [4, 7, 10, 14]).
        repo.Config.NormalNpcBuyProbability = 0.0;
        var dirState = new GameState { Day = 5, Cash = 150, RngSeed = 6161 };
        // Keep broken_radio directive active; suppress other side quests so broken_radio is the unique supply directive.
        dirState.Story.SetFlag("sq1_completed", 1);
        dirState.Story.SetFlag("sq2_stage_4", 1);
        dirState.Story.SetFlag("sq2_completed", 1);
        dirState.Story.SetFlag("sq3_simin_ended", 1);
        dirState.Story.SetFlag("sq4_stage_5", 1);
        dirState.Story.SetFlag("sq5_ended", 1);
        dirState.Director.DirectiveDroughtVisits["craft_broken_radio_supply"] = 5;
        dirState.DayQuota = 5;
        dirState.TodayLedger = new DailyLedger { Day = 5 };
        dirState.ResetDailyVisitorTracking();

        var pitySell = scheduler.PickNextVisitor(dirState, repo);
        Assert.NotNull(pitySell);
        Assert.Equal(VisitKind.TradeSellToShop, pitySell!.Kind);
        Assert.Equal("broken_radio", pitySell.OfferItemId);
        Assert.Equal(0, dirState.Director.DirectiveDroughtVisits.GetValueOrDefault("craft_broken_radio_supply"));
        Assert.StartsWith("DirectiveStatefulHardPity", scheduler.LastDecisionTrace!.PityTriggered);
    }

    [Fact]
    public void StoryProtection_NeverPoachesProtectedQuestItemEvenWhenStagnant()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 1.0;
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        for (int trial = 0; trial < 80; trial++)
        {
            var state = new GameState { Day = 7, Cash = 150, RngSeed = 8800 + trial * 7 };
            // sq4_stage_5 NOT set -> wooden_toy is protected by sq4_protect_wooden_toy!
            state.Story.SetFlag("sq1_completed", 1);
            state.Story.SetFlag("sq2_completed", 1);
            state.Story.SetFlag("sq3_simin_ended", 1);
            state.Story.SetFlag("sq5_ended", 1);

            eco.TryAddItemToWarehouse(state, repo, "wooden_toy", out var toy, 0, 0);
            toy!.AcquiredDay = 1; // Very old, yet still story-protected!
            eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _, 1, 0);

            state.DayQuota = 6;
            state.TodayLedger = new DailyLedger { Day = 7 };
            state.ResetDailyVisitorTracking();

            var visit = scheduler.PickNextVisitor(state, repo);
            Assert.NotNull(visit);
            if (visit!.Kind == VisitKind.TradeBuyFromShop)
            {
                Assert.NotEqual("wooden_toy", visit.RequestItemId);
            }
        }
    }

    [Fact]
    public void V5LegacySaveCompatibility_AndSameSeedDeterminismAcrossMidDayReload()
    {
        var repo = LoadRepo();

        // 1. Legacy v5 JSON missing Director & AcquiredDay loads cleanly with safe defaults.
        const string legacyJson = """
        {
          "Day": 4,
          "Phase": "CustomerServe",
          "Cash": 95,
          "WarehouseItems": [
            { "InstanceId": "item_1", "ItemId": "enamel_mug", "X": 0, "Y": 0, "Width": 1, "Height": 1 }
          ]
        }
        """;
        var loadedLegacy = SaveManager.Deserialize(legacyJson, repo);
        Assert.NotNull(loadedLegacy);
        Assert.NotNull(loadedLegacy!.Director);
        Assert.Equal(1.0, loadedLegacy.Director.AdaptationFactor, precision: 6);
        Assert.Empty(loadedLegacy.Director.BuySellBag);
        Assert.Equal(0, loadedLegacy.WarehouseItems[0].AcquiredDay);

        // 2. Determinism across mid-day save/reload: original vs reloaded sessions produce identical visitor logs!
        var orig = new GameSession(repo);
        orig.StartNewGame(2026);
        AdvanceToDay(orig, targetDay: 4);

        string midSaveJson = SaveManager.Serialize(orig.State);
        // Verify debug decision traces are NOT bloated into v5 save JSON.
        using (var doc = JsonDocument.Parse(midSaveJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("LastDecisionTrace", out _));
            Assert.False(doc.RootElement.TryGetProperty("RecentDecisionTraces", out _));
        }

        var reloaded = new GameSession(repo);
        reloaded.LoadState(SaveManager.Deserialize(midSaveJson, repo)!);

        var origLog = PlayDeterministicDays(orig, untilDay: 9);
        var reloadLog = PlayDeterministicDays(reloaded, untilDay: 9);

        Assert.Equal(origLog, reloadLog);
        Assert.Equal(orig.State.Cash, reloaded.State.Cash);
        Assert.Equal(orig.State.Director.AdaptationFactor, reloaded.State.Director.AdaptationFactor, precision: 6);
        Assert.Equal(orig.State.Director.BuySellBag, reloaded.State.Director.BuySellBag);
    }

    [Fact]
    public void DynamicResupply_BoostsUnlockedCommissionInputDeficitAndStopsWhenInFlight()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 0.0; // Force sellers
        repo.Config.EncounterDirector.SellerContextSplitProbability = 0.95;
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        int missingClothHits = 0;
        int inFlightClothHits = 0;

        for (int trial = 0; trial < 200; trial++)
        {
            // Case A: comm_cloth_shoes unlocked, cloth_bundle missing -> Dynamic Resupply boosts cloth_bundle!
            var missingState = new GameState { Day = 6, Cash = 150, RngSeed = 40000 + trial * 13 };
            SuppressAllSideQuests(missingState);
            missingState.Story.Unlock("comm_cloth_shoes");
            missingState.DayQuota = 6;
            missingState.TodayLedger = new DailyLedger { Day = 6 };
            missingState.ResetDailyVisitorTracking();
            var vA = scheduler.PickNextVisitor(missingState, repo);
            if (vA?.OfferItemId == "cloth_bundle") missingClothHits++;

            // Case B: identical seed, but comm_cloth_shoes is ALREADY in-flight -> cloth_shoes in EffectiveStock, no deficit boost!
            var inFlightState = new GameState { Day = 6, Cash = 150, RngSeed = 40000 + trial * 13 };
            SuppressAllSideQuests(inFlightState);
            inFlightState.Story.Unlock("comm_cloth_shoes");
            inFlightState.ActiveCommissions.Add(new ActiveCommission
            {
                InstanceId = "comm_1",
                RecipeId = "comm_cloth_shoes",
                StartDay = 6,
                DueDay = 7,
                Claimed = false
            });
            inFlightState.DayQuota = 6;
            inFlightState.TodayLedger = new DailyLedger { Day = 6 };
            inFlightState.ResetDailyVisitorTracking();
            var vB = scheduler.PickNextVisitor(inFlightState, repo);
            if (vB?.OfferItemId == "cloth_bundle") inFlightClothHits++;
        }

        Assert.True(missingClothHits > inFlightClothHits,
            $"Expected Dynamic Resupply to boost cloth_bundle when missing ({missingClothHits}) vs in-flight ({inFlightClothHits}).");
    }

    [Fact]
    public void EmptyAndLowStockRestockBias_ActivatesBelowUtilityWhenAffordableAndRampsSmoothly()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        (double BuyRatio, double Ge4BuyDays, double ConsecGe3Days, int RestockFlips) RunScenario(int cash, int stockUnits)
        {
            int trials = 300;
            int totalBuy = 0, totalSlots = 0, ge4Days = 0, consecGe3 = 0, restockFlips = 0;

            for (int t = 0; t < trials; t++)
            {
                var st = new GameState
                {
                    Day = 8,
                    Cash = cash,
                    RngSeed = 20000 + t * 29,
                    DayQuota = 6,
                    TodayLedger = new DailyLedger { Day = 8 }
                };
                SuppressAllSideQuests(st);
                for (int k = 0; k < stockUnits; k++)
                {
                    eco.TryAddItemToWarehouse(st, repo, "enamel_mug", out _);
                }

                int dayBuy = 0, curRun = 0, maxRun = 0;
                for (int i = 0; i < 6; i++)
                {
                    var v = scheduler.PickNextVisitor(st, repo);
                    Assert.NotNull(v);
                    st.TodayLedger.CustomersServed++;
                    totalSlots++;
                    var reason = scheduler.LastDecisionTrace!.IntentReason;
                    if (reason is "DdaEmptyShelfSellerBias" or "DdaLowStockRestockBias")
                    {
                        restockFlips++;
                    }
                    if (v!.Kind == VisitKind.TradeBuyFromShop)
                    {
                        dayBuy++;
                        totalBuy++;
                        curRun++;
                        if (curRun > maxRun) maxRun = curRun;
                    }
                    else
                    {
                        curRun = 0;
                    }
                }

                if (dayBuy >= 4) ge4Days++;
                if (maxRun >= 3) consecGe3++;
            }

            return ((double)totalBuy / totalSlots, (double)ge4Days / trials, (double)consecGe3 / trials, restockFlips);
        }

        // 1. Empty shelf + Cash=20 (< DailyUtilityCost ¥28, yet >= cheapest ordinary item ¥10) MUST trigger strong seller bias!
        var emptyLowCash = RunScenario(cash: 20, stockUnits: 0);
        Assert.True(emptyLowCash.RestockFlips > 100);
        Assert.InRange(emptyLowCash.BuyRatio, 0.12, 0.28);
        Assert.True(emptyLowCash.Ge4BuyDays <= 0.02, $"Expected <= 2% days with >=4 buyers on empty shelf, got {emptyLowCash.Ge4BuyDays:P1}");
        Assert.True(emptyLowCash.ConsecGe3Days <= 0.02, $"Expected <= 2% days with >=3 consecutive buyers on empty shelf, got {emptyLowCash.ConsecGe3Days:P1}");

        // 2. Empty shelf + Cash=5 (cannot afford ANY ordinary seller item) must NOT trigger futile seller bias.
        var emptyBroke = RunScenario(cash: 5, stockUnits: 0);
        Assert.Equal(0, emptyBroke.RestockFlips);
        Assert.InRange(emptyBroke.BuyRatio, 0.45, 0.55);

        // 3. Smooth proactive low-stock ramp when cash is healthy: 0 items < 1 item < 2 items < 3 items (deadband 50%).
        var emptyHealthy = RunScenario(cash: 100, stockUnits: 0);
        var oneLeft = RunScenario(cash: 100, stockUnits: 1);
        var twoLeft = RunScenario(cash: 100, stockUnits: 2);
        var threeLeft = RunScenario(cash: 100, stockUnits: 3);

        Assert.True(oneLeft.RestockFlips > 0);
        Assert.True(twoLeft.RestockFlips > 0);
        Assert.Equal(0, threeLeft.RestockFlips);
        Assert.True(emptyHealthy.BuyRatio < oneLeft.BuyRatio &&
                    oneLeft.BuyRatio < twoLeft.BuyRatio &&
                    twoLeft.BuyRatio < threeLeft.BuyRatio,
            $"Expected monotonic low-stock ramp: 0={emptyHealthy.BuyRatio:P1} < 1={oneLeft.BuyRatio:P1} < 2={twoLeft.BuyRatio:P1} < 3={threeLeft.BuyRatio:P1}");
        Assert.InRange(threeLeft.BuyRatio, 0.46, 0.54);

        // 4. Low stock + low cash (1 item left, Cash=15 < utility): cash-liquidation buyer bias takes precedence over restock!
        var lowStockLowCash = RunScenario(cash: 15, stockUnits: 1);
        Assert.Equal(0, lowStockLowCash.RestockFlips);
        Assert.True(lowStockLowCash.BuyRatio > 0.58,
            $"Expected low-cash liquidation priority when 1 item remains at Cash=15, got {lowStockLowCash.BuyRatio:P1}");
    }

    [Fact]
    public void GameDataValidator_CatchesInvalidEncounterDirectorAndDirectivePityConfigs()
    {
        var repo = LoadRepo();
        repo.Config.EncounterDirector.BuySellBagSize = 1;
        repo.Config.EncounterDirector.MaxBuyBiasDelta = 0.8;
        repo.Config.EncounterDirector.LowStockDeadbandUnits = 0;
        repo.Config.EncounterDirector.EmptyStockSellerBiasDelta = 0.1;
        repo.Config.EncounterDirector.MinAdaptationFactor = 1.5;
        repo.Config.EncounterDirector.MaxAdaptationFactor = 0.8;
        repo.StoryRules.ItemDirectives[0].SoftPityVisits = 6;
        repo.StoryRules.ItemDirectives[0].HardPityVisits = 3;

        var errors = GameDataValidator.Validate(repo);
        Assert.Contains(errors, e => e.Contains("buySellBagSize"));
        Assert.Contains(errors, e => e.Contains("maxBuyBiasDelta"));
        Assert.Contains(errors, e => e.Contains("lowStockDeadbandUnits"));
        Assert.Contains(errors, e => e.Contains("emptyStockSellerBiasDelta"));
        Assert.Contains(errors, e => e.Contains("adaptation range"));
        Assert.Contains(errors, e => e.Contains("softPityVisits"));
    }

    private static void AdvanceToDay(GameSession session, int targetDay)
    {
        int guard = 0;
        while (session.State.Day < targetDay &&
               session.State.Phase is not (GamePhase.Bankruptcy or GamePhase.GoodEnding) &&
               guard++ < 2000)
        {
            StepDeterministically(session);
        }
    }

    private static List<string> PlayDeterministicDays(GameSession session, int untilDay)
    {
        var log = new List<string>();
        string? lastVisitKey = null;
        int guard = 0;

        while (session.State.Day <= untilDay &&
               session.State.Phase is not (GamePhase.Bankruptcy or GamePhase.GoodEnding) &&
               guard++ < 3000)
        {
            if (session.State.CurrentVisit is { } v)
            {
                string key = $"{session.State.Day}:{v.VisitId}:{v.CustomerId}:{v.Kind}:{v.RequestItemId ?? v.OfferItemId ?? v.DialogueId}";
                if (key != lastVisitKey)
                {
                    lastVisitKey = key;
                    log.Add(key);
                }
            }
            StepDeterministically(session);
        }

        return log;
    }

    private static void StepDeterministically(GameSession session)
    {
        if (session.State.Phase == GamePhase.MorningBriefing)
        {
            if (session.State.CounterItem is not null) session.TryStoreCounterItemInWarehouse();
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
        else if (session.ActiveDialogue is not null)
        {
            if (session.ActiveDialogue.Choices.Count == 0)
            {
                session.AdvanceDialogue();
            }
            else
            {
                var firstAvail = session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                session.SelectDialogueChoice(firstAvail.Index);
            }
        }
        else if (session.State.Phase == GamePhase.CustomerServe && session.State.CurrentVisit is { } visit)
        {
            if (visit.Kind == VisitKind.TradeBuyFromShop &&
                visit.RequestItemId is not null &&
                session.Economy.GetItemCount(session.State, visit.RequestItemId) > 0)
            {
                session.AcceptCurrentTrade(visit.RequestItemId);
            }
            else if (visit.Kind == VisitKind.TradeSellToShop &&
                     visit.OfferItemId is not null &&
                     session.State.Cash - visit.FixedPrice >= session.Data.Config.DailyUtilityCost + 10)
            {
                if (session.State.CounterItem is not null) session.TryStoreCounterItemInWarehouse();
                if (!session.BuyFromCurrentCustomer().Success)
                {
                    session.DeclineCurrentTrade();
                }
                else
                {
                    session.TryStoreCounterItemInWarehouse();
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
    }
}
