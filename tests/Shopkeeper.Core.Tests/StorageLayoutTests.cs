using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class StorageLayoutTests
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

    [Fact]
    public void RealItemsJson_LoadsExpectedContinuousGridFootprints_AndIgnoresStorageAliasOnSerialize()
    {
        var repo = LoadRepo();

        Assert.Equal(6, repo.Config.WarehouseWidth);
        Assert.Equal(5, repo.Config.WarehouseHeight);
        Assert.Equal(1, repo.Config.StartingInventory["radio_parts"]);

        Assert.Equal((2, 1), (repo.Items["comic_book"].GridWidth, repo.Items["comic_book"].GridHeight));
        Assert.Equal((2, 1), (repo.Items["comic_book"].StorageWidth, repo.Items["comic_book"].StorageHeight));
        Assert.Equal((1, 2), (repo.Items["flashlight"].GridWidth, repo.Items["flashlight"].GridHeight));
        Assert.Equal((1, 2), (repo.Items["flashlight"].StorageWidth, repo.Items["flashlight"].StorageHeight));
        Assert.Equal((1, 2), (repo.Items["thermos"].GridWidth, repo.Items["thermos"].GridHeight));
        Assert.Equal((2, 2), (repo.Items["broken_radio"].GridWidth, repo.Items["broken_radio"].GridHeight));
        Assert.Equal((2, 2), (repo.Items["working_radio"].GridWidth, repo.Items["working_radio"].GridHeight));
        Assert.Equal((2, 1), (repo.Items["cloth_shoes"].GridWidth, repo.Items["cloth_shoes"].GridHeight));

        var serialized = JsonSerializer.Serialize(repo.Items["comic_book"]);
        using var doc = JsonDocument.Parse(serialized);
        Assert.False(doc.RootElement.TryGetProperty("StorageWidth", out _));
        Assert.False(doc.RootElement.TryGetProperty("StorageHeight", out _));
    }

    [Fact]
    public void CounterSaleRequiresExactlyOneMatchingTradableUnit_AndMemorialsEnterOnCounterFirst()
    {
        var repo = LoadRepo();
        var state = new GameState
        {
            Inventory = new() { ["thermos"] = 2, ["broken_radio"] = 1 }
        };
        new EconomySystem().AddMemorial(state, "memorial_snow_globe");
        repo.Items["free_keepsake"] = new ItemDef
        {
            Id = "free_keepsake",
            Name = "非卖旧照片",
            Category = ItemCategory.Misc,
            BuyPrice = 0,
            SellPrice = 0,
            GridWidth = 1,
            GridHeight = 1,
            IsMemorial = false
        };
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = "keepsake_inst",
            ItemId = "free_keepsake",
            X = 5,
            Y = 7,
            Width = 1,
            Height = 1
        });

        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();

        var radioEntry = Assert.Single(layout.Entries, e => e.ItemId == "broken_radio");
        var thermosEntries = layout.Entries.Where(e => e.ItemId == "thermos").ToList();
        Assert.Equal(2, thermosEntries.Count);

        // Memorials and non-sellable keepsakes enter on the counter first and can be moved into the cabinet by the player.
        Assert.Equal("counter", state.StoragePlacements["memorial:memorial_snow_globe"].Area);
        Assert.Equal("counter", state.StoragePlacements["keepsake_inst"].Area);
        Assert.True(layout.TryMove("memorial:memorial_snow_globe", new() { Area = "cabinet", X = 5, Y = 4 }));
        Assert.True(layout.TryMove("keepsake_inst", new() { Area = "cabinet", X = 4, Y = 4 }));
        Assert.Equal("cabinet", state.StoragePlacements["memorial:memorial_snow_globe"].Area);

        var visit = new CustomerVisit { Kind = VisitKind.TradeBuyFromShop, RequestItemId = "thermos" };
        Assert.Null(layout.GetMatchingCounterSale(visit));

        // Wrong item on counter -> null
        Assert.True(layout.TryMove(radioEntry.Key, new() { Area = "counter", X = 0, Y = 0 }));
        Assert.Null(layout.GetMatchingCounterSale(visit));
        Assert.True(layout.TryMove(radioEntry.Key, new() { Area = "cabinet", X = 4, Y = 2 }));

        // Single matching item on counter -> matched
        Assert.True(layout.TryMove(thermosEntries[0].Key, new() { Area = "counter", X = 0, Y = 0 }));
        Assert.Equal(thermosEntries[0].Key, layout.GetMatchingCounterSale(visit)?.Key);

        // Two items on counter -> ambiguous, rejected
        Assert.True(layout.TryMove(thermosEntries[1].Key, new() { Area = "counter", X = 2, Y = 0 }));
        Assert.Null(layout.GetMatchingCounterSale(visit));

        // Even while a memorial sits on the counter, it never blocks or matches a tradable sale.
        Assert.True(layout.TryMove(thermosEntries[1].Key, new() { Area = "cabinet", X = 3, Y = 2 }));
        Assert.True(layout.TryMove("memorial:memorial_snow_globe", new() { Area = "counter", X = 2, Y = 0 }));
        Assert.Equal(thermosEntries[0].Key, layout.GetMatchingCounterSale(visit)?.Key);

        var keepsakeVisit = new CustomerVisit { Kind = VisitKind.TradeBuyFromShop, RequestItemId = "memorial_snow_globe" };
        Assert.Null(layout.GetMatchingCounterSale(keepsakeVisit));
    }

    [Fact]
    public void UnitsHaveSeparateFootprints_RejectOverlapAndBounds_AndPreserveSecondUnitWhenFirstIsSold()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "broken_radio", out var radio).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "thermos", out var thermos1).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "thermos", out var thermos2).Success);

        var layout = new StorageLayout(session.State, repo.GetItem);
        layout.Sync();
        Assert.Equal(3, layout.Entries.Count);

        Assert.True(layout.TryMove(radio!.InstanceId, new() { Area = "counter", X = 0, Y = 0 }));
        Assert.False(layout.TryMove(thermos1!.InstanceId, new() { Area = "counter", X = 1, Y = 1 }));
        Assert.False(layout.TryMove(radio.InstanceId, new() { Area = "counter", X = 2, Y = 0 }));
        Assert.True(layout.TryMove(radio.InstanceId, new() { Area = "cabinet", X = 0, Y = 0 }));

        // Place first thermos on counter for sale, and second thermos rotated in cabinet at (4, 4).
        Assert.True(layout.TryMove(thermos1.InstanceId, new() { Area = "counter", X = 2, Y = 0 }));
        Assert.True(layout.TryMove(thermos2!.InstanceId, new() { Area = "cabinet", X = 4, Y = 4, Rotated = true }));

        session.State.DayQuota = 2;
        session.State.TodayLedger.CustomersServed = 0;
        session.State.Phase = GamePhase.CustomerServe;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buy_thermos",
            QueueSlot = 1,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "thermos"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        var sold = session.AcceptCurrentTrade("thermos");
        Assert.True(sold.Success);
        layout.Sync();

        // First thermos sold from counter; second thermos stays at exact cabinet (4, 4, Rotated = true) without shifting!
        Assert.DoesNotContain(thermos1.InstanceId, session.State.StoragePlacements.Keys);
        var remaining = session.State.StoragePlacements[thermos2.InstanceId];
        Assert.Equal("cabinet", remaining.Area);
        Assert.Equal(4, remaining.X);
        Assert.Equal(4, remaining.Y);
        Assert.True(remaining.Rotated);
    }

    [Fact]
    public void FindSpaceAndCanReceive_SupportRotatedFit_AndRestoreStateWithoutSideEffects()
    {
        var repo = LoadRepo();
        var state = new GameState();

        // Fill all 30 cabinet cells + 7 of 9 counter cells, leaving ONLY a 2x1 horizontal gap at counter (1,2)..(2,2).
        state.Inventory["enamel_mug"] = 37;
        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();

        int idx = 0;
        var mugEntries = layout.Entries.Where(e => e.ItemId == "enamel_mug").ToList();
        for (int y = 0; y < StorageLayout.CabinetRowCount; y++)
        {
            for (int x = 0; x < StorageLayout.CabinetColumns; x++)
            {
                state.StoragePlacements[mugEntries[idx++].Key] = new() { Area = "cabinet", X = x, Y = y };
            }
        }
        for (int y = 0; y < StorageLayout.CounterRows; y++)
        {
            for (int x = 0; x < StorageLayout.CounterColumns; x++)
            {
                if (y == 2 && x >= 1) continue;
                state.StoragePlacements[mugEntries[idx++].Key] = new() { Area = "counter", X = x, Y = y };
            }
        }

        var entriesSnapshot = layout.Entries.ToList();
        var placementsSnapshot = state.StoragePlacements.ToDictionary(kv => kv.Key, kv => kv.Value.Copy(), StringComparer.Ordinal);

        // flashlight is 1x2 unrotated, which ONLY fits into the 2x1 gap when Rotated = true!
        Assert.True(layout.CanReceive("flashlight"));
        // working_radio is 2x2, which cannot fit even when rotated.
        Assert.False(layout.CanReceive("working_radio"));

        // CanReceive must completely restore Entries and StoragePlacements.
        Assert.Equal(entriesSnapshot, layout.Entries);
        Assert.Equal(placementsSnapshot.Count, state.StoragePlacements.Count);
        foreach (var (k, v) in placementsSnapshot)
        {
            var actual = state.StoragePlacements[k];
            Assert.Equal((v.Area, v.X, v.Y, v.Rotated), (actual.Area, actual.X, actual.Y, actual.Rotated));
        }

        // Actually adding flashlight and calling Sync() places it into (1, 2) with Rotated = true.
        state.PendingDeliveryItemIds.Add("flashlight");
        layout.Sync();
        var flashEntry = Assert.Single(layout.Entries, e => e.ItemId == "flashlight");
        var flashPlace = state.StoragePlacements[flashEntry.Key];
        Assert.Equal(("counter", 1, 2, true), (flashPlace.Area, flashPlace.X, flashPlace.Y, flashPlace.Rotated));
    }

    [Fact]
    public void OfferOnFullCounter_NeverEvictsOrUnrotatesOwnedCounterItems_AndLegacyKeysMigrateCleanly()
    {
        var repo = LoadRepo();
        var state = new GameState
        {
            Phase = GamePhase.CustomerServe,
            CurrentVisit = new CustomerVisit
            {
                VisitId = "visit_offer",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "thermos"
            }
        };

        // Fill all 9 counter cells (3x3) using legacy "${id}#${index}" keys (including a rotated 1x2 -> 2x1 flashlight at (0,0)).
        state.Inventory["flashlight"] = 1;
        state.Inventory["enamel_mug"] = 7;
        state.StoragePlacements["flashlight#0"] = new() { Area = "counter", X = 0, Y = 0, Rotated = true };
        int mugIdx = 0;
        for (int y = 0; y < StorageLayout.CounterRows; y++)
        {
            for (int x = 0; x < StorageLayout.CounterColumns; x++)
            {
                if (y == 0 && x < 2) continue;
                state.StoragePlacements[$"enamel_mug#{mugIdx++}"] = new() { Area = "counter", X = x, Y = y };
            }
        }

        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();

        // Owned flashlight at (0,0, Rotated=true) and all 7 mugs stay on counter untouched; offer does NOT overwrite (0,0)!
        var flashEntry = Assert.Single(layout.Entries, e => e.ItemId == "flashlight");
        var flashPlace = state.StoragePlacements[flashEntry.Key];
        Assert.Equal(("counter", 0, 0, true), (flashPlace.Area, flashPlace.X, flashPlace.Y, flashPlace.Rotated));
        Assert.Equal(8, state.StoragePlacements.Values.Count(p => p.Area == "counter"));
        Assert.False(state.StoragePlacements.ContainsKey("offer:visit_offer"));

        // Cabinet still has 48 free cells, so player CAN still receive thermos into store capacity!
        Assert.True(layout.CanReceive("thermos"));
    }

    [Fact]
    public void V5SaveRoundTrip_NullPlacementCleanup_AndMemorialDoesNotDeadlockFullStorage()
    {
        var repo = LoadRepo();
        var state = new GameState();
        Assert.True(new EconomySystem().TryAddItemToWarehouse(state, repo, "thermos", out var thermos).Success);

        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();
        Assert.True(layout.TryMove(thermos!.InstanceId, new() { Area = "counter", X = 1, Y = 2, Rotated = true }));

        var rawJson = SaveManager.Serialize(state);
        var loaded = SaveManager.Deserialize(rawJson, repo)!;
        new StorageLayout(loaded, repo.GetItem).Sync();
        var place = loaded.StoragePlacements[thermos.InstanceId];
        Assert.Equal(("counter", 1, 2, true), (place.Area, place.X, place.Y, place.Rotated));

        // Corrupt null entry in StoragePlacements is stripped by EnsureNormalized without NullReferenceException.
        var dirty = SaveManager.Deserialize("""{"StoragePlacements":{"bad_null":null}}""", repo)!;
        Assert.Empty(dirty.StoragePlacements);
        var dirtyLayout = new StorageLayout(dirty, repo.GetItem);
        Assert.False(dirtyLayout.CanPlace("bad_null", null!));

        // 39/39 tradable cells full (30 cabinet + 9 counter) + memorials granted -> freeing 1 cell restores CanReceive!
        var full = new GameState { Inventory = new() { ["enamel_mug"] = 39 } };
        new EconomySystem().AddMemorial(full, "memorial_snow_globe");
        var fullLayout = new StorageLayout(full, repo.GetItem);
        fullLayout.Sync();
        Assert.False(fullLayout.CanReceive("enamel_mug"));
        Assert.True(fullLayout.CanReceive("simin_essay"));

        full.Inventory["enamel_mug"] = 38;
        fullLayout.Sync();
        Assert.True(fullLayout.CanReceive("enamel_mug"));
    }

    [Fact]
    public void LegacyStockView_MatchesEconomyRemoveOrder_AndWritesThroughInterfaceOperations()
    {
        var state = new GameState();
        state.WarehouseItems.Add(new WarehouseItem { InstanceId = "wh_1", ItemId = "enamel_mug", X = 0, Y = 0, Width = 1, Height = 1 });
        state.CounterItem = new CounterItem { InstanceId = "cnt_1", ItemId = "enamel_mug", Width = 1, Height = 1 };
        state.PendingDeliveryItemIds.Add("enamel_mug");

        Assert.Equal(3, state.Inventory["enamel_mug"]);

        // Deduct 1 -> removes from WarehouseItems first (matching EconomySystem.RemoveItem)
        state.Inventory["enamel_mug"] = 2;
        Assert.Empty(state.WarehouseItems);
        Assert.NotNull(state.CounterItem);
        Assert.Single(state.PendingDeliveryItemIds);

        // Deduct 1 -> removes CounterItem second
        state.Inventory["enamel_mug"] = 1;
        Assert.Null(state.CounterItem);
        Assert.Single(state.PendingDeliveryItemIds);

        // Remove via IDictionary<string, int> interface -> writes through to GameState (no silent lost write!)
        IDictionary<string, int> dict = state.Inventory;
        Assert.True(dict.Remove("enamel_mug"));
        Assert.Empty(state.PendingDeliveryItemIds);
        Assert.Equal(0, state.TotalOwnedItemCount);

        dict.Add("comic_book", 2);
        Assert.Equal(2, state.TotalOwnedItemCount);
        Assert.Equal(2, state.WarehouseItems.Count(w => w.ItemId == "comic_book"));
    }

    [Fact]
    public void AcceptCurrentTradeByItemId_ValidatesPreconditions_RollsBackOnFailure_AndNotifiesOnSuccess()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "thermos", out var whThermos, 0, 0).Success);
        session.Economy.AddMemorial(session.State, "memorial_snow_globe");

        // 1. MorningBriefing phase -> rejected without moving warehouse item onto counter
        Assert.Equal(ActionErrorCode.NoActiveVisit, session.AcceptCurrentTrade("thermos").ErrorCode);
        Assert.Null(session.State.CounterItem);
        Assert.Single(session.State.WarehouseItems);

        // 2. TradeSellToShop visit -> rejected without polluting CounterItem
        session.State.Phase = GamePhase.CustomerServe;
        session.State.DayQuota = 2;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "seller_v1",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "enamel_mug"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);
        Assert.Equal(ActionErrorCode.InvalidVisitKind, session.AcceptCurrentTrade("thermos").ErrorCode);
        Assert.Null(session.State.CounterItem);
        Assert.Single(session.State.WarehouseItems);

        // 3. TradeBuyFromShop: mismatched item, missing stock, and keepsake all fail atomically without staging
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buyer_v1",
            QueueSlot = 1,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "enamel_mug"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        Assert.Equal(ActionErrorCode.CounterItemMismatch, session.AcceptCurrentTrade("thermos").ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotFound, session.AcceptCurrentTrade("enamel_mug").ErrorCode);
        Assert.Equal(ActionErrorCode.UnknownItem, session.AcceptCurrentTrade("no_such_item").ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.AcceptCurrentTrade("memorial_snow_globe").ErrorCode);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(whThermos!.InstanceId, Assert.Single(session.State.WarehouseItems).InstanceId);

        // 4. Valid TradeBuyFromShop succeeds and emits Economy | Inventory | Customer change flags
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buyer_v2",
            QueueSlot = 1,
            CustomerId = "npc_female_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "thermos"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        var changes = SessionChangeKind.None;
        session.StateChanged += c => changes |= c;
        int cashBefore = session.State.Cash;

        var ok = session.AcceptCurrentTrade("thermos");
        Assert.True(ok.Success);
        Assert.Empty(session.State.WarehouseItems);
        Assert.Null(session.State.CounterItem);
        Assert.Equal(cashBefore + repo.Items["thermos"].SellPrice, session.State.Cash);
        Assert.True(changes.HasFlag(SessionChangeKind.Economy));
        Assert.True(changes.HasFlag(SessionChangeKind.Inventory));
        Assert.True(changes.HasFlag(SessionChangeKind.Customer));
    }

    [Fact]
    public void Legacy12x3CounterPlacement_OutOfBoundsOn3x3_RelocatesSafelyOnSync()
    {
        var repo = LoadRepo();
        var state = new GameState();
        Assert.True(new EconomySystem().TryAddItemToWarehouse(state, repo, "thermos", out var thermos).Success);
        state.StoragePlacements[thermos!.InstanceId] = new() { Area = "counter", X = 9, Y = 1, Rotated = false };

        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();

        Assert.Equal(3, StorageLayout.CounterColumns);
        Assert.Equal(3, StorageLayout.CounterRows);
        Assert.True(state.StoragePlacements.TryGetValue(thermos.InstanceId, out var relocated));
        Assert.Equal("cabinet", relocated!.Area);
        Assert.InRange(relocated.X, 0, StorageLayout.CabinetColumns - 1);
    }

    [Fact]
    public void AllDialogues_ClassifyStoryChoicesInto21CashTradesAnd7TopRightChoices()
    {
        var repo = LoadRepo();
        var economy = new EconomySystem();
        var runner = new NarrativeRunner(economy);
        var state = new GameState { Day = 10, Cash = 500 };

        var tradeNodes = new List<(string Key, StoryTradeBinding Binding)>();
        var overlayNodes = new List<string>();

        foreach (var (dialogueId, graph) in repo.Dialogues.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            foreach (var (nodeId, node) in graph.Nodes.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (node.Choices.Count == 0) continue;

                var active = runner.ResumeDialogue(dialogueId, nodeId, state, repo);
                Assert.NotNull(active);
                var binding = NarrativeRunner.TryResolveStoryTrade(active, $"v_{dialogueId}");
                var key = $"{dialogueId}::{nodeId}";

                if (binding is not null)
                {
                    tradeNodes.Add((key, binding));
                }
                else
                {
                    overlayNodes.Add(key);
                }
            }
        }

        Assert.Equal(23, tradeNodes.Count);
        Assert.Equal(5, tradeNodes.Count(x => x.Binding.Direction == StoryTradeDirection.BuyFromNpc));
        Assert.Equal(18, tradeNodes.Count(x => x.Binding.Direction == StoryTradeDirection.SellToNpc));
        Assert.Equal(2, tradeNodes.Count(x => x.Binding.Direction == StoryTradeDirection.SellToNpc && x.Binding.Quantity == 2));

        var expectedOverlay = new[]
        {
            "main_day1_opening::father_words",
            "main_day20_inheritance::reflection",
            "main_day9_midgame::memory",
            "sq3_simin_first::ask_candy",
            "sq3_simin_shop::hobby"
        };
        Assert.Equal(expectedOverlay, overlayNodes);
    }

    [Fact]
    public void StoryOfferPreviewAndMultiItemCounterMatch_WorkOn3x3Counter()
    {
        var repo = LoadRepo();
        var state = new GameState();
        var economy = new EconomySystem();
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "novel_book", out var b1).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "novel_book", out var b2).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "enamel_mug", out var mug).Success);

        var layout = new StorageLayout(state, repo.GetItem);
        layout.ActiveStoryOffer = ("story_offer:v1:n05", "vegetables");
        layout.Sync();

        var offer = Assert.Single(layout.Entries, e => e.IsOffer);
        Assert.Equal("story_offer:v1:n05", offer.Key);
        Assert.Equal("vegetables", offer.ItemId);
        Assert.Equal("counter", state.StoragePlacements[offer.Key].Area);
        Assert.False(layout.TryMove(offer.Key, new() { Area = "cabinet", X = 0, Y = 0 }));
        Assert.True(layout.CanReceive("vegetables"));

        layout.ActiveStoryOffer = null;
        layout.Sync();
        Assert.DoesNotContain(layout.Entries, e => e.IsOffer);

        // Multi-item match for sq2_du_day5 (novel_book x2)
        Assert.Null(layout.GetMatchingCounterItems("novel_book", 2));
        Assert.True(layout.TryMove(b1!.InstanceId, new() { Area = "counter", X = 0, Y = 0 }));
        Assert.Null(layout.GetMatchingCounterItems("novel_book", 2));
        Assert.True(layout.TryMove(b2!.InstanceId, new() { Area = "counter", X = 1, Y = 0 }));
        var matched = layout.GetMatchingCounterItems("novel_book", 2);
        Assert.NotNull(matched);
        Assert.Equal(2, matched!.Count);

        // Extra unrelated item on counter rejects match
        Assert.True(layout.TryMove(mug!.InstanceId, new() { Area = "counter", X = 2, Y = 0 }));
        Assert.Null(layout.GetMatchingCounterItems("novel_book", 2));
    }

    [Fact]
    public void RemoveItem_ConsumesCounterPlacedInstancesFirst_AndPreservesCabinetLayout()
    {
        var repo = LoadRepo();
        var state = new GameState();
        var economy = new EconomySystem();

        Assert.True(economy.TryAddItemToWarehouse(state, repo, "novel_book", out var b1).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "novel_book", out var b2).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "novel_book", out var b3).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "baijiu", out var wine1).Success);
        Assert.True(economy.TryAddItemToWarehouse(state, repo, "baijiu", out var wine2).Success);

        var layout = new StorageLayout(state, repo.GetItem);
        layout.Sync();

        // Put b1 & b2 on counter; keep b3 in cabinet at (5, 4)
        Assert.True(layout.TryMove(b1!.InstanceId, new() { Area = "counter", X = 0, Y = 0 }));
        Assert.True(layout.TryMove(b2!.InstanceId, new() { Area = "counter", X = 1, Y = 0 }));
        Assert.True(layout.TryMove(b3!.InstanceId, new() { Area = "cabinet", X = 5, Y = 4 }));

        // Put wine1 on counter; keep wine2 rotated in cabinet at (4, 3)
        Assert.True(layout.TryMove(wine1!.InstanceId, new() { Area = "counter", X = 2, Y = 0 }));
        Assert.True(layout.TryMove(wine2!.InstanceId, new() { Area = "cabinet", X = 4, Y = 3, Rotated = true }));

        Assert.True(economy.RemoveItem(state, "novel_book", 2));
        Assert.True(economy.RemoveItem(state, "baijiu", 1));
        layout.Sync();

        Assert.Equal(b3.InstanceId, Assert.Single(state.WarehouseItems, w => w.ItemId == "novel_book").InstanceId);
        Assert.Equal(("cabinet", 5, 4, false), (
            state.StoragePlacements[b3.InstanceId].Area,
            state.StoragePlacements[b3.InstanceId].X,
            state.StoragePlacements[b3.InstanceId].Y,
            state.StoragePlacements[b3.InstanceId].Rotated));

        Assert.Equal(wine2.InstanceId, Assert.Single(state.WarehouseItems, w => w.ItemId == "baijiu").InstanceId);
        Assert.Equal(("cabinet", 4, 3, true), (
            state.StoragePlacements[wine2.InstanceId].Area,
            state.StoragePlacements[wine2.InstanceId].X,
            state.StoragePlacements[wine2.InstanceId].Y,
            state.StoragePlacements[wine2.InstanceId].Rotated));
    }

    [Fact]
    public void AcceptCurrentTrade_ConsumesCounterPlacedPendingBeforeCabinetWarehouse_AndDiscardOwnedEntryClearsOverflow()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();

        // Fill all 30 cabinet cells with 29 enamel_mug + 1 thermos at (5,4) -> cabinet completely full.
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                if (x == 5 && y == 4) continue;
                Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out _, x, y).Success);
            }
        }
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "milk_candy", out var cabinetCandy, 5, 4).Success);

        // Overflow two milk_candy copies into PendingDeliveryItemIds: #0 placed on counter, #1 unplaced ("待整理").
        session.State.PendingDeliveryItemIds.Add("milk_candy");
        session.State.PendingDeliveryItemIds.Add("milk_candy");
        var layout = new StorageLayout(session.State, repo.GetItem);
        layout.Sync();

        Assert.Equal("cabinet", session.State.StoragePlacements[cabinetCandy!.InstanceId].Area);
        Assert.Equal("counter", session.State.StoragePlacements["pending:milk_candy#0"].Area);
        Assert.Equal("counter", session.State.StoragePlacements["pending:milk_candy#1"].Area);

        // Move pending #1 onto counter too; clear space by moving pending #1 back out so only #0 is on counter.
        // Force a 3x3 counter filled with pending items so one entry stays unplaced ("待整理").
        for (int i = 0; i < 8; i++)
        {
            session.State.PendingDeliveryItemIds.Add("enamel_mug");
        }
        layout.Sync();
        Assert.Single(layout.UnplacedEntries);
        Assert.False(layout.CanReceive("enamel_mug"));

        // DiscardItemById prefers unplaced PendingDeliveryItemIds first -> clears overflow immediately!
        Assert.True(session.DiscardItemById("enamel_mug").Success);
        layout.Sync();
        Assert.Empty(layout.UnplacedEntries);

        // Reject discarding memorials or offers via DiscardOwnedEntry.
        session.Economy.AddMemorial(session.State, "memorial_snow_globe");
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardOwnedEntry("memorial:memorial_snow_globe").ErrorCode);
        Assert.Equal(ActionErrorCode.ItemNotTradable, session.DiscardOwnedEntry("offer:v1").ErrorCode);

        // Now place ONLY pending:milk_candy#0 on counter (clear other pending mugs via DiscardOwnedEntry).
        for (int i = 6; i >= 0; i--)
        {
            Assert.True(session.DiscardOwnedEntry($"pending:enamel_mug#{i}").Success);
        }
        Assert.True(session.DiscardOwnedEntry("pending:milk_candy#1").Success);
        layout.Sync();
        Assert.Equal("counter", session.State.StoragePlacements["pending:milk_candy#0"].Area);

        // Ordinary buyer asks for milk_candy -> MUST consume pending:milk_candy#0 on counter, NOT cabinetCandy!
        session.State.DayQuota = 2;
        session.State.TodayLedger.CustomersServed = 0;
        session.State.Phase = GamePhase.CustomerServe;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buy_candy_pending",
            QueueSlot = 1,
            CustomerId = "npc_child_001",
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = "milk_candy"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        Assert.True(session.AcceptCurrentTrade("milk_candy").Success);
        Assert.Empty(session.State.PendingDeliveryItemIds);
        Assert.Contains(session.State.WarehouseItems, w => w.InstanceId == cabinetCandy.InstanceId);
        layout.Sync();
        Assert.Equal("cabinet", session.State.StoragePlacements[cabinetCandy.InstanceId].Area);
    }

    [Fact]
    public void BuyFromCustomer_StaysOnCounterPlacement_AndCanReceiveOnCounterRequiresCounterSpace()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.StoragePlacements.Clear();
        session.State.Cash = 200;
        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Forenoon;
        session.State.Moment = PhaseMoment.During;
        session.State.DayQuota = 3;
        session.State.CurrentVisit = new CustomerVisit
        {
            VisitId = "buy_keep_counter",
            QueueSlot = 1,
            CustomerId = "npc_male_001",
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = "thermos"
        };
        session.State.CurrentVisit.Hydrate(repo, session.State.Day);

        var layout = new StorageLayout(session.State, repo.GetItem);
        layout.Sync();

        var offer = Assert.Single(layout.Entries, e => e.IsOffer);
        var offerPos = session.State.StoragePlacements[offer.Key].Copy();
        Assert.Equal("counter", offerPos.Area);
        Assert.True(layout.CanReceiveOnCounter("thermos"));

        var buyRes = session.BuyFromCurrentCustomer();
        Assert.True(buyRes.Success);
        Assert.NotNull(session.State.CounterItem);
        string boughtKey = session.State.CounterItem!.InstanceId;

        // Even though the 6x5 cabinet is completely empty, Sync() keeps the purchased item at its counter offer spot.
        layout.Sync();
        Assert.True(session.State.StoragePlacements.TryGetValue(boughtKey, out var boughtPos));
        Assert.Equal(("counter", offerPos.X, offerPos.Y, offerPos.Rotated), (boughtPos!.Area, boughtPos.X, boughtPos.Y, boughtPos.Rotated));

        // Now fill the remaining 7 cells of the 3x3 counter with owned items while leaving cabinet completely empty.
        for (int i = 0; i < 7; i++)
        {
            Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var mug).Success);
            layout.Sync();
            var mugEntry = layout.Entries.First(e => e.Key == mug!.InstanceId);
            var freeCounter = layout.FindSpace(mugEntry, "counter");
            Assert.NotNull(freeCounter);
            Assert.True(layout.TryMove(mugEntry.Key, freeCounter!));
        }

        // Counter is 9/9 full, cabinet is 0/30 -> CanReceive is true (overall), CanReceiveOnCounter is false!
        Assert.True(layout.CanReceive("enamel_mug"));
        Assert.False(layout.CanReceiveOnCounter("enamel_mug"));

        // Moving 1 mug from counter to cabinet restores CanReceiveOnCounter immediately.
        var oneMug = session.State.WarehouseItems[0];
        Assert.True(layout.TryMove(oneMug.InstanceId, new StoragePlacement { Area = "cabinet", X = 0, Y = 0 }));
        Assert.True(layout.CanReceiveOnCounter("enamel_mug"));
    }

    [Fact]
    public void EndDay_StealsAllOwnedCounterItems_PreservesCabinetAndMemorials_AndEmitsDogWarning()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.StoragePlacements.Clear();
        session.State.Cash = 200;

        // Cabinet items (MUST survive), including a memorial stored in the cabinet
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "comic_book", out var cabComic, 0, 0).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var cabMug, 2, 0).Success);
        session.Economy.AddMemorial(session.State, "memorial_snow_globe");

        // Counter items across WarehouseItems + PendingDeliveryItemIds + counter-placed Memorial (MUST be stolen on EndDay)
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "thermos", out var cntThermos, 0, 1).Success);
        Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var cntMug, 1, 1).Success);
        session.State.PendingDeliveryItemIds.Add("milk_candy");
        session.State.PendingDeliveryItemIds.Add("vegetables"); // stays unplaced (NOT on counter -> MUST survive)
        session.Economy.AddMemorial(session.State, "simin_essay");

        session.State.StoragePlacements[cabComic!.InstanceId] = new StoragePlacement { Area = "cabinet", X = 0, Y = 0, Rotated = false };
        session.State.StoragePlacements[cabMug!.InstanceId] = new StoragePlacement { Area = "cabinet", X = 5, Y = 4, Rotated = false };
        session.State.StoragePlacements["memorial:memorial_snow_globe"] = new StoragePlacement { Area = "cabinet", X = 4, Y = 4, Rotated = false };
        session.State.StoragePlacements[cntThermos!.InstanceId] = new StoragePlacement { Area = "counter", X = 0, Y = 0, Rotated = false };
        session.State.StoragePlacements[cntMug!.InstanceId] = new StoragePlacement { Area = "counter", X = 1, Y = 0, Rotated = false };
        session.State.StoragePlacements["pending:milk_candy#0"] = new StoragePlacement { Area = "counter", X = 2, Y = 0, Rotated = false };
        session.State.StoragePlacements["memorial:simin_essay"] = new StoragePlacement { Area = "counter", X = 1, Y = 1, Rotated = false };

        var notifications = new List<SessionNotification>();
        session.NotificationRaised += notifications.Add;

        // Close shop -> ClosingSettlement still retains counter items so the receipt can warn the player.
        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Closing;
        session.State.Moment = PhaseMoment.Before;
        session.State.CurrentVisit = null;
        session.CloseShopForToday();
        Assert.Equal(GamePhase.ClosingSettlement, session.State.Phase);
        var counterNames = session.GetCounterItemNames();
        Assert.Equal(4, counterNames.Count);
        Assert.Contains("铁皮暖水瓶", counterNames);
        Assert.Contains("印字搪瓷缸", counterNames);
        Assert.Contains("铁盒奶糖", counterNames);
        Assert.Contains("丰菜甲的作文", counterNames);

        // End Day -> dog steals all 4 counter items (including unstored memorial), cabinet items + cabinet memorial + unplaced pending survive.
        session.ProceedFromSettlement();
        Assert.True(session.IsAwaitingEndDay);
        session.EndDay();

        Assert.Equal(2, session.State.Day);
        Assert.Equal(GamePhase.MorningBriefing, session.State.Phase);
        Assert.Empty(session.GetCounterItemNames());
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "thermos"));
        Assert.Equal(0, session.Economy.GetItemCount(session.State, "milk_candy"));
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "enamel_mug")); // only cabinet mug remains
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "comic_book"));
        Assert.Equal(1, session.Economy.GetItemCount(session.State, "vegetables")); // unplaced pending drained safely
        Assert.True(session.Economy.HasMemorial(session.State, "memorial_snow_globe"));
        Assert.False(session.Economy.HasMemorial(session.State, "simin_essay"));

        // Exact cabinet placements are preserved and stolen counter keys are gone.
        Assert.DoesNotContain(cntThermos.InstanceId, session.State.StoragePlacements.Keys);
        Assert.DoesNotContain(cntMug.InstanceId, session.State.StoragePlacements.Keys);
        Assert.DoesNotContain("pending:milk_candy#0", session.State.StoragePlacements.Keys);
        Assert.DoesNotContain("memorial:simin_essay", session.State.StoragePlacements.Keys);
        Assert.Equal(("cabinet", 5, 4), (
            session.State.StoragePlacements[cabMug.InstanceId].Area,
            session.State.StoragePlacements[cabMug.InstanceId].X,
            session.State.StoragePlacements[cabMug.InstanceId].Y));
        Assert.Equal(("cabinet", 4, 4), (
            session.State.StoragePlacements["memorial:memorial_snow_globe"].Area,
            session.State.StoragePlacements["memorial:memorial_snow_globe"].X,
            session.State.StoragePlacements["memorial:memorial_snow_globe"].Y));

        // Dog-theft notification & TodayLedger.StolenCounterItems populated and survive SaveManager round-trip.
        var stolenNote = Assert.Single(notifications, n => n.Kind == SessionNotificationKind.CounterItemStolen);
        Assert.Contains("狗", stolenNote.Text);
        Assert.Contains("偷走", stolenNote.Text);
        Assert.Contains("铁皮暖水瓶", stolenNote.Text);
        Assert.Contains("印字搪瓷缸", stolenNote.Text);
        Assert.Contains("铁盒奶糖", stolenNote.Text);
        Assert.Contains("丰菜甲的作文", stolenNote.Text);
        Assert.Equal(4, session.State.TodayLedger.StolenCounterItems.Count);

        var reloaded = SaveManager.Deserialize(SaveManager.Serialize(session.State), repo)!;
        Assert.Equal(session.State.TodayLedger.StolenCounterItems, reloaded.TodayLedger.StolenCounterItems);
        Assert.Equal(0, session.Economy.GetItemCount(reloaded, "thermos"));
        Assert.False(session.Economy.HasMemorial(reloaded, "simin_essay"));
    }

    [Fact]
    public void Memorial_EntersOnCounterFirst_MovesToCabinetSafely_AndFallsBackToCabinetWhenCounterFull()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);
        session.State.WarehouseItems.Clear();
        session.State.CounterItem = null;
        session.State.PendingDeliveryItemIds.Clear();
        session.State.StoragePlacements.Clear();

        var layout = new StorageLayout(session.State, repo.GetItem);
        var notes = new List<SessionNotification>();

        // 1. Grant memorial via sq1_day6 dialogue -> lands on counter first after Sync()
        var dlg = session.Narrative.StartDialogue("sq1_day6", session.State, repo, notes);
        Assert.NotNull(dlg);
        int guard = 0;
        while (guard++ < 15 && session.Narrative.Advance(dlg!, session.State, repo, notes)) { }

        Assert.True(session.Economy.HasMemorial(session.State, "memorial_snow_globe"));
        layout.Sync();
        Assert.True(session.State.StoragePlacements.TryGetValue("memorial:memorial_snow_globe", out var snowPos));
        Assert.Equal("counter", snowPos!.Area);

        // 2. Player moves memorial from counter into cabinet -> safe from end-of-day dog theft
        Assert.True(layout.TryMove("memorial:memorial_snow_globe", new StoragePlacement { Area = "cabinet", X = 5, Y = 4 }));
        Assert.Empty(session.GetCounterItemNames());

        // 3. Fill all 9 counter cells -> newly granted simin_essay falls back cleanly to cabinet without evicting counter items
        for (int y = 0; y < StorageLayout.CounterRows; y++)
        {
            for (int x = 0; x < StorageLayout.CounterColumns; x++)
            {
                Assert.True(session.Economy.TryAddItemToWarehouse(session.State, repo, "enamel_mug", out var mug).Success);
                session.State.StoragePlacements[mug!.InstanceId] = new StoragePlacement { Area = "counter", X = x, Y = y };
            }
        }
        session.Economy.AddMemorial(session.State, "simin_essay");
        layout.Sync();
        Assert.True(session.State.StoragePlacements.TryGetValue("memorial:simin_essay", out var essayPos));
        Assert.Equal("cabinet", essayPos!.Area);
    }

    [Fact]
    public void EndDay_WithEmptyCounter_StealsNothingAndEmitsNoDogWarning()
    {
        var repo = LoadRepo();
        var session = new GameSession(repo);
        session.StartNewGame(1995);

        var layout = new StorageLayout(session.State, repo.GetItem);
        layout.Sync();
        int initialOwned = session.State.TotalOwnedItemCount;
        Assert.Empty(session.GetCounterItemNames());

        var notifications = new List<SessionNotification>();
        session.NotificationRaised += notifications.Add;

        session.State.Phase = GamePhase.CustomerServe;
        session.State.Period = DayPeriod.Closing;
        session.State.Moment = PhaseMoment.Before;
        session.State.CurrentVisit = null;
        session.CloseShopForToday();
        session.ProceedFromSettlement();
        session.EndDay();

        Assert.Equal(2, session.State.Day);
        Assert.Equal(initialOwned, session.State.TotalOwnedItemCount);
        Assert.Empty(session.State.TodayLedger.StolenCounterItems);
        Assert.DoesNotContain(notifications, n => n.Kind == SessionNotificationKind.CounterItemStolen);
    }
}
