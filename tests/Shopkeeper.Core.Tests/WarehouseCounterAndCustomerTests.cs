using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;
using Xunit.Abstractions;

namespace Shopkeeper.Core.Tests;

public sealed class WarehouseCounterAndCustomerTests
{
    private readonly ITestOutputHelper _output;

    public WarehouseCounterAndCustomerTests(ITestOutputHelper output)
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

    private static GameSession CreateEmptyWarehouseSession(int seed = 1995)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(seed);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        return session;
    }

    private static GameSession CreateDefaultSession(int seed = 1995)
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var session = new GameSession(repo);
        session.StartNewGame(seed);
        return session;
    }

    private static void SetupVisitWithNextPending(GameSession session, CustomerVisit visit, int totalQuota = 2)
    {
        session.State.Story.RecordEventVisit("main_day1_opening", session.State.Day, completed: true);
        visit.QueueSlot = Math.Max(1, visit.QueueSlot);
        visit.Hydrate(session.Data, session.State.Day);
        session.State.DayQuota = Math.Max(2, totalQuota);
        session.State.ResetDailyVisitorTracking();
        session.State.TodayLedger.CustomersServed = 0;
        session.State.CurrentVisit = visit;
        session.State.Phase = GamePhase.CustomerServe;
    }

    private static void SetupSingleVisit(GameSession session, CustomerVisit visit)
    {
        visit.QueueSlot = Math.Max(1, visit.QueueSlot);
        visit.Hydrate(session.Data, session.State.Day);
        session.State.DayQuota = 1;
        session.State.ResetDailyVisitorTracking();
        session.State.TodayLedger.CustomersServed = 0;
        session.State.CurrentVisit = visit;
        session.State.Phase = GamePhase.CustomerServe;
    }

    private static void FillEntireWarehouseWith1x1(GameSession session, string itemId = "enamel_mug")
    {
        session.State.WarehouseItems.Clear();
        for (int y = 0; y < session.State.WarehouseHeight; y++)
        {
            for (int x = 0; x < session.State.WarehouseWidth; x++)
            {
                var res = session.Economy.TryAddItemToWarehouse(session.State, session.Data, itemId, out _, x, y);
                Assert.True(res.Success);
            }
        }
        Assert.Equal(session.Economy.GetTotalCellCount(session.State), session.Economy.GetOccupiedCellCount(session.State));
        Assert.Equal(0, session.Economy.GetFreeCellCount(session.State));
    }

    // -------------------------------------------------------------------------
    // 1. Finite Grid Warehouse (6x8 + 1x1 / 1x2 / 2x1 / 2x2)
    // -------------------------------------------------------------------------

    [Fact]
    public void NewGame_PlacesStartingInventoryCleanlyWithinConfiguredGridWithoutOverlap()
    {
        var session = CreateDefaultSession();
        var state = session.State;

        Assert.Equal(session.Data.Config.WarehouseWidth, state.WarehouseWidth);
        Assert.Equal(session.Data.Config.WarehouseHeight, state.WarehouseHeight);
        Assert.Equal(6, state.WarehouseWidth);
        Assert.Equal(8, state.WarehouseHeight);
        Assert.Null(state.CounterItem);
        Assert.Empty(state.PendingDeliveryItemIds);

        int expectedItemCount = session.Data.Config.StartingInventory.Values.Sum();
        Assert.Equal(expectedItemCount, state.WarehouseItems.Count);
        Assert.Equal(expectedItemCount, state.TotalOwnedItemCount);

        var occupied = new HashSet<(int X, int Y)>();
        foreach (var item in state.WarehouseItems)
        {
            var def = session.Data.Items[item.ItemId];
            Assert.Equal(def.GridWidth, item.Width);
            Assert.Equal(def.GridHeight, item.Height);
            Assert.True(session.Economy.IsInBounds(state, item.X, item.Y, item.Width, item.Height));

            for (int dy = 0; dy < item.Height; dy++)
            {
                for (int dx = 0; dx < item.Width; dx++)
                {
                    Assert.True(occupied.Add((item.X + dx, item.Y + dy)));
                    Assert.Same(item, session.Economy.GetItemAtCell(state, item.X + dx, item.Y + dy));
                }
            }
        }

        Assert.Equal(occupied.Count, session.Economy.GetOccupiedCellCount(state));
        Assert.Equal(48 - occupied.Count, session.Economy.GetFreeCellCount(state));
    }

    [Fact]
    public void GridPlacement_SupportsAllFourFootprintsAndValidatesBoundsAndOverlaps()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Place all four footprints at exact corners / boundaries of 6x8 grid:
        // 1x1 enamel_mug at (5, 7)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out var i11, 5, 7).Success);
        // 1x2 thermos at (5, 5) -> occupies (5,5) and (5,6)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "thermos", out var i12, 5, 5).Success);
        // 2x1 comic_book at (0, 7) -> occupies (0,7) and (1,7)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out var i21, 0, 7).Success);
        // 2x2 broken_radio at (0, 0) -> occupies (0,0),(1,0),(0,1),(1,1)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out var i22, 0, 0).Success);

        Assert.Equal((1, 1), (i11!.Width, i11.Height));
        Assert.Equal((1, 2), (i12!.Width, i12.Height));
        Assert.Equal((2, 1), (i21!.Width, i21.Height));
        Assert.Equal((2, 2), (i22!.Width, i22.Height));

        // Occupied cells = 1 + 2 + 2 + 4 = 9; item count = 4 (not cell count!)
        Assert.Equal(9, session.Economy.GetOccupiedCellCount(state));
        Assert.Equal(39, session.Economy.GetFreeCellCount(state));
        Assert.Equal(4, state.TotalOwnedItemCount);
        Assert.Equal(1, session.Economy.GetItemCount(state, "broken_radio"));

        // Verify GetItemAtCell returns the owning multi-cell instance on every covered cell
        Assert.Same(i22, session.Economy.GetItemAtCell(state, 1, 1));
        Assert.Same(i12, session.Economy.GetItemAtCell(state, 5, 6));
        Assert.Same(i21, session.Economy.GetItemAtCell(state, 1, 7));
        Assert.Null(session.Economy.GetItemAtCell(state, 2, 0));
        Assert.Null(session.Economy.GetItemAtCell(state, -1, 0));
        Assert.Null(session.Economy.GetItemAtCell(state, 6, 0));

        // Out-of-bounds checks for every footprint
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out _, -1, 0).ErrorCode);
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out _, 6, 0).ErrorCode);
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "thermos", out _, 4, 7).ErrorCode); // 1x2 overflows Y=8
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out _, 5, 0).ErrorCode); // 2x1 overflows X=6
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out _, 5, 6).ErrorCode); // 2x2 overflows X=6
        Assert.Equal(ActionErrorCode.OutOfBounds,
            session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out _, 3, 7).ErrorCode); // 2x2 overflows Y=8

        // Overlap checks (single cell & partial overlap with multi-cell footprints)
        Assert.Equal(ActionErrorCode.CellOccupied,
            session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out _, 1, 1).ErrorCode);
        Assert.Equal(ActionErrorCode.CellOccupied,
            session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out _, 1, 0).ErrorCode); // overlaps (1,0) of 2x2
        Assert.Equal(ActionErrorCode.CellOccupied,
            session.Economy.TryAddItemToWarehouse(state, data, "thermos", out _, 1, 6).ErrorCode); // overlaps (1,7) of 2x1
        Assert.Equal(ActionErrorCode.CellOccupied,
            session.Economy.TryAddItemToWarehouse(state, data, "stamp_album", out _, 4, 4).ErrorCode); // overlaps (5,5) of 1x2

        // Failed placements never mutate state
        Assert.Equal(4, state.WarehouseItems.Count);
    }

    [Fact]
    public void MoveWarehouseItem_AllowsSelfOverlapShiftForMultiCellItemsAndRejectsCollisions()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Place 2x2 at (1,1), 1x2 at (0,0), 2x1 at (3,0), and blocker 1x1 at (3,2)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out var radio, 1, 1).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "thermos", out var thermos, 0, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out var lamp, 3, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out _, 3, 2).Success);

        // Shift 2x2 radio down by 1 cell: (1,1) -> (1,2) overlaps own old cells (1,2),(2,2) -> MUST SUCCEED
        var moveRadio = session.MoveWarehouseItem(radio!.InstanceId, 1, 2);
        Assert.True(moveRadio.Success);
        Assert.Equal((1, 2), (radio.X, radio.Y));
        Assert.Null(session.Economy.GetItemAtCell(state, 1, 1));
        Assert.Null(session.Economy.GetItemAtCell(state, 2, 1));
        Assert.Same(radio, session.Economy.GetItemAtCell(state, 2, 3));

        // Shift 1x2 thermos down by 1 cell: (0,0) -> (0,1) overlaps own old (0,1) -> MUST SUCCEED
        Assert.True(session.MoveWarehouseItem(thermos!.InstanceId, 0, 1).Success);
        Assert.Null(session.Economy.GetItemAtCell(state, 0, 0));
        Assert.Same(thermos, session.Economy.GetItemAtCell(state, 0, 2));

        // Shift 2x1 comic_book right by 1 cell: (3,0) -> (4,0) overlaps own old (4,0) -> MUST SUCCEED
        Assert.True(session.MoveWarehouseItem(lamp!.InstanceId, 4, 0).Success);
        Assert.Null(session.Economy.GetItemAtCell(state, 3, 0));
        Assert.Same(lamp, session.Economy.GetItemAtCell(state, 5, 0));

        // Moving 2x2 radio onto blocker at (3,2) -> FAILS without changing position
        var collideRes = session.MoveWarehouseItem(radio.InstanceId, 2, 2);
        Assert.False(collideRes.Success);
        Assert.Equal(ActionErrorCode.CellOccupied, collideRes.ErrorCode);
        Assert.Equal((1, 2), (radio.X, radio.Y));

        // Moving out of bounds -> FAILS without changing position
        var oobRes = session.MoveWarehouseItem(radio.InstanceId, 5, 2);
        Assert.False(oobRes.Success);
        Assert.Equal(ActionErrorCode.OutOfBounds, oobRes.ErrorCode);
        Assert.Equal((1, 2), (radio.X, radio.Y));

        // Moving unknown instanceId -> ItemNotFound
        var missingRes = session.MoveWarehouseItem("item_9999", 0, 0);
        Assert.False(missingRes.Success);
        Assert.Equal(ActionErrorCode.ItemNotFound, missingRes.ErrorCode);
    }

    [Fact]
    public void FullOrFragmentedGrid_RejectsNewPlacementsCleanly()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Completely fill 6x8 grid with 48 1x1 items -> rejects any new item
        FillEntireWarehouseWith1x1(session);
        var fullRes = session.Economy.TryAddItemToWarehouse(state, data, "milk_candy", out var nonePlaced);
        Assert.False(fullRes.Success);
        Assert.Equal(ActionErrorCode.WarehouseFull, fullRes.ErrorCode);
        Assert.Null(nonePlaced);

        // Checkerboard fragmentation: leave alternating 1x1 holes (24 free cells, but NO 2-cell contiguous block!)
        state.WarehouseItems.Clear();
        for (int y = 0; y < state.WarehouseHeight; y++)
        {
            for (int x = 0; x < state.WarehouseWidth; x++)
            {
                if ((x + y) % 2 == 0)
                {
                    Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out _, x, y).Success);
                }
            }
        }
        Assert.Equal(24, session.Economy.GetFreeCellCount(state));

        // 1x2, 2x1, and 2x2 MUST fail with WarehouseFull despite 24 free cells, while 1x1 succeeds
        Assert.Equal(ActionErrorCode.WarehouseFull,
            session.Economy.TryAddItemToWarehouse(state, data, "thermos", out _).ErrorCode);
        Assert.Equal(ActionErrorCode.WarehouseFull,
            session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out _).ErrorCode);
        Assert.Equal(ActionErrorCode.WarehouseFull,
            session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out _).ErrorCode);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "tin_frog", out _).Success);
    }

    // -------------------------------------------------------------------------
    // 2. Counter 1-Item Rule & Two-Step Selling + Consistency Check
    // -------------------------------------------------------------------------

    [Fact]
    public void BuyFromCustomer_PlacesItemOnCounterAndBlocksWhenCounterOccupiedOrCashLow()
    {
        var session = CreateEmptyWarehouseSession();
        session.State.Story.RecordEventVisit("main_day1_opening", session.State.Day, completed: true);
        var thermos = session.Data.Items["thermos"]; // 1x2, buyPrice 24
        var mug = session.Data.Items["enamel_mug"];  // 1x1, buyPrice 12

        SetupVisitWithNextPending(session, new CustomerVisit
        {
            VisitId = "buy_1",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = thermos.Id
        }, totalQuota: 2);
        int cashStart = session.State.Cash;

        // 1. First buy succeeds -> item lands on COUNTER (NOT warehouse!), cash deducted, enters post-trade farewell before advancing
        var firstBuy = session.BuyFromCurrentCustomer();
        Assert.True(firstBuy.Success);
        Assert.Equal(cashStart - thermos.BuyPrice, session.State.Cash);
        Assert.Equal(thermos.BuyPrice, session.State.TodayLedger.PurchaseExpense);
        Assert.Equal(1, session.State.TodayLedger.TradesCompleted);
        Assert.Empty(session.State.WarehouseItems);
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal(thermos.Id, session.State.CounterItem!.ItemId);
        Assert.Equal((1, 2), (session.State.CounterItem.Width, session.State.CounterItem.Height));
        Assert.True(session.IsInPostTradeDialogue);
        Assert.Equal(TradeVisitOutcome.AcceptedSellToShop, session.State.CurrentVisit!.TradeOutcome);
        Assert.Equal(ActionErrorCode.InvalidVisitKind, session.BuyFromCurrentCustomer().ErrorCode);

        while (session.IsInPostTradeDialogue)
        {
            session.AdvancePostTradeDialogue();
        }
        Assert.Equal(1, session.State.TodayLedger.CustomersServed);

        // Set deterministic second visit (seller offering mug)
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buy_2",
            QueueSlot = 2,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = mug.Id
        };
        session.State.CurrentVisit.Hydrate(session.Data, session.State.Day);

        // 2. Second buy MUST fail because counter is occupied (without changing cash, counter, or visit count!)
        int cashBeforeBlocked = session.State.Cash;
        string counterIdBefore = session.State.CounterItem.InstanceId;
        var blockedBuy = session.BuyFromCurrentCustomer();
        Assert.False(blockedBuy.Success);
        Assert.Equal(ActionErrorCode.CounterOccupied, blockedBuy.ErrorCode);
        Assert.Equal(cashBeforeBlocked, session.State.Cash);
        Assert.Equal(counterIdBefore, session.State.CounterItem.InstanceId);
        Assert.Equal(1, session.State.TodayLedger.CustomersServed);

        // 3. Move counter item into warehouse: verify error paths preserve counter item, then valid move clears counter
        Assert.Equal(ActionErrorCode.OutOfBounds, session.MoveCounterToWarehouse(0, 7).ErrorCode); // 1x2 overflows Y=8
        Assert.NotNull(session.State.CounterItem);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "milk_candy", out var blocker, 2, 2).Success);
        Assert.Equal(ActionErrorCode.CellOccupied, session.MoveCounterToWarehouse(2, 1).ErrorCode); // overlaps (2,2)
        Assert.NotNull(session.State.CounterItem);
        Assert.True(session.DiscardWarehouseItem(blocker!.InstanceId).Success);

        var moveRes = session.MoveCounterToWarehouse(2, 1);
        Assert.True(moveRes.Success);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(ActionErrorCode.CounterEmpty, session.MoveCounterToWarehouse(0, 0).ErrorCode);
        var stored = Assert.Single(session.State.WarehouseItems);
        Assert.Equal((counterIdBefore, thermos.Id, 2, 1, 1, 2),
            (stored.InstanceId, stored.ItemId, stored.X, stored.Y, stored.Width, stored.Height));

        // Wrong action on sell-to-shop visit fails with InvalidVisitKind
        Assert.Equal(ActionErrorCode.InvalidVisitKind, session.SellCounterItem().ErrorCode);

        // 4. Test insufficient cash leaves counter empty and visit unchanged
        session.State.Cash = mug.BuyPrice - 1;
        var poorBuy = session.BuyFromCurrentCustomer();
        Assert.False(poorBuy.Success);
        Assert.Equal(ActionErrorCode.InsufficientCash, poorBuy.ErrorCode);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(1, session.State.TodayLedger.CustomersServed);

        // 5. Restore cash -> second buy succeeds onto counter
        session.State.Cash = mug.BuyPrice + 20;
        var secondBuy = session.BuyFromCurrentCustomer();
        Assert.True(secondBuy.Success);
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal(mug.Id, session.State.CounterItem!.ItemId);
    }

    [Fact]
    public void TwoStepSell_SpecificItem_EnforcesStrictConsistencyCheckAndMutatesOnlyOnMatch()
    {
        var session = CreateEmptyWarehouseSession();
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "enamel_mug", out var mug, 0, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "thermos", out var thermos, 2, 0).Success);

        var thermosDef = session.Data.Items["thermos"];
        SetupVisitWithNextPending(session, new CustomerVisit
        {
            VisitId = "sell_1",
            CustomerId = "npc_female_002",
            DisplayName = "刘嫂",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = thermosDef.Id,
            FixedPrice = thermosDef.SellPrice
        });

        int cashBefore = session.State.Cash;

        // Wrong action (BuyFromCurrentCustomer) on a buy-from-shop visit fails with InvalidVisitKind
        Assert.Equal(ActionErrorCode.InvalidVisitKind, session.BuyFromCurrentCustomer().ErrorCode);

        // Step A: Selling with empty counter fails without mutating cash/visit/warehouse
        Assert.Equal(CounterMatchStatus.Empty, session.CheckCounterForCurrentVisit());
        var emptySell = session.SellCounterItem();
        Assert.False(emptySell.Success);
        Assert.Equal(ActionErrorCode.CounterEmpty, emptySell.ErrorCode);
        Assert.Equal(cashBefore, session.State.Cash);
        Assert.Equal(0, session.State.TodayLedger.CustomersServed);
        Assert.Equal(GamePhase.CustomerServe, session.State.Phase);

        // Step B: Move WRONG item (enamel_mug) to counter -> mismatch check fails without mutating cash/visit/item
        Assert.True(session.MoveWarehouseToCounter(mug!.InstanceId).Success);
        Assert.Equal(CounterMatchStatus.Mismatched, session.CheckCounterForCurrentVisit());
        var wrongSell = session.SellCounterItem();
        Assert.False(wrongSell.Success);
        Assert.Equal(ActionErrorCode.CounterItemMismatch, wrongSell.ErrorCode);
        Assert.Equal(cashBefore, session.State.Cash);
        Assert.Equal(mug.InstanceId, session.State.CounterItem!.InstanceId);
        Assert.Equal(0, session.State.TodayLedger.CustomersServed);
        Assert.Equal(GamePhase.CustomerServe, session.State.Phase);

        // Moving another warehouse item with strict MoveWarehouseToCounter fails when counter is occupied
        var occupiedMove = session.MoveWarehouseToCounter(thermos!.InstanceId);
        Assert.False(occupiedMove.Success);
        Assert.Equal(ActionErrorCode.CounterOccupied, occupiedMove.ErrorCode);

        // Step C: Swap wrong item with matching thermos -> Matched -> Sell succeeds!
        var swapRes = session.SwapWarehouseAndCounter(thermos.InstanceId);
        Assert.True(swapRes.Success);
        Assert.Equal(thermos.InstanceId, session.State.CounterItem!.InstanceId);
        Assert.Single(session.State.WarehouseItems, w => w.InstanceId == mug.InstanceId);
        Assert.Equal(CounterMatchStatus.Matched, session.CheckCounterForCurrentVisit());

        var sellRes = session.SellCounterItem();
        Assert.True(sellRes.Success);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(cashBefore + thermosDef.SellPrice, session.State.Cash);
        Assert.Equal(thermosDef.SellPrice, session.State.TodayLedger.SalesIncome);
        Assert.Equal(1, session.State.TodayLedger.TradesCompleted);
        Assert.True(session.IsInPostTradeDialogue);
        Assert.Equal(TradeVisitOutcome.AcceptedBuyFromShop, session.State.CurrentVisit!.TradeOutcome);
        Assert.Equal(ActionErrorCode.InvalidVisitKind, session.SellCounterItem().ErrorCode);
        while (session.IsInPostTradeDialogue)
        {
            session.AdvancePostTradeDialogue();
        }
        Assert.Equal(1, session.State.TodayLedger.CustomersServed);
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "thermos"));
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "enamel_mug"));
    }

    [Fact]
    public void TwoStepSell_CounterDirectSell_WorksCleanly()
    {
        var session = CreateEmptyWarehouseSession();
        // Verify item bought from Customer 1 onto counter can be sold directly to Customer 2 without round-tripping
        var mugDef = session.Data.Items["enamel_mug"];
        SetupVisitWithNextPending(session,
            new CustomerVisit
            {
                VisitId = "chain_buy",
                QueueSlot = 1,
                CustomerId = "npc_child_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = mugDef.Id
            }, totalQuota: 3);
        int cashChainStart = session.State.Cash;

        Assert.True(session.AcceptCurrentTrade().Success);
        Assert.Equal(mugDef.Id, session.State.CounterItem!.ItemId);

        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "chain_sell",
            QueueSlot = 2,
            CustomerId = "npc_female_002",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = mugDef.Id
        };
        session.State.CurrentVisit.Hydrate(session.Data, session.State.Day);

        Assert.Equal(CounterMatchStatus.Matched, session.CheckCounterForCurrentVisit());
        Assert.True(session.AcceptCurrentTrade().Success);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(cashChainStart - mugDef.BuyPrice + mugDef.SellPrice, session.State.Cash);
    }

    [Fact]
    public void SwapWarehouseAndCounter_HandlesLargerCounterItemRelocationAndFullWarehouseRejection()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Place 2x2 broken_radio on counter, and 1x1 enamel_mug at corner (5,7) where a 2x2 CANNOT fit at (5,7)
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out var cornerMug, 5, 7).Success);
        state.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(state),
            ItemId = "broken_radio",
            Width = 2,
            Height = 2
        };
        string radioId = state.CounterItem.InstanceId;

        // Swap succeeds by relocating 2x2 radio to a free slot (0,0) while placing cornerMug on counter
        var swapOk = session.SwapWarehouseAndCounter(cornerMug!.InstanceId);
        Assert.True(swapOk.Success);
        Assert.Equal(cornerMug.InstanceId, state.CounterItem!.InstanceId);
        var relocatedRadio = Assert.Single(state.WarehouseItems, w => w.InstanceId == radioId);
        Assert.True(session.Economy.IsInBounds(state, relocatedRadio.X, relocatedRadio.Y, 2, 2));

        // Now fill the entire warehouse with 48 1x1 items and put 2x2 on counter -> swap MUST fail WarehouseFull atomically
        FillEntireWarehouseWith1x1(session);
        state.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(state),
            ItemId = "broken_radio",
            Width = 2,
            Height = 2
        };
        string bigCounterId = state.CounterItem.InstanceId;
        var targetMug = state.WarehouseItems[0];

        var swapFail = session.SwapWarehouseAndCounter(targetMug.InstanceId);
        Assert.False(swapFail.Success);
        Assert.Equal(ActionErrorCode.WarehouseFull, swapFail.ErrorCode);
        Assert.Equal(bigCounterId, state.CounterItem!.InstanceId);
        Assert.Equal(48, state.WarehouseItems.Count);
        Assert.Same(targetMug, session.Economy.GetItemAtCell(state, targetMug.X, targetMug.Y));
    }

    [Fact]
    public void DeclineCurrentTrade_PreservesCounterItemAndRejectsInvalidPhaseOperations()
    {
        var session = CreateEmptyWarehouseSession();
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "milk_candy", out var candy, 0, 0).Success);
        Assert.True(session.MoveWarehouseToCounter(candy!.InstanceId).Success);

        SetupSingleVisit(session, new CustomerVisit
        {
            VisitId = "pass_1",
            CustomerId = "npc_child_001",
            DisplayName = "小梅",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "comic_book",
            FixedPrice = 14
        });

        session.DeclineCurrentTrade();
        Assert.True(session.IsInPostTradeDialogue);
        Assert.Equal(TradeVisitOutcome.DeclinedSellToShop, session.State.CurrentVisit!.TradeOutcome);
        while (session.IsInPostTradeDialogue)
        {
            session.AdvancePostTradeDialogue();
        }
        Assert.True(session.IsAwaitingCloseShop);
        session.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal(candy.InstanceId, session.State.CounterItem!.InstanceId);

        // Inventory / counter / trash operations are rejected during ClosingSettlement
        Assert.Equal(ActionErrorCode.InvalidPhase, session.MoveCounterToWarehouse(0, 0).ErrorCode);
        Assert.Equal(ActionErrorCode.InvalidPhase, session.DiscardCounterItem().ErrorCode);
        Assert.Equal(ActionErrorCode.InvalidPhase, session.TryStoreCounterItemInWarehouse().ErrorCode);
        Assert.Equal(CounterMatchStatus.NotSellingVisit, session.CheckCounterForCurrentVisit());
    }

    // -------------------------------------------------------------------------
    // 3. Trash / Destroy Functionality
    // -------------------------------------------------------------------------

    [Fact]
    public void DiscardItems_FromWarehouseAndCounter_FreesExactCellsForAllFourSizes()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Place one of each size: 1x1, 1x2, 2x1, 2x2
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out var i11, 0, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "thermos", out var i12, 1, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "comic_book", out var i21, 2, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "broken_radio", out var i22, 4, 0).Success);
        Assert.Equal(9, session.Economy.GetOccupiedCellCount(state));

        // Discard 2x2 -> frees all 4 cells (4,0),(5,0),(4,1),(5,1)
        Assert.True(session.DiscardWarehouseItem(i22!.InstanceId).Success);
        Assert.Equal(5, session.Economy.GetOccupiedCellCount(state));
        Assert.Equal(0, session.Economy.GetItemCount(state, "broken_radio"));
        for (int dy = 0; dy < 2; dy++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                Assert.Null(session.Economy.GetItemAtCell(state, 4 + dx, dy));
                Assert.True(session.Economy.CanPlaceInWarehouse(state, 1, 1, 4 + dx, dy));
            }
        }
        // Can immediately place another 2x2 in those exact cells
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "stamp_album", out var replacement22, 4, 0).Success);
        Assert.True(session.DiscardWarehouseItem(replacement22!.InstanceId).Success);

        // Discard 1x2 -> frees (1,0) and (1,1)
        Assert.True(session.DiscardWarehouseItem(i12!.InstanceId).Success);
        Assert.Null(session.Economy.GetItemAtCell(state, 1, 0));
        Assert.Null(session.Economy.GetItemAtCell(state, 1, 1));

        // Discard 2x1 -> frees (2,0) and (3,0)
        Assert.True(session.DiscardWarehouseItem(i21!.InstanceId).Success);
        Assert.Null(session.Economy.GetItemAtCell(state, 2, 0));
        Assert.Null(session.Economy.GetItemAtCell(state, 3, 0));

        // Move remaining 1x1 to counter, then discard from counter
        Assert.True(session.MoveWarehouseToCounter(i11!.InstanceId).Success);
        Assert.NotNull(state.CounterItem);
        Assert.True(session.DiscardCounterItem().Success);
        Assert.Null(state.CounterItem);
        Assert.Equal(0, state.TotalOwnedItemCount);
        Assert.Equal(0, session.Economy.GetOccupiedCellCount(state));

        // Discarding again fails gracefully
        Assert.Equal(ActionErrorCode.CounterEmpty, session.DiscardCounterItem().ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotFound, session.DiscardWarehouseItem("missing_id").ErrorCode);
    }

    [Fact]
    public void DiscardWarehouseItem_AutoDrainsPendingDeliveryWhenMatchingSpaceOpens()
    {
        var session = CreateEmptyWarehouseSession();
        FillEntireWarehouseWith1x1(session, "enamel_mug");
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };

        // Add a 2x1 item via fallback -> goes to PendingDeliveryItemIds
        var loc = session.Economy.AddItemWithFallback(session.State, session.Data, "cloth_shoes", allowPendingOverflow: true);
        Assert.Equal(ItemPlacementLocation.PendingDelivery, loc);
        Assert.Single(session.State.PendingDeliveryItemIds);

        // Discard ONE 1x1 cell at (0,0) -> still cannot fit 2x1 cloth_shoes, stays pending
        var cell00 = session.Economy.GetItemAtCell(session.State, 0, 0)!;
        Assert.True(session.DiscardWarehouseItem(cell00.InstanceId).Success);
        Assert.Single(session.State.PendingDeliveryItemIds);

        // Discard adjacent (1,0) -> now (0,0)-(1,0) fits 2x1 cloth_shoes -> auto-drained!
        var cell10 = session.Economy.GetItemAtCell(session.State, 1, 0)!;
        Assert.True(session.DiscardWarehouseItem(cell10.InstanceId).Success);
        Assert.Empty(session.State.PendingDeliveryItemIds);
        var shoes = Assert.Single(session.State.WarehouseItems, w => w.ItemId == "cloth_shoes");
        Assert.Equal((0, 0, 2, 1), (shoes.X, shoes.Y, shoes.Width, shoes.Height));
    }

    // -------------------------------------------------------------------------
    // 4. Customer System Statistical Tests (50/50 Buy/Sell & In-Stock Preference)
    // -------------------------------------------------------------------------

    [Fact]
    public void NormalNpcVisits_StatisticalBuySellRatioIsBalanced5050()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var economy = new EconomySystem();
        var scheduler = new CustomerScheduler(economy);

        int buyCount = 0;
        int sellCount = 0;

        static List<CustomerVisit> DrawFullDay(CustomerScheduler sched, GameState st, GameDataRepository data)
        {
            int quota = data.Config.GetQuotaForDay(st.Day);
            st.DayQuota = quota;
            st.TodayLedger = new DailyLedger { Day = st.Day };
            st.ResetDailyVisitorTracking();
            var visits = new List<CustomerVisit>(quota);
            for (int i = 0; i < quota; i++)
            {
                var v = sched.PickNextVisitor(st, data);
                if (v is null) break;
                visits.Add(v);
                st.TodayLedger.CustomersServed++;
            }
            return visits;
        }

        // Sample across 600 independent days (each has 4-6 normal NPC slots -> ~3000 normal visits)
        for (int trial = 0; trial < 600; trial++)
        {
            var state = new GameState
            {
                Day = 15, // Quota = 7, gives high normal NPC density per day
                Cash = 200,
                RngSeed = 10000 + trial * 37,
                RngStep = 0
            };
            // Mark story flags completed so daily visitors are mostly normal NPCs
            state.Story.SetFlag("sq1_completed", 1);
            state.Story.SetFlag("sq1_stage_7", 1);
            state.Story.SetFlag("sq2_stage_4", 1);
            state.Story.SetFlag("sq2_completed", 1);
            state.Story.SetFlag("sq3_simin_met", 1);
            economy.TryAddItemToWarehouse(state, repo, "enamel_mug", out _);
            economy.TryAddItemToWarehouse(state, repo, "thermos", out _);
            economy.TryAddItemToWarehouse(state, repo, "flashlight", out _);

            var queue = DrawFullDay(scheduler, state, repo);
            foreach (var visit in queue)
            {
                if (visit.Kind == VisitKind.TradeBuyFromShop) buyCount++;
                else if (visit.Kind == VisitKind.TradeSellToShop) sellCount++;
            }
        }

        int total = buyCount + sellCount;
        double buyRatio = (double)buyCount / total;
        _output.WriteLine($"Normal NPC Buy/Sell stats: buy={buyCount}, sell={sellCount}, total={total}, buyRatio={buyRatio:P2}");

        Assert.True(total >= 2000, $"Expected large statistical sample >= 2000, got {total}.");
        Assert.InRange(buyRatio, 0.45, 0.55);
    }

    [Fact]
    public void NormalNpcBuyVisits_StronglyPreferItemsInStockInWarehouseAndOnCounter()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var economy = new EconomySystem();
        var scheduler = new CustomerScheduler(economy);

        static List<CustomerVisit> DrawFullDay(CustomerScheduler sched, GameState st, GameDataRepository data)
        {
            int quota = data.Config.GetQuotaForDay(st.Day);
            st.DayQuota = quota;
            st.TodayLedger = new DailyLedger { Day = st.Day };
            st.ResetDailyVisitorTracking();
            var visits = new List<CustomerVisit>(quota);
            for (int i = 0; i < quota; i++)
            {
                var v = sched.PickNextVisitor(st, data);
                if (v is null) break;
                visits.Add(v);
                st.TodayLedger.CustomersServed++;
            }
            return visits;
        }

        // Case 1: Only 2 specific non-collectible items in warehouse (out of 14 tradable items -> ~14.3% uniform baseline)
        string[] stockedIds = ["enamel_mug", "thermos"];
        int warehouseInStockPicks = 0;
        int warehouseTotalBuys = 0;

        for (int trial = 0; trial < 400; trial++)
        {
            var state = new GameState
            {
                Day = 15,
                Cash = 200,
                RngSeed = 50000 + trial * 19,
                RngStep = 0
            };
            state.Story.SetFlag("sq1_completed", 1);
            state.Story.SetFlag("sq1_stage_7", 1);
            state.Story.SetFlag("sq2_stage_4", 1);
            state.Story.SetFlag("sq2_completed", 1);
            state.Story.SetFlag("sq3_simin_met", 1);

            for (int k = 0; k < 4; k++)
            {
                economy.TryAddItemToWarehouse(state, repo, "enamel_mug", out _);
                economy.TryAddItemToWarehouse(state, repo, "thermos", out _);
            }

            var queue = DrawFullDay(scheduler, state, repo);
            foreach (var visit in queue.Where(v => v.Kind == VisitKind.TradeBuyFromShop && v.RequestItemId is not null))
            {
                warehouseTotalBuys++;
                if (stockedIds.Contains(visit.RequestItemId, StringComparer.Ordinal))
                {
                    warehouseInStockPicks++;
                }
            }
        }

        double warehouseInStockRate = (double)warehouseInStockPicks / warehouseTotalBuys;
        _output.WriteLine($"Warehouse in-stock preference (2/14 items): {warehouseInStockPicks}/{warehouseTotalBuys} = {warehouseInStockRate:P2}");
        Assert.True(warehouseTotalBuys >= 800);
        // Uniform baseline is ~2/14 (14.3%); with 20x in-stock weight, rate should easily exceed 70%
        Assert.True(warehouseInStockRate >= 0.70,
            $"Expected normal NPC buyers to strongly prefer in-stock items (>= 70%), got {warehouseInStockRate:P2}.");

        // Case 2: Warehouse EMPTY, single item ONLY on Counter -> first buy visit must strongly prefer that counter item!
        int counterItemPicks = 0;
        int firstBuyTotal = 0;

        for (int trial = 0; trial < 400; trial++)
        {
            var state = new GameState
            {
                Day = 15,
                Cash = 200,
                RngSeed = 90000 + trial * 23,
                RngStep = 0,
                CounterItem = new CounterItem
                {
                    InstanceId = "item_1",
                    ItemId = "flashlight",
                    Width = 2,
                    Height = 1
                }
            };
            state.Story.SetFlag("sq1_completed", 1);
            state.Story.SetFlag("sq1_stage_7", 1);
            state.Story.SetFlag("sq2_stage_4", 1);
            state.Story.SetFlag("sq2_completed", 1);
            state.Story.SetFlag("sq3_simin_met", 1);

            var queue = DrawFullDay(scheduler, state, repo);
            var firstBuy = queue.FirstOrDefault(v => v.Kind == VisitKind.TradeBuyFromShop);
            if (firstBuy is not null)
            {
                firstBuyTotal++;
                if (firstBuy.RequestItemId == "flashlight")
                {
                    counterItemPicks++;
                }
            }
        }

        double counterRate = (double)counterItemPicks / firstBuyTotal;
        _output.WriteLine($"Counter-only stock preference (1/14 items): {counterItemPicks}/{firstBuyTotal} = {counterRate:P2}");
        Assert.True(firstBuyTotal >= 350);
        // Uniform baseline is ~1/14 (~7.1%); with 20x weight, single counter item should exceed 50%
        Assert.True(counterRate >= 0.50,
            $"Expected counter-only stock to be strongly preferred (>= 50%), got {counterRate:P2}.");

        // Case 3: Completely empty stock (warehouse + counter empty) still generates valid buy visits safely
        var emptyState = new GameState { Day = 15, Cash = 200, RngSeed = 4242 };
        emptyState.Story.SetFlag("sq1_completed", 1);
        emptyState.Story.SetFlag("sq1_stage_7", 1);
        emptyState.Story.SetFlag("sq2_stage_4", 1);
        emptyState.Story.SetFlag("sq2_completed", 1);
        emptyState.Story.SetFlag("sq3_simin_met", 1);
        var emptyQueue = DrawFullDay(scheduler, emptyState, repo);
        var emptyBuys = emptyQueue.Where(v => v.Kind == VisitKind.TradeBuyFromShop).ToList();
        Assert.All(emptyBuys, v =>
        {
            Assert.False(string.IsNullOrWhiteSpace(v.RequestItemId));
            Assert.True(repo.Items.ContainsKey(v.RequestItemId!));
            Assert.False(repo.Items[v.RequestItemId!].IsMemorial);
        });
    }

    // -------------------------------------------------------------------------
    // 5. Commissions & Narrative Edge Cases under Finite Grid + Counter
    // -------------------------------------------------------------------------

    [Fact]
    public void Commission_ConsumesFromCounterAndHandlesFullWarehouseGracefullyWithoutLoss()
    {
        var session = CreateEmptyWarehouseSession();
        // Put broken_radio in warehouse and radio_parts ON COUNTER -> StartCommission consumes both!
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, session.Data, "broken_radio", out _, 0, 0).Success);
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "radio_parts",
            Width = 1,
            Height = 1
        };

        var startRes = session.StartCommission("comm_fix_radio");
        Assert.True(startRes.Success);
        Assert.Empty(session.State.WarehouseItems);
        Assert.Null(session.State.CounterItem);
        var activeComm = Assert.Single(session.State.ActiveCommissions);

        // Now fill the warehouse completely AND occupy counter, then jump to due day
        FillEntireWarehouseWith1x1(session, "enamel_mug");
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        session.State.Day = activeComm.DueDay;

        // Claiming fails with WarehouseFull and MUST NOT mark commission claimed or lose the radio!
        var blockedClaim = session.ClaimCommission(activeComm.InstanceId);
        Assert.False(blockedClaim.Success);
        Assert.Equal(ActionErrorCode.WarehouseFull, blockedClaim.ErrorCode);
        Assert.False(activeComm.Claimed);
        Assert.Single(session.GetReadyToClaimCommissions());
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "working_radio"));

        // Case A: Discard counter item (warehouse still full!) -> claim falls back to COUNTER!
        Assert.True(session.DiscardCounterItem().Success);
        var counterClaim = session.ClaimCommission(activeComm.InstanceId);
        Assert.True(counterClaim.Success);
        Assert.True(activeComm.Claimed);
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal("working_radio", session.State.CounterItem!.ItemId);
        Assert.Equal((2, 2), (session.State.CounterItem.Width, session.State.CounterItem.Height));
        Assert.True(session.State.Story.HasFlag("crafted_working_radio"));
        Assert.Empty(session.GetReadyToClaimCommissions());

        // Case B: Verify full-warehouse claim succeeds into warehouse once 2x1 cells are freed
        var session2 = CreateEmptyWarehouseSession();
        Assert.True(session2.Economy.TryAddItemToWarehouse(session2.State, session2.Data, "cloth_bundle", out _, 0, 0).Success);
        Assert.True(session2.StartCommission("comm_cloth_shoes").Success);
        var comm2 = Assert.Single(session2.State.ActiveCommissions);
        FillEntireWarehouseWith1x1(session2, "enamel_mug");
        session2.State.CounterItem = new CounterItem
        {
            InstanceId = session2.Economy.NextInstanceId(session2.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        session2.State.Day = comm2.DueDay;

        Assert.Equal(ActionErrorCode.WarehouseFull, session2.ClaimCommission(comm2.InstanceId).ErrorCode);

        // Free two adjacent cells (0,0) and (1,0) -> cloth_shoes (2x1) now claims directly into warehouse!
        Assert.True(session2.DiscardWarehouseItem(session2.Economy.GetItemAtCell(session2.State, 0, 0)!.InstanceId).Success);
        Assert.True(session2.DiscardWarehouseItem(session2.Economy.GetItemAtCell(session2.State, 1, 0)!.InstanceId).Success);

        var warehouseClaim = session2.ClaimCommission(comm2.InstanceId);
        Assert.True(warehouseClaim.Success);
        Assert.True(comm2.Claimed);
        var shoes = Assert.Single(session2.State.WarehouseItems, w => w.ItemId == "cloth_shoes");
        Assert.Equal((0, 0, 2, 1), (shoes.X, shoes.Y, shoes.Width, shoes.Height));
    }

    [Fact]
    public void Narrative_DuZiyinLiquorDelivery_WorksWhenBaijiuIsOnCounterOrInWarehouse()
    {
        // 1. Baijiu sitting ONLY on the counter -> delivery choice is available and consumes counter item
        var sessionCounter = CreateEmptyWarehouseSession();
        sessionCounter.State.CounterItem = new CounterItem
        {
            InstanceId = sessionCounter.Economy.NextInstanceId(sessionCounter.State),
            ItemId = "baijiu",
            Width = 1,
            Height = 2
        };
        int cashBeforeCounter = sessionCounter.State.Cash;
        var notes1 = new List<SessionNotification>();
        var dlg1 = sessionCounter.Narrative.StartDialogue("sq2_du_day1", sessionCounter.State, sessionCounter.Data, notes1);
        Assert.NotNull(dlg1);
        Assert.True(dlg1!.Choices[0].IsAvailable);

        sessionCounter.Narrative.SelectChoice(dlg1, 0, sessionCounter.State, sessionCounter.Data, notes1);
        Assert.Null(sessionCounter.State.CounterItem);
        Assert.Equal(0, sessionCounter.Economy.GetItemCount(sessionCounter.State, "baijiu"));
        Assert.Equal(cashBeforeCounter + 22, sessionCounter.State.Cash);
        Assert.True(sessionCounter.State.Story.HasFlag("sq2_stage_1"));

        // 2. Baijiu sitting in warehouse -> delivery choice removes 1x2 warehouse item and frees both cells
        var sessionWh = CreateEmptyWarehouseSession();
        Assert.True(sessionWh.Economy.TryAddItemToWarehouse(sessionWh.State, sessionWh.Data, "baijiu", out _, 2, 2).Success);
        var notes2 = new List<SessionNotification>();
        var dlg2 = sessionWh.Narrative.StartDialogue("sq2_du_day1", sessionWh.State, sessionWh.Data, notes2);
        Assert.NotNull(dlg2);
        Assert.True(dlg2!.Choices[0].IsAvailable);

        sessionWh.Narrative.SelectChoice(dlg2, 0, sessionWh.State, sessionWh.Data, notes2);
        Assert.Empty(sessionWh.State.WarehouseItems);
        Assert.Equal(0, sessionWh.Economy.GetOccupiedCellCount(sessionWh.State));
        Assert.True(sessionWh.State.Story.HasFlag("sq2_stage_1"));
    }

    [Fact]
    public void NarrativeAndMail_GiveItemMemorialAndStealEvents_NeverLoseItemsWhenFull()
    {
        var session = CreateEmptyWarehouseSession();
        FillEntireWarehouseWith1x1(session, "enamel_mug");

        // 1. GivePlayerItem when warehouse full + counter empty -> falls back to counter
        session.Data.Dialogues["test_give_counter_fallback"] = new DialogueGraphDef
        {
            Id = "test_give_counter_fallback",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Speaker = "爷爷",
                    Text = "留了包电子零件。",
                    OnEnterActions = new List<DialogueActionDef>
                    {
                        new DialogueActionDef { Type = DialogueActionType.GivePlayerItem, Target = "radio_parts", Amount = 1 }
                    }
                }
            }
        };
        var notes = new List<SessionNotification>();
        session.Narrative.StartDialogue("test_give_counter_fallback", session.State, session.Data, notes);
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal("radio_parts", session.State.CounterItem!.ItemId);

        // 2. Synthetic GivePlayerItem when BOTH warehouse AND counter are full -> overflows to PendingDeliveryItemIds (never lost!)
        session.Data.Dialogues["test_give_overflow"] = new DialogueGraphDef
        {
            Id = "test_give_overflow",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["start"] = new DialogueNodeDef
                {
                    Id = "start",
                    Speaker = "街坊",
                    Text = "送你一台手电筒。",
                    OnEnterActions = new List<DialogueActionDef>
                    {
                        new DialogueActionDef { Type = DialogueActionType.GivePlayerItem, Target = "flashlight", Amount = 1 }
                    }
                }
            }
        };
        session.Narrative.StartDialogue("test_give_overflow", session.State, session.Data, notes);
        Assert.Contains("flashlight", session.State.PendingDeliveryItemIds);
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "flashlight"));

        // 3. Ji Shu's Son memorial dialogue adds snow globe memorial cleanly even when warehouse & counter are full
        var memDlg = session.Narrative.StartDialogue("sq1_day6", session.State, session.Data, notes);
        Assert.NotNull(memDlg);
        int guard = 0;
        while (memDlg is not null && guard++ < 15)
        {
            if (memDlg.Choices.Count > 0)
            {
                if (!session.Narrative.SelectChoice(memDlg, 0, session.State, session.Data, notes)) break;
            }
            else
            {
                if (!session.Narrative.Advance(memDlg, session.State, session.Data, notes)) break;
            }
        }
        Assert.Contains("memorial_snow_globe", session.State.MemorialIds);
        Assert.True(session.State.Story.HasFlag("sq1_completed"));

        // 4. Simin's missing-stock branch can finish without moving inventory.
        var siminDlg = session.Narrative.StartDialogue("sq3_simin_money", session.State, session.Data, notes);
        Assert.NotNull(siminDlg);
        Assert.True(session.Narrative.Advance(siminDlg!, session.State, session.Data, notes));
        Assert.True(session.Narrative.Advance(siminDlg, session.State, session.Data, notes));
        Assert.False(siminDlg.Choices[0].IsAvailable);
        Assert.True(session.Narrative.SelectChoice(siminDlg, 1, session.State, session.Data, notes));
        Assert.True(session.Narrative.Advance(siminDlg, session.State, session.Data, notes));
        Assert.True(session.State.Story.HasFlag("sq3_simin_ended"));
    }

    // -------------------------------------------------------------------------
    // 6. Dedicated Separate Storage for Non-Sellable Keepsake / Memorial Items
    // -------------------------------------------------------------------------

    [Fact]
    public void MemorialVault_ReceivingKeepsakesSucceedsWhenWarehouseFullAndCounterOccupied_UsesZeroGridCells()
    {
        var session = CreateEmptyWarehouseSession();
        var data = session.Data;

        // Verify IsNonSellableKeepsake predicate cleanly separates keepsakes from all tradable items
        foreach (var item in data.Items.Values)
        {
            bool expectedKeepsake = item.Id is "memorial_snow_globe" or "simin_essay";
            Assert.Equal(expectedKeepsake, item.IsNonSellableKeepsake);
            Assert.Equal(expectedKeepsake, session.Economy.IsMemorialStorageItem(item));
        }

        // Register a custom non-sellable keepsake (IsMemorial=false, SellPrice=0, BuyPrice=0) to verify general predicate
        data.Items["old_family_photo"] = new ItemDef
        {
            Id = "old_family_photo",
            Name = "泛黄全家福",
            Category = ItemCategory.Misc,
            BuyPrice = 0,
            SellPrice = 0,
            GridWidth = 2,
            GridHeight = 2,
            IsMemorial = false
        };
        Assert.True(data.Items["old_family_photo"].IsNonSellableKeepsake);

        // Fill the 6x8 warehouse to 100% (48/48 cells) AND occupy CounterItem
        FillEntireWarehouseWith1x1(session, "enamel_mug");
        session.State.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(session.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        string originalCounterId = session.State.CounterItem.InstanceId;
        int stockCountBefore = session.State.TotalOwnedItemCount;
        int sellValueBefore = session.Economy.GetInventorySellValue(session.State, data);

        // Path A: GameSession.AddMemorialItem
        var addGlobe = session.AddMemorialItem("memorial_snow_globe");
        Assert.True(addGlobe.Success);

        // Path B: EconomySystem.AddItemWithFallback
        var essayLoc = session.Economy.AddItemWithFallback(session.State, data, "simin_essay", allowPendingOverflow: true);
        Assert.Equal(ItemPlacementLocation.MemorialVault, essayLoc);

        // Path C: Dialogue GivePlayerItem containing a non-sellable keepsake (IsMemorial=false, SellPrice=0)
        session.Story.ExecuteActions(
            new[] { new DialogueActionDef { Type = DialogueActionType.GivePlayerItem, Target = "old_family_photo", Amount = 1 } },
            session.State,
            data,
            new List<SessionNotification>());

        // Path D: Commission output producing a non-sellable keepsake (even when warehouse 100% full + counter occupied!)
        data.Items["framed_letter"] = new ItemDef
        {
            Id = "framed_letter",
            Name = "装裱旧信",
            Category = ItemCategory.Memorial,
            BuyPrice = 0,
            SellPrice = 0,
            GridWidth = 2,
            GridHeight = 1,
            IsMemorial = true
        };
        data.Commissions["comm_frame_letter"] = new CommissionRecipeDef
        {
            Id = "comm_frame_letter",
            Title = "装裱老信件",
            CraftsmanName = "裱画铺",
            Inputs = new List<ItemStack>(),
            Fee = 0,
            LeadDays = 1,
            OutputItemId = "framed_letter",
            OutputQuantity = 1,
            UnlockedByDefault = true
        };
        session.State.Story.Unlock("comm_frame_letter");
        Assert.True(session.StartCommission("comm_frame_letter").Success);
        var memComm = Assert.Single(session.State.ActiveCommissions);
        session.State.Day = memComm.DueDay;
        var claimRes = session.ClaimCommission(memComm.InstanceId);
        Assert.True(claimRes.Success);
        Assert.True(memComm.Claimed);

        // Strict invariants: all 4 keepsakes stored in MemorialItems, 0 warehouse cells consumed, Counter untouched, Pending empty
        Assert.Equal(4, session.GetMemorialItems().Count);
        Assert.Equal(4, session.GetMemorialItemDefs().Count);
        Assert.True(session.Economy.HasMemorial(session.State, "memorial_snow_globe"));
        Assert.True(session.Economy.HasMemorial(session.State, "simin_essay"));
        Assert.True(session.Economy.HasMemorial(session.State, "old_family_photo"));
        Assert.True(session.Economy.HasMemorial(session.State, "framed_letter"));
        Assert.Equal(4, session.Economy.GetMemorialCount(session.State));

        Assert.Equal(48, session.State.WarehouseItems.Count);
        Assert.Equal(48, session.Economy.GetOccupiedCellCount(session.State));
        Assert.DoesNotContain(session.State.WarehouseItems, w => session.Economy.IsMemorialStorageItem(data, w.ItemId));
        Assert.NotNull(session.State.CounterItem);
        Assert.Equal(originalCounterId, session.State.CounterItem!.InstanceId);
        Assert.Equal("milk_candy", session.State.CounterItem.ItemId);
        Assert.Empty(session.State.PendingDeliveryItemIds);
        Assert.Equal(stockCountBefore, session.State.TotalOwnedItemCount);
        Assert.Equal(sellValueBefore, session.Economy.GetInventorySellValue(session.State, data));
        Assert.DoesNotContain(session.Economy.GetAllSellableStock(session.State, data), i => i.IsNonSellableKeepsake);
        Assert.False(session.Economy.GetStockCountsByItemId(session.State).ContainsKey("memorial_snow_globe"));

        // Path E: startingInventory containing a memorial routes directly to MemorialItems on StartNewGame
        var startRepo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        startRepo.Config.StartingInventory["memorial_snow_globe"] = 1;
        var startSession = new GameSession(startRepo);
        startSession.StartNewGame(1995);
        Assert.True(startSession.Economy.HasMemorial(startSession.State, "memorial_snow_globe"));
        Assert.DoesNotContain(startSession.State.WarehouseItems, w => w.ItemId == "memorial_snow_globe");
        Assert.Null(startSession.State.CounterItem);
    }

    [Fact]
    public void MemorialVault_DirectPlacementIntoWarehouseOrCounterIsRejected()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;

        // Warehouse is completely empty, yet placing a memorial into grid MUST be rejected
        Assert.False(session.Economy.CanPlaceItemInWarehouse(state, data, "memorial_snow_globe", 0, 0));
        Assert.False(session.Economy.TryFindFreeSlotForItem(state, data, "memorial_snow_globe", out _, out _));

        var addWhRes = session.Economy.TryAddItemToWarehouse(state, data, "memorial_snow_globe", out var placed, 0, 0);
        Assert.False(addWhRes.Success);
        Assert.Equal(ActionErrorCode.ItemNotTradable, addWhRes.ErrorCode);
        Assert.Null(placed);
        Assert.Empty(state.WarehouseItems);

        // Buying a memorial onto the counter MUST be rejected
        var buyRes = session.Economy.BuyFromCustomer(state, data, "memorial_snow_globe");
        Assert.False(buyRes.Success);
        Assert.Equal(ActionErrorCode.ItemNotTradable, buyRes.ErrorCode);
        Assert.Null(state.CounterItem);

        // Adding a normal tradable item into the memorial vault via GameSession MUST be rejected
        var badMemRes = session.AddMemorialItem("enamel_mug");
        Assert.False(badMemRes.Success);
        Assert.Equal(ActionErrorCode.ItemNotTradable, badMemRes.ErrorCode);
        Assert.Empty(state.MemorialItems);

        // Defensive checks: even if a memorial were forcibly injected into WarehouseItems or CounterItem,
        // moving between warehouse & counter and selling MUST reject with ItemNotTradable
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = "corrupt_wh",
            ItemId = "memorial_snow_globe",
            X = 0,
            Y = 0,
            Width = 1,
            Height = 1
        });
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.MoveWarehouseToCounter("corrupt_wh").ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.SwapWarehouseAndCounter("corrupt_wh").ErrorCode);
        Assert.Null(state.CounterItem);

        state.WarehouseItems.Clear();
        Assert.True(session.Economy.TryAddItemToWarehouse(state, data, "enamel_mug", out var mug, 0, 0).Success);
        state.CounterItem = new CounterItem
        {
            InstanceId = "corrupt_cnt",
            ItemId = "simin_essay",
            Width = 1,
            Height = 1
        };
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.MoveCounterToWarehouse(1, 0).ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.TryStoreCounterItemInWarehouse().ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.SwapWarehouseAndCounter(mug!.InstanceId).ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.Economy.SellCounterItem(state, data).ErrorCode);
    }

    [Fact]
    public void MemorialVault_NarrativeGiveHasTakeAndSideQuest1WorkCleanly()
    {
        var session = CreateEmptyWarehouseSession();
        var state = session.State;
        var data = session.Data;
        var notes = new List<SessionNotification>();

        // Fill warehouse 48/48 and occupy CounterItem before running SideQuest 1 and narrative actions
        FillEntireWarehouseWith1x1(session, "enamel_mug");
        state.CounterItem = new CounterItem
        {
            InstanceId = session.Economy.NextInstanceId(state),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };

        // 1. Run SideQuest 1 (sq1_day6) -> awards snow globe memorial into separate vault
        var sq1 = session.Narrative.StartDialogue("sq1_day6", state, data, notes);
        Assert.NotNull(sq1);
        int guard = 0;
        while (sq1 is not null && guard++ < 15)
        {
            if (sq1.Choices.Count > 0)
            {
                if (!session.Narrative.SelectChoice(sq1, 0, state, data, notes)) break;
            }
            else
            {
                if (!session.Narrative.Advance(sq1, state, data, notes)) break;
            }
        }

        Assert.True(state.Story.HasFlag("sq1_completed"));
        Assert.Single(state.MemorialItems);
        Assert.True(session.Economy.HasMemorial(state, "memorial_snow_globe"));
        Assert.Equal(48, session.Economy.GetOccupiedCellCount(state));
        Assert.Equal("milk_candy", state.CounterItem!.ItemId);
        Assert.Empty(state.PendingDeliveryItemIds);

        // 2. Narrative GivePlayerItem for a non-sellable keepsake routes directly to MemorialVault (0 warehouse cells, 0 pending)
        data.Items["keepsake_badge"] = new ItemDef
        {
            Id = "keepsake_badge",
            Name = "旧厂徽章",
            Category = ItemCategory.Memorial,
            BuyPrice = 0,
            SellPrice = 0,
            GridWidth = 1,
            GridHeight = 1,
            IsMemorial = true
        };
        data.Dialogues["test_memorial_narrative"] = new DialogueGraphDef
        {
            Id = "test_memorial_narrative",
            EntryNodeId = "give",
            Nodes = new Dictionary<string, DialogueNodeDef>
            {
                ["give"] = new DialogueNodeDef
                {
                    Id = "give",
                    Speaker = "街坊",
                    Text = "送你一枚旧徽章。",
                    OnEnterActions = new List<DialogueActionDef>
                    {
                        new DialogueActionDef { Type = DialogueActionType.GivePlayerItem, Target = "keepsake_badge", Amount = 1 }
                    },
                    NextNodeId = "check"
                },
                ["check"] = new DialogueNodeDef
                {
                    Id = "check",
                    Speaker = "街坊",
                    Text = "能把徽章借我看一眼吗？",
                    Choices = new List<DialogueChoiceDef>
                    {
                        new DialogueChoiceDef
                        {
                            Text = "取出旧厂徽章",
                            RequireItemId = "keepsake_badge",
                            Actions = new List<DialogueActionDef>
                            {
                                new DialogueActionDef { Type = DialogueActionType.TakePlayerItem, Target = "keepsake_badge", Amount = 1 },
                                new DialogueActionDef { Type = DialogueActionType.SetFlag, Target = "badge_handed_over", Amount = 1 }
                            }
                        }
                    }
                }
            }
        };

        var dlg = session.Narrative.StartDialogue("test_memorial_narrative", state, data, notes);
        Assert.NotNull(dlg);
        Assert.True(session.Economy.HasMemorial(state, "keepsake_badge"));
        Assert.Equal(1, session.Economy.GetItemCount(state, "keepsake_badge", includeMemorials: true));
        Assert.Equal(0, session.Economy.GetItemCount(state, "keepsake_badge", includeMemorials: false));
        Assert.Empty(state.PendingDeliveryItemIds);

        // Advance to choice node -> RequireItemId sees keepsake in MemorialVault -> TakePlayerItem removes it cleanly
        Assert.True(session.Narrative.Advance(dlg!, state, data, notes));
        Assert.Single(dlg.Choices);
        Assert.True(dlg.Choices[0].IsAvailable);

        session.Narrative.SelectChoice(dlg, 0, state, data, notes);
        Assert.True(state.Story.HasFlag("badge_handed_over"));
        Assert.False(session.Economy.HasMemorial(state, "keepsake_badge"));
        Assert.Equal(0, session.Economy.GetItemCount(state, "keepsake_badge"));
        Assert.Single(state.MemorialItems); // Original snow globe memorial untouched
        Assert.Equal(48, session.State.WarehouseItems.Count);
        Assert.Equal("milk_candy", state.CounterItem!.ItemId);
    }
}
