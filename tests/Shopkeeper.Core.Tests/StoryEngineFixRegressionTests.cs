using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class StoryEngineFixRegressionTests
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

    private static void AssertNoWarehouseOverlaps(GameState state)
    {
        for (int i = 0; i < state.WarehouseItems.Count; i++)
        {
            var a = state.WarehouseItems[i];
            Assert.True(a.X >= 0 && a.Y >= 0 && a.Width > 0 && a.Height > 0);
            Assert.True(a.X + a.Width <= state.WarehouseWidth && a.Y + a.Height <= state.WarehouseHeight);
            for (int j = i + 1; j < state.WarehouseItems.Count; j++)
            {
                var b = state.WarehouseItems[j];
                bool overlaps = a.X < b.X + b.Width &&
                                a.X + a.Width > b.X &&
                                a.Y < b.Y + b.Height &&
                                a.Y + a.Height > b.Y;
                Assert.False(
                    overlaps,
                    $"WarehouseItems overlap detected between {a.InstanceId} ({a.X},{a.Y},{a.Width}x{a.Height}) and {b.InstanceId} ({b.X},{b.Y},{b.Width}x{b.Height}).");
            }
        }
    }

    private static void FillEntireWarehouseWith1x1(EconomySystem economy, GameState state, GameDataRepository data, string itemId = "enamel_mug")
    {
        state.WarehouseItems.Clear();
        for (int y = 0; y < state.WarehouseHeight; y++)
        {
            for (int x = 0; x < state.WarehouseWidth; x++)
            {
                Assert.True(economy.TryAddItemToWarehouse(state, data, itemId, out _, x, y).Success);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Fix 1: CustomerScheduler afternoonBlockedByStories mirrors Afternoon caps
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix1_Day15ForenoonLastOrdinarySlot_CountsUrgentAfternoonStoriesAndTriggersPityOverride()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 1.0; // Every non-pity ordinary slot rolls a buyer

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        var state = new GameState
        {
            Day = 15,
            Period = DayPeriod.Forenoon,
            Moment = PhaseMoment.During,
            DayQuota = 7,
            ForenoonQuota = 4,
            AfternoonQuota = 3,
            ForenoonServed = 2,
            AfternoonServed = 0,
            TodayStoryCount = 2, // main_day20_inheritance + sq1_stage_7 already ran in Forenoon
            Cash = 200,
            RngSeed = 2026,
            TodayLedger = new DailyLedger { Day = 15, CustomersServed = 2 }
        };

        // Mark Forenoon stories as done and unlock 3 urgent/last-chance Day 15 Afternoon stories:
        // sq2_du_stage_5, sq3_simin_essay, sq5_linan_stage_4 (all distinct customers, all eligible Afternoon.During).
        state.Story.RecordEventVisit("main_day20_inheritance", 15, completed: true);
        state.Story.RecordEventVisit("sq1_stage_6", 13, completed: true);
        state.Story.RecordEventVisit("sq1_stage_7", 15, completed: true);

        state.Story.SetFlag("sq2_stage_4", 1, 10);
        state.Story.RecordEventVisit("sq2_du_stage_4", 10, completed: true);

        state.Story.SetFlag("sq3_candy_sale", 1, 6);
        state.Story.RecordEventVisit("sq3_simin_score", 10, completed: true);

        state.Story.SetFlag("sq5_city_3", 1, 11);
        state.Story.RecordEventVisit("sq5_linan_stage_3", 11, completed: true);

        // Suppress sq4 and sq5_stage_5 Forenoon visits so slots FN#3 and FN#4 are ordinary slots.
        state.Story.SetFlag("sq4_stage_5", 1, 12);
        state.Story.SetFlag("sq4_stage_6", 1, 13);
        state.Story.RecordEventVisit("sq4_yy_stage_5", 12, completed: true);
        state.Story.RecordEventVisit("sq4_yy_stage_6", 13, completed: true);
        state.Story.RecordEventVisit("sq4_yy_stage_7", 14, completed: true);

        // Provide sellable stock so buyer visits can spawn.
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _).Success);

        // Sanity: Afternoon really has 3 urgent/last-chance eligible story visits on Day 15.
        var afternoonEligible = story.GetEligibleStoryVisitsForSlot(state, repo, DayPeriod.Afternoon, PhaseMoment.During);
        Assert.True(afternoonEligible.Count >= 3);

        // FN#3 (served = 2, remainingSlots = 5, afternoonBlockedByStories = 3 -> remainingOrdinary = 2):
        // NOT last ordinary slot yet -> NormalNpcBuyProbability=1.0 rolls a buyer.
        var fn3 = scheduler.PickNextVisitor(state, repo);
        Assert.NotNull(fn3);
        Assert.Equal(VisitKind.TradeBuyFromShop, fn3!.Kind);
        state.TodayLedger.CustomersServed++;
        state.ForenoonServed++;

        // FN#4 (served = 3, remainingSlots = 4, afternoonBlockedByStories = 3 -> remainingOrdinary = 1):
        // TRUE last ordinary slot of Day 15 -> StoryPityDayLastSlotOverride MUST force seller offering novel_book!
        var fn4 = scheduler.PickNextVisitor(state, repo);
        Assert.NotNull(fn4);
        Assert.Equal(VisitKind.TradeSellToShop, fn4!.Kind);
        Assert.Equal("novel_book", fn4.OfferItemId);
        Assert.Equal("StoryPityDayLastSlotOverride", scheduler.LastDecisionTrace!.IntentReason);
    }

    [Fact]
    public void Fix1_AfternoonBlockedByStories_IncludesPinnedAfternoonAndDeduplicatesSameCustomer()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 1.0;
        repo.ScheduledVisits.Clear();

        // Day 4: quota=5 (FN=3, AN=2, maxStoryPerDay=2, maxUrgentNonPinned=4).
        // Already 2 Forenoon stories served -> unpinned non-urgent cap (2) is exhausted,
        // but 1 pinned Afternoon visit still blocks 1 Afternoon slot; a second Afternoon visit
        // for the SAME customer (!AllowSameCustomerMultipleVisits) must NOT double-count.
        repo.ScheduledVisits.AddRange(new[]
        {
            new ScheduledStoryVisitDef
            {
                Id = "an_pinned_1",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day1_opening",
                Priority = 90,
                Timing = new StoryTimingDef { Period = DayPeriod.Afternoon, Moment = PhaseMoment.During },
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4, CustomerSlot = 4 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "an_pinned_dup_customer",
                CustomerId = "town_aunt_wang",
                DialogueId = "main_day9_midgame",
                Priority = 85,
                Timing = new StoryTimingDef { Period = DayPeriod.Afternoon, Moment = PhaseMoment.During },
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4, CustomerSlot = 5 }
            },
            new ScheduledStoryVisitDef
            {
                Id = "an_urgent_other",
                CustomerId = "town_uncle_zhang",
                DialogueId = "main_day1_opening",
                Priority = 80,
                Urgent = true,
                Timing = new StoryTimingDef { Period = DayPeriod.Afternoon, Moment = PhaseMoment.During },
                Time = new StoryTimeTriggerDef { MinDay = 4, MaxDay = 4 }
            }
        });

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        var state = new GameState
        {
            Day = 4, // broken_radio pity day
            Period = DayPeriod.Forenoon,
            Moment = PhaseMoment.During,
            DayQuota = 5,
            ForenoonQuota = 3,
            AfternoonQuota = 2,
            ForenoonServed = 2,
            AfternoonServed = 0,
            TodayStoryCount = 2,
            Cash = 100,
            RngSeed = 404,
            TodayLedger = new DailyLedger { Day = 4, CustomersServed = 2 }
        };
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "enamel_mug", out _).Success);

        // FN#3: remainingSlots = 3, afternoonBlockedByStories = 2 (an_pinned_1 + an_urgent_other, dup customer ignored)
        // -> remainingOrdinary = 1 -> MUST trigger StoryPityDayLastSlotOverride on FN#3!
        var fn3 = scheduler.PickNextVisitor(state, repo);
        Assert.NotNull(fn3);
        Assert.Equal(VisitKind.TradeSellToShop, fn3!.Kind);
        Assert.Equal("broken_radio", fn3.OfferItemId);
        Assert.Equal("StoryPityDayLastSlotOverride", scheduler.LastDecisionTrace!.IntentReason);
    }

    // -------------------------------------------------------------------------
    // Fix 2: Tier-1 pity feasibility & side-quest precedence over optional main
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix2_Tier1Pity_SideQuestPreemptsMainCraftAndSkipsUnaffordableOrNonFittingDirectives()
    {
        var repo = LoadRepo();
        repo.Config.NormalNpcBuyProbability = 0.0; // Always seller
        repo.ScheduledVisits.Clear();

        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var scheduler = new CustomerScheduler(eco, story);

        // Case A: Day 7 has BOTH craft_broken_radio_supply (main, 2x2, ¥20) and sq5_rubiks_cube_supply (sq5, 1x1, ¥8)
        // active, affordable, and fitting. Side-quest directive MUST take precedence over optional main craft directive!
        var stateBoth = new GameState
        {
            Day = 7,
            DayQuota = 6,
            Cash = 100,
            RngSeed = 707,
            TodayLedger = new DailyLedger { Day = 7 }
        };
        stateBoth.Story.SetFlag("sq2_completed", 1); // isolate sq5 vs main broken_radio
        stateBoth.Story.SetFlag("sq4_stage_5", 1);
        stateBoth.Story.SetFlag("sq5_city_1", 1, 2);

        var visit1 = scheduler.PickNextVisitor(stateBoth, repo);
        Assert.NotNull(visit1);
        Assert.Equal(VisitKind.TradeSellToShop, visit1!.Kind);
        Assert.Equal("rubiks_cube", visit1.OfferItemId);
        Assert.Equal("DirectiveCalendarPity:sq5_rubiks_cube_supply", scheduler.LastDecisionTrace!.PityTriggered);

        // Next seller on the same day: rubiks_cube already offered -> main craft_broken_radio_supply now fires!
        stateBoth.TodayLedger.CustomersServed++;
        var visit2 = scheduler.PickNextVisitor(stateBoth, repo);
        Assert.NotNull(visit2);
        Assert.Equal("broken_radio", visit2!.OfferItemId);

        // Case B: Cash = 12 (< broken_radio ¥20, >= rubiks_cube ¥8) AND no 2x2 space -> broken_radio is skipped,
        // rubiks_cube (1x1, ¥8) still triggers cleanly!
        var stateTight = new GameState
        {
            Day = 7,
            DayQuota = 6,
            Cash = 12,
            RngSeed = 708,
            TodayLedger = new DailyLedger { Day = 7 }
        };
        stateTight.Story.SetFlag("sq2_completed", 1);
        stateTight.Story.SetFlag("sq4_stage_5", 1);
        stateTight.Story.SetFlag("sq5_city_1", 1, 2);
        // Fill cabinet with checkerboard so NO 2x2 fits, leaving 1x1 space.
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                if ((x + y) % 2 == 0)
                {
                    Assert.True(eco.TryAddItemToWarehouse(stateTight, repo, "enamel_mug", out _, x, y).Success);
                }
            }
        }
        // Also fill 3x3 counter checkerboard so no 2x2 fits on counter either.
        var layout = new StorageLayout(stateTight, repo.GetItem);
        layout.Sync();
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                if ((x + y) % 2 == 0)
                {
                    var key = $"pending:enamel_mug#{stateTight.PendingDeliveryItemIds.Count}";
                    stateTight.PendingDeliveryItemIds.Add("enamel_mug");
                    stateTight.StoragePlacements[key] = new StoragePlacement { Area = "counter", X = x, Y = y };
                }
            }
        }

        var visitTight = scheduler.PickNextVisitor(stateTight, repo);
        Assert.NotNull(visitTight);
        Assert.Equal("rubiks_cube", visitTight!.OfferItemId);

        // Case C: Stateful hard pity drought on BOTH main broken_radio (drought 5) and sq4 wooden_toy (drought 4)
        // on a non-calendar-pity day (Day 5) -> side-quest sq4_wooden_toy_supply wins over main!
        var stateDrought = new GameState
        {
            Day = 5,
            DayQuota = 5,
            Cash = 100,
            RngSeed = 709,
            TodayLedger = new DailyLedger { Day = 5 }
        };
        stateDrought.Story.SetFlag("sq2_completed", 1);
        stateDrought.Story.SetFlag("sq5_ended", 1);
        stateDrought.Director.DirectiveDroughtVisits["craft_broken_radio_supply"] = 5;
        stateDrought.Director.DirectiveDroughtVisits["sq4_wooden_toy_supply"] = 4;

        var visitDrought = scheduler.PickNextVisitor(stateDrought, repo);
        Assert.NotNull(visitDrought);
        Assert.Equal("wooden_toy", visitDrought!.OfferItemId);
        Assert.StartsWith("DirectiveStatefulHardPity:sq4_wooden_toy_supply", scheduler.LastDecisionTrace!.PityTriggered);

        // Case D: Unaffordable only-directive (Day 4, Cash = 5 < broken_radio ¥20) must NOT trigger Tier-1 pity or force last-slot seller override.
        repo.Config.NormalNpcBuyProbability = 1.0;
        var stateBroke = new GameState
        {
            Day = 4,
            DayQuota = 5,
            Cash = 5,
            RngSeed = 710,
            TodayLedger = new DailyLedger { Day = 4, CustomersServed = 4 }
        };
        stateBroke.Story.SetFlag("sq2_completed", 1);
        stateBroke.Story.SetFlag("sq4_stage_5", 1);
        stateBroke.Story.SetFlag("sq5_ended", 1);
        Assert.True(eco.TryAddItemToWarehouse(stateBroke, repo, "enamel_mug", out _).Success);

        var visitBroke = scheduler.PickNextVisitor(stateBroke, repo);
        Assert.NotNull(visitBroke);
        Assert.Equal(VisitKind.TradeBuyFromShop, visitBroke!.Kind);
    }

    // -------------------------------------------------------------------------
    // Fix 3: StorageLayout vs WarehouseItems desync, rotation, and HasOverflow
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix3_ActiveStorageLayoutDrag_AllowsCommissionClaimWithoutOverlapOrFalseOverflow()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var commissions = new CommissionSystem(eco, story);

        var state = new GameState { Day = 5, Cash = 200 };
        state.Story.Unlock("comm_fix_radio");
        state.Story.Unlock("comm_snack_order");

        // Fill all 30 WarehouseItems cells AND occupy legacy CounterItem.
        FillEntireWarehouseWith1x1(eco, state, repo, "enamel_mug");
        state.CounterItem = new CounterItem
        {
            InstanceId = eco.NextInstanceId(state),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };

        // Sync StorageLayout so StoragePlacements is active, then drag 4 cabinet items onto the 3x3 counter
        // to open a real 2x2 hole at cabinet (0,0)-(1,1) (WarehouseItems stays 30/30 stale).
        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();
        Assert.True(state.StoragePlacements.Count > 0);

        var toMove = state.WarehouseItems
            .Where(w => w.X <= 1 && w.Y <= 1)
            .ToList();
        Assert.Equal(4, toMove.Count);

        int moved = 0;
        for (int cy = 0; cy < 3 && moved < toMove.Count; cy++)
        {
            for (int cx = 0; cx < 3 && moved < toMove.Count; cx++)
            {
                var target = new StoragePlacement { Area = "counter", X = cx, Y = cy };
                if (layout.TryMove(toMove[moved].InstanceId, target))
                {
                    moved++;
                }
            }
        }
        Assert.Equal(4, moved);

        // Add due comm_fix_radio (2x2 working_radio) and comm_snack_order (2x 1x1 lollipop).
        var radioComm = new ActiveCommission { InstanceId = "c_radio", RecipeId = "comm_fix_radio", StartDay = 3, DueDay = 5 };
        var candyComm = new ActiveCommission { InstanceId = "c_candy", RecipeId = "comm_snack_order", StartDay = 4, DueDay = 5 };
        state.ActiveCommissions.Add(radioComm);
        state.ActiveCommissions.Add(candyComm);

        // Claiming MUST succeed using the real StorageLayout space (no false WarehouseFull!).
        var radioRes = commissions.ClaimCommission(state, repo, radioComm.InstanceId);
        Assert.True(radioRes.Success, radioRes.Message);
        Assert.True(radioComm.Claimed);
        Assert.Equal(1, eco.GetItemCount(state, "working_radio"));

        var candyRes = commissions.ClaimCommission(state, repo, candyComm.InstanceId);
        Assert.True(candyRes.Success, candyRes.Message);
        Assert.True(candyComm.Claimed);
        Assert.Equal(2, eco.GetItemCount(state, "lollipop"));

        // WarehouseItems must remain 100% collision-free!
        AssertNoWarehouseOverlaps(state);

        // StorageLayout.Sync() places every claimed unit cleanly on the board with zero unplaced entries,
        // and AnalyzeCapacity MUST report HasOverflow == false (no permanent false DDA skew!).
        layout.Sync();
        Assert.Empty(layout.UnplacedEntries);
        var cap = StorageLayout.AnalyzeCapacity(state, repo.GetItem);
        Assert.False(cap.HasOverflow);
    }

    [Fact]
    public void Fix3_TrueFullBoardStillRejectsClaimAndReportsOverflow_AndLegacyRotationIsCollisionSafe()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var commissions = new CommissionSystem(eco, story);

        // Part A: Active StorageLayout genuinely full (30 cabinet + 9 counter = 39 cells) -> WarehouseFull!
        var fullState = new GameState { Day = 5, Cash = 200 };
        FillEntireWarehouseWith1x1(eco, fullState, repo, "enamel_mug");
        for (int i = 0; i < 9; i++)
        {
            fullState.PendingDeliveryItemIds.Add("enamel_mug");
        }
        var layout = new StorageLayout(fullState, repo.GetItem);
        layout.Sync();
        Assert.Empty(layout.UnplacedEntries);
        Assert.False(StorageLayout.AnalyzeCapacity(fullState, repo.GetItem).HasOverflow);

        var dueComm = new ActiveCommission { InstanceId = "c_full", RecipeId = "comm_snack_order", StartDay = 4, DueDay = 5 };
        fullState.ActiveCommissions.Add(dueComm);

        var blocked = commissions.ClaimCommission(fullState, repo, dueComm.InstanceId);
        Assert.False(blocked.Success);
        Assert.Equal(ActionErrorCode.WarehouseFull, blocked.ErrorCode);
        Assert.False(dueComm.Claimed);

        // Adding 1 genuine unplaced overflow item -> AnalyzeCapacity.HasOverflow MUST become true!
        fullState.PendingDeliveryItemIds.Add("enamel_mug");
        Assert.True(StorageLayout.AnalyzeCapacity(fullState, repo.GetItem).HasOverflow);

        // Part B: Legacy mode (StoragePlacements.Count == 0) with ONLY a vertical 1x2 hole (0,0)-(0,1):
        // Claiming cloth_shoes (2x1) succeeds via collision-safe rotation to (1x2) at (0,0)!
        var rotState = new GameState { Day = 5, Cash = 200 };
        FillEntireWarehouseWith1x1(eco, rotState, repo, "enamel_mug");
        rotState.WarehouseItems.RemoveAll(w => w.X == 0 && (w.Y == 0 || w.Y == 1));
        rotState.CounterItem = new CounterItem
        {
            InstanceId = eco.NextInstanceId(rotState),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        Assert.Empty(rotState.StoragePlacements);

        var shoesComm = new ActiveCommission { InstanceId = "c_shoes", RecipeId = "comm_cloth_shoes", StartDay = 4, DueDay = 5 };
        rotState.ActiveCommissions.Add(shoesComm);

        var rotRes = commissions.ClaimCommission(rotState, repo, shoesComm.InstanceId);
        Assert.True(rotRes.Success, rotRes.Message);
        var placedShoes = Assert.Single(rotState.WarehouseItems, w => w.ItemId == "cloth_shoes");
        Assert.Equal((0, 0, 1, 2), (placedShoes.X, placedShoes.Y, placedShoes.Width, placedShoes.Height));
        AssertNoWarehouseOverlaps(rotState);
    }

    // -------------------------------------------------------------------------
    // Fix 4: CommissionSystem.CanStartCommission blocks post-TotalDays dispatch
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix4_CanStartCommission_BlocksDispatchWhenDueDayExceedsTotalDays()
    {
        var repo = LoadRepo();
        // Add a synthetic 2-day unlocked commission with no time.maxDay to verify Day 14 (DueDay 16 > 15).
        repo.Commissions["comm_test_2day"] = new CommissionRecipeDef
        {
            Id = "comm_test_2day",
            Title = "测试两日委托",
            CraftsmanName = "测试匠人",
            Fee = 5,
            LeadDays = 2,
            OutputItemId = "enamel_mug",
            OutputQuantity = 1,
            UnlockedByDefault = true
        };

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Cash = 200;
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "cloth_bundle", out _).Success);

        // Day 14: comm_cloth_shoes (leadDays=1 -> DueDay 15 <= 15) allowed; comm_test_2day (leadDays=2 -> DueDay 16 > 15) blocked!
        session.State.Day = 14;
        var ok14 = session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes");
        Assert.True(ok14.Success);

        var blocked2Day = session.Commissions.CanStartCommission(session.State, repo, "comm_test_2day");
        Assert.False(blocked2Day.Success);
        Assert.Equal(ActionErrorCode.CommissionPastFinalDay, blocked2Day.ErrorCode);
        Assert.Equal(CommissionUnavailableKind.PastFinalDay, blocked2Day.UnavailableKind);

        int cashBefore = session.State.Cash;
        var startBlocked = session.StartCommission("comm_test_2day");
        Assert.False(startBlocked.Success);
        Assert.Equal(ActionErrorCode.CommissionPastFinalDay, startBlocked.ErrorCode);
        Assert.Equal(cashBefore, session.State.Cash);
        Assert.Empty(session.State.ActiveCommissions);

        // Day 15: comm_cloth_shoes (leadDays=1 -> DueDay 16 > 15) blocked even with ignoreDailyLimits: true!
        session.State.Day = 15;
        var blocked15 = session.Commissions.CanStartCommission(session.State, repo, "comm_cloth_shoes", ignoreDailyLimits: true);
        Assert.False(blocked15.Success);
        Assert.Equal(ActionErrorCode.CommissionPastFinalDay, blocked15.ErrorCode);
        Assert.Equal(CommissionUnavailableKind.PastFinalDay, blocked15.UnavailableKind);
    }

    // -------------------------------------------------------------------------
    // Fix 5: GameSession.LoadState re-aliases LedgerHistory[^1] to TodayLedger
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix5_LoadState_ReAliasesTodayLedgerWithLedgerHistoryAfterSettlement()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Day = 5;
        session.State.Cash = 200;
        session.State.TodayLedger = new DailyLedger { Day = 5 };

        // Apply settlement for Day 5 so TodaySettlementApplied == true and LedgerHistory[^1].Day == 5.
        session.Economy.ApplyClosingSettlement(session.State, repo);
        session.State.TodaySettlementApplied = true;
        session.State.Phase = GamePhase.ClosingSettlement;
        session.State.Period = DayPeriod.Closing;
        session.State.Moment = PhaseMoment.After;

        // Round-trip through SaveManager JSON (which deserializes TodayLedger and LedgerHistory[^1] as distinct objects).
        var json = SaveManager.Serialize(session.State);
        var loaded = SaveManager.Deserialize(json);
        Assert.NotNull(loaded);
        Assert.False(ReferenceEquals(loaded!.TodayLedger, loaded.LedgerHistory[^1]));

        var reloaded = new GameSession(repo);
        reloaded.LoadState(loaded);

        // LoadState MUST re-alias LedgerHistory[^1] to TodayLedger so Night expenses/commissions stay in sync!
        Assert.True(ReferenceEquals(reloaded.State.TodayLedger, reloaded.State.LedgerHistory[^1]));

        reloaded.State.Story.Unlock("comm_snack_order");
        var res = reloaded.Commissions.StartCommission(reloaded.State, repo, "comm_snack_order", ignoreDailyLimits: true);
        Assert.True(res.Success);
        Assert.Equal(reloaded.State.TodayLedger.CommissionExpense, reloaded.State.LedgerHistory[^1].CommissionExpense);
        Assert.True(reloaded.State.LedgerHistory[^1].CommissionExpense > 0);
    }

    // -------------------------------------------------------------------------
    // Fix 6: FinishDialogueVisit runs SyncStoryProgress before CompleteStoryVisit
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix6_FinishDialogueVisit_EvaluatesMilestonesBeforeCompleteOnFlagsCheck()
    {
        var repo = LoadRepo();
        const string eventId = "evt_milestone_complete_test";
        const string dlgId = "dlg_milestone_complete_test";

        repo.Dialogues[dlgId] = new DialogueGraphDef
        {
            Id = dlgId,
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Speaker = "秦相守",
                    Text = "我来取最后一件木头玩具。",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new()
                        {
                            Text = "收好第五件玩具。",
                            Actions = new List<DialogueActionDef>
                            {
                                new() { Type = DialogueActionType.AddFlagCounter, Target = "sq4_toy_sales", Amount = 1 }
                            }
                        }
                    }
                }
            }
        };
        repo.ScheduledVisits.Add(new ScheduledStoryVisitDef
        {
            Id = eventId,
            CustomerId = "story_yang_yi",
            DialogueId = dlgId,
            CompleteOnFlags = new List<string> { "sq4_milestone_5" },
            Time = new StoryTimeTriggerDef { MinDay = 1, MaxDay = 15 }
        });

        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.Story.SetFlag("sq4_toy_sales", 4, 1);
        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Forenoon;
        session.State.Moment = PhaseMoment.During;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "d1_v1",
            ScheduledEventId = eventId,
            QueueSlot = 1,
            CustomerId = "story_yang_yi",
            Kind = VisitKind.StoryDialogue,
            DialogueId = dlgId
        };
        session.State.CurrentVisit.Hydrate(repo, 1);

        session.LoadState(session.State);
        Assert.Equal("start", session.ActiveDialogue?.CurrentNode.Id);
        Assert.False(session.State.Story.HasFlag("sq4_milestone_5"));

        // Selecting the terminal choice runs AddFlagCounter -> sq4_toy_sales=5 and immediately invokes
        // FinishDialogueVisit without an intermediate CommitMutation; SyncStoryProgress MUST grant
        // sq4_milestone_5 BEFORE CompleteStoryVisit checks CompleteOnFlags!
        session.SelectDialogueChoice(0);
        Assert.Equal(5, session.State.Story.GetFlag("sq4_toy_sales"));
        Assert.True(session.State.Story.HasFlag("sq4_milestone_5"));
        Assert.True(session.State.Story.HasCompletedEvent(eventId));
    }

    // -------------------------------------------------------------------------
    // Fix 7: DrainPendingDeliveries migrates placements & shifts ordinals cleanly
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix7_DrainPendingDeliveries_MigratesPendingPlacementAndShiftsHigherOrdinals()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var state = new GameState { Day = 3, Cash = 100 };

        // Fill 29/30 warehouse cells (only (5,4) is free -> fits 1x1 enamel_mug, cannot fit 2x2 working_radio).
        FillEntireWarehouseWith1x1(eco, state, repo, "milk_candy");
        state.WarehouseItems.RemoveAll(w => w.X == 5 && w.Y == 4);

        // Queue 3 pending enamel_mug copies plus 1 pending working_radio with distinct counter placements.
        state.PendingDeliveryItemIds.AddRange(new[] { "enamel_mug", "working_radio", "enamel_mug", "enamel_mug" });
        state.StoragePlacements["pending:enamel_mug#0"] = new StoragePlacement { Area = "counter", X = 0, Y = 0, Rotated = false };
        state.StoragePlacements["pending:enamel_mug#1"] = new StoragePlacement { Area = "counter", X = 1, Y = 0, Rotated = false };
        state.StoragePlacements["pending:enamel_mug#2"] = new StoragePlacement { Area = "counter", X = 2, Y = 0, Rotated = false };
        state.StoragePlacements["pending:working_radio#0"] = new StoragePlacement { Area = "counter", X = 0, Y = 1, Rotated = false };

        // First drain: only pending:enamel_mug#0 fits into (5,4).
        var arrived1 = eco.DrainPendingDeliveries(state, repo);
        var placed0 = Assert.Single(arrived1);
        Assert.Equal("enamel_mug", placed0.ItemId);

        // Migrated onto placed0.InstanceId with original (0,0), higher ordinals shifted down (#1->#0, #2->#1).
        Assert.True(state.StoragePlacements.TryGetValue(placed0.InstanceId, out var migrated0));
        Assert.Equal(("counter", 0, 0), (migrated0!.Area, migrated0.X, migrated0.Y));
        Assert.Equal(("counter", 1, 0), (state.StoragePlacements["pending:enamel_mug#0"].Area, state.StoragePlacements["pending:enamel_mug#0"].X, state.StoragePlacements["pending:enamel_mug#0"].Y));
        Assert.Equal(("counter", 2, 0), (state.StoragePlacements["pending:enamel_mug#1"].Area, state.StoragePlacements["pending:enamel_mug#1"].X, state.StoragePlacements["pending:enamel_mug#1"].Y));
        Assert.False(state.StoragePlacements.ContainsKey("pending:enamel_mug#2"));
        Assert.Equal(("counter", 0, 1), (state.StoragePlacements["pending:working_radio#0"].Area, state.StoragePlacements["pending:working_radio#0"].X, state.StoragePlacements["pending:working_radio#0"].Y));

        // Free 1 more cell -> second drain migrates old #1 (now #0) onto placed1 and shifts old #2 to #0!
        state.WarehouseItems.RemoveAll(w => w.X == 4 && w.Y == 4);
        var arrived2 = eco.DrainPendingDeliveries(state, repo);
        var placed1 = Assert.Single(arrived2);
        Assert.Equal(("counter", 1, 0), (state.StoragePlacements[placed1.InstanceId].Area, state.StoragePlacements[placed1.InstanceId].X, state.StoragePlacements[placed1.InstanceId].Y));
        Assert.Equal(("counter", 2, 0), (state.StoragePlacements["pending:enamel_mug#0"].Area, state.StoragePlacements["pending:enamel_mug#0"].X, state.StoragePlacements["pending:enamel_mug#0"].Y));
        Assert.False(state.StoragePlacements.ContainsKey("pending:enamel_mug#1"));
        Assert.Equal(new[] { "working_radio", "enamel_mug" }, state.PendingDeliveryItemIds);
    }

    // -------------------------------------------------------------------------
    // Fix 8: EvaluateTimeTrigger checks completion/flag BEFORE minDays <= 0
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix8_EvaluateTimeTrigger_ZeroMinDaysStillRequiresCompletedEventAndFlag()
    {
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var state = new GameState { Day = 5 };

        var evtTrigger = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MaxDay = 15,
            MinDaysAfterEvent = new Dictionary<string, int> { ["prereq_evt"] = 0 }
        };
        Assert.False(story.EvaluateTimeTrigger(evtTrigger, ownerEventId: null, state));

        state.Story.RecordEventVisit("prereq_evt", 5, completed: true);
        Assert.True(story.EvaluateTimeTrigger(evtTrigger, ownerEventId: null, state));

        var flagTrigger = new StoryTimeTriggerDef
        {
            MinDay = 1,
            MaxDay = 15,
            MinDaysAfterFlag = new Dictionary<string, int> { ["prereq_flag"] = 0 }
        };
        Assert.False(story.EvaluateTimeTrigger(flagTrigger, ownerEventId: null, state));

        state.Story.SetFlag("prereq_flag", 1, 5);
        Assert.True(story.EvaluateTimeTrigger(flagTrigger, ownerEventId: null, state));
    }

    // -------------------------------------------------------------------------
    // Fix 9: ActiveCommission.IgnoredDailyLimit excluded from daily quota count
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix9_IgnoredDailyLimitCommission_ExcludedFromDailyCountAndSaveCompatible()
    {
        var repo = LoadRepo();
        var eco = new EconomySystem();
        var story = new StoryProcessor(eco);
        var commissions = new CommissionSystem(eco, story);

        var state = new GameState { Day = 5, Cash = 300 };
        state.Story.Unlock("comm_snack_order");
        state.Story.Unlock("comm_cloth_shoes");
        state.Story.Unlock("comm_refurb_lamp");
        state.Story.Unlock("comm_fix_radio");
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "cloth_bundle", out _).Success);
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "radio_parts", out _).Success);
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "radio_parts", out _).Success);
        Assert.True(eco.TryAddItemToWarehouse(state, repo, "broken_radio", out _).Success);

        // Story-bypassed commission sets IgnoredDailyLimit=true and does NOT consume daily or per-recipe quota.
        var bypassRes = commissions.StartCommission(state, repo, "comm_snack_order", ignoreDailyLimits: true);
        Assert.True(bypassRes.Success);
        var bypassComm = Assert.Single(state.ActiveCommissions);
        Assert.True(bypassComm.IgnoredDailyLimit);
        Assert.Equal(0, commissions.GetTodayDispatchedCount(state));
        Assert.Equal(0, commissions.GetTodayRecipeDispatchedCount(state, "comm_snack_order"));

        // Player still has full 3 daytime commissions available!
        Assert.True(commissions.StartCommission(state, repo, "comm_cloth_shoes").Success);
        Assert.True(commissions.StartCommission(state, repo, "comm_refurb_lamp").Success);
        Assert.True(commissions.StartCommission(state, repo, "comm_fix_radio").Success);
        Assert.Equal(3, commissions.GetTodayDispatchedCount(state));

        // Legacy v5 JSON without IgnoredDailyLimit deserializes as false (save-compatible).
        var legacyComm = JsonSerializer.Deserialize<ActiveCommission>(
            """{"InstanceId":"comm_legacy","RecipeId":"comm_cloth_shoes","StartDay":5,"DueDay":6,"Claimed":false}""");
        Assert.NotNull(legacyComm);
        Assert.False(legacyComm!.IgnoredDailyLimit);
    }

    // -------------------------------------------------------------------------
    // Fix 10: Mid-dialogue TakePlayerItem discard protection (sq3_simin_money)
    // -------------------------------------------------------------------------

    [Fact]
    public void Fix10_MidDialogueTakePlayerItemGuard_ProtectsLollipopAcrossAllStorageLocationsWhileAllowingOtherDiscards()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.StoragePlacements.Clear();
        session.State.Day = 6;
        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Forenoon;
        session.State.Moment = PhaseMoment.During;

        // Place 1 lollipop in Warehouse + 1 unrelated enamel_mug in Warehouse.
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "lollipop", out var whLollipop).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var whMug).Success);

        // Start sq3_simin_money and advance to 'found' (after choosing "找到了，今天刚进到。", BEFORE 'reward').
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "d6_v1",
            ScheduledEventId = "sq3_simin_money",
            QueueSlot = 1,
            CustomerId = "story_simin",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq3_simin_money"
        };
        session.State.ActiveDialogueNodeId = "found";
        session.LoadState(session.State);
        Assert.Equal("found", session.ActiveDialogue?.CurrentNode.Id);

        // 1. Warehouse lollipop (only copy) MUST be rejected across CanDiscardOwnedEntry and all discard entry points!
        Assert.False(session.CanDiscardOwnedEntry(whLollipop!.InstanceId));
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardWarehouseItem(whLollipop.InstanceId).ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardOwnedEntry(whLollipop.InstanceId).ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardItemById("lollipop").ErrorCode);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "lollipop"));

        // 2. Unrelated enamel_mug MUST still be discardable (overflow recovery stays functional)!
        Assert.True(session.CanDiscardOwnedEntry(whMug!.InstanceId));
        Assert.True(session.DiscardOwnedEntry(whMug.InstanceId).Success);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "enamel_mug"));

        // 3. Counter lollipop (only copy) MUST be rejected!
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "lollipop",
            Width = 1,
            Height = 1
        };
        Assert.False(session.CanDiscardOwnedEntry(session.State.CounterItem.InstanceId));
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardCounterItem().ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardOwnedEntry(session.State.CounterItem.InstanceId).ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardItemById("lollipop").ErrorCode);

        // 4. PendingDelivery lollipop (only copy) MUST be rejected!
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Add("lollipop");
        Assert.False(session.CanDiscardOwnedEntry("pending:lollipop#0"));
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardOwnedEntry("pending:lollipop#0").ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardItemById("lollipop").ErrorCode);

        // 5. With 2 lollipops owned (1 pending + 1 warehouse), discarding 1 spare SUCCEEDS, then discarding the last FAILS!
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "lollipop", out var spareLollipop).Success);
        Assert.True(session.CanDiscardOwnedEntry("pending:lollipop#0"));
        Assert.True(session.DiscardOwnedEntry("pending:lollipop#0").Success);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "lollipop"));
        Assert.False(session.CanDiscardOwnedEntry(spareLollipop!.InstanceId));
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardWarehouseItem(spareLollipop.InstanceId).ErrorCode);

        // 6. Add another spare so 1 remains after 'reward', advance to 'reward' -> lollipop consumed by TakePlayerItem,
        //    and once on 'reward' (OnEnterActions already ran), the remaining spare can be discarded!
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "lollipop", out var postRewardLollipop).Success);
        int guard = 0;
        while (session.ActiveDialogue is { Choices.Count: 0 } &&
               session.ActiveDialogue.CurrentNode.Id != "reward" &&
               guard++ < 30)
        {
            session.AdvanceDialogue();
        }
        Assert.Equal("reward", session.ActiveDialogue?.CurrentNode.Id);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "lollipop"));
        var survivingKey = session.State.WarehouseItems.Single(w => w.ItemId == "lollipop").InstanceId;
        Assert.NotNull(postRewardLollipop);
        Assert.True(session.CanDiscardOwnedEntry(survivingKey));
        Assert.True(session.DiscardItemById("lollipop").Success);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "lollipop"));
    }
}
