using System.Text.Json;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class StorageLayoutTests
{
    [Fact]
    public void CounterSaleRequiresExactlyOneMatchingUnit()
    {
        var state = new GameState { Inventory = new() { ["thermos"] = 2, ["radio"] = 1 } };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        var visit = new CustomerVisit { Kind = VisitKind.TradeBuyFromShop, RequestItemId = "thermos" };
        Assert.Null(layout.GetMatchingCounterSale(visit));
        Assert.True(layout.TryMove("radio#0", new() { Area = "counter" }));
        Assert.Null(layout.GetMatchingCounterSale(visit));
        Assert.True(layout.TryMove("radio#0", new() { Area = "cabinet", X = 4, Y = 0 }));
        Assert.True(layout.TryMove("thermos#0", new() { Area = "counter" }));
        Assert.Equal("thermos#0", layout.GetMatchingCounterSale(visit)?.Key);
        Assert.True(layout.TryMove("thermos#1", new() { Area = "counter", X = 2 }));
        Assert.Null(layout.GetMatchingCounterSale(visit));
        Assert.True(layout.TryMove("thermos#1", new() { Area = "cabinet", X = 3 }));
        visit.Kind = VisitKind.TradeBuyCategoryFromShop;
        visit.RequestCategory = ItemCategory.Daily;
        Assert.Equal("thermos", layout.GetMatchingCounterSale(visit)?.ItemId);
        visit.RequestCategory = ItemCategory.Material;
        Assert.Null(layout.GetMatchingCounterSale(visit));
    }

    private static ItemDef? Item(string id) => new()
    {
        Id = id,
        StorageWidth = id == "radio" ? 2 : 1,
        StorageHeight = id is "radio" or "thermos" ? 2 : 1
    };

    [Fact]
    public void UnitsHaveSeparateFootprintsAndMovesRejectOverlapAndBounds()
    {
        var state = new GameState { Inventory = new() { ["radio"] = 1, ["thermos"] = 2 } };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.Equal(3, layout.Entries.Count);
        Assert.True(layout.TryMove("radio#0", new() { Area = "counter", X = 0, Y = 0 }));
        Assert.False(layout.TryMove("thermos#0", new() { Area = "counter", X = 1, Y = 1 }));
        Assert.False(layout.TryMove("radio#0", new() { Area = "counter", X = 11, Y = 0 }));
        Assert.True(layout.TryMove("thermos#0", new() { Area = "counter", X = 3, Y = 2, Rotated = true }));
        Assert.False(layout.TryMove("thermos#1", new() { Area = "counter", X = 3, Y = 2 }));
        Assert.Equal(2, state.Inventory["thermos"]);
    }

    [Fact]
    public void SavedRotationAndPositionSurviveReloadAndLegacyStateAutoPacks()
    {
        var state = new GameState { Inventory = new() { ["thermos"] = 1 } };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.True(layout.TryMove("thermos#0", new() { Area = "counter", X = 5, Y = 2, Rotated = true }));
        var loaded = JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(state))!;
        loaded.EnsureNormalized();
        new StorageLayout(loaded, Item).Sync();
        var place = loaded.StoragePlacements["thermos#0"];
        Assert.Equal("counter", place.Area);
        Assert.Equal(5, place.X);
        Assert.True(place.Rotated);
        var legacy = SaveManager.Deserialize("{\"Inventory\":{\"radio\":2}}")!;
        var legacyLayout = new StorageLayout(legacy, Item);
        legacyLayout.Sync();
        Assert.Equal(2, legacy.StoragePlacements.Count);
    }

    [Fact]
    public void OfferIsPhysicalButCannotBeTakenIntoCabinetBeforePurchase()
    {
        var state = OfferState();
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.Empty(state.Inventory);
        Assert.Single(layout.Entries);
        Assert.False(layout.TryMove("offer:visit", new() { Area = "cabinet" }));
        Assert.False(layout.TryMove("offer:visit", new() { Area = "counter", X = 6, Y = 1, Rotated = true }));
        var original = state.StoragePlacements["offer:visit"].Copy();
        state.StoragePlacements["thermos#0"] = state.StoragePlacements["offer:visit"].Copy();
        state.Inventory["thermos"] = 1;
        state.TodayQueue.Clear();
        layout.Sync();
        Assert.DoesNotContain("offer:visit", state.StoragePlacements.Keys);
        Assert.Equal(original.X, state.StoragePlacements["thermos#0"].X);
        Assert.Equal(original.Rotated, state.StoragePlacements["thermos#0"].Rotated);
        Assert.True(layout.TryMove("thermos#0", new() { Area = "counter", X = 6, Y = 1, Rotated = true }));
    }

    [Fact]
    public void NewOfferFitsFullCounterWithoutDestroyingOwnedItems()
    {
        var state = OfferState();
        state.Inventory["mug"] = 36;
        for (int i = 0; i < 36; i++)
            state.StoragePlacements[$"mug#{i}"] = new() { Area = "counter", X = i % 12, Y = i / 12 };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.Equal(37, state.StoragePlacements.Count);
        Assert.Contains(state.StoragePlacements.Values, p => p.Area == "cabinet");
        foreach (var entry in layout.Entries)
            Assert.True(layout.CanPlace(entry.Key, state.StoragePlacements[entry.Key]));
    }

    [Fact]
    public void LargeLegacyStockKeepsFixedBoundsAndPreservesOverflowInventory()
    {
        var state = new GameState { Inventory = new() { ["radio"] = 30 } };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.Equal(8, layout.CabinetRows);
        Assert.NotEmpty(layout.UnplacedEntries);
        Assert.Equal(30, state.Inventory["radio"]);
        Assert.Equal(30, state.StoragePlacements.Count + layout.UnplacedEntries.Count);
        Assert.False(layout.CanReceive("radio"));
        foreach (var entry in layout.Entries.Where(e => state.StoragePlacements.ContainsKey(e.Key)))
            Assert.True(layout.CanPlace(entry.Key, state.StoragePlacements[entry.Key]));
        state.Inventory["radio"] = 2;
        layout.Sync();
        Assert.Equal(2, state.StoragePlacements.Count);
        Assert.All(layout.Entries, entry => Assert.True(layout.CanPlace(entry.Key, state.StoragePlacements[entry.Key])));
    }

    [Fact]
    public void FixedCabinetRejectsOutOfBoundsAndFullStorageRejectsIncomingItems()
    {
        var state = new GameState { Inventory = new() { ["mug"] = 84 } };
        var layout = new StorageLayout(state, Item);
        layout.Sync();
        Assert.Empty(layout.UnplacedEntries);
        Assert.False(layout.CanReceive("mug"));
        Assert.False(layout.TryMove("mug#0", new() { Area = "cabinet", X = 0, Y = 8 }));
        state.Inventory["mug"] = 83;
        layout.Sync();
        Assert.True(layout.CanReceive("mug"));
    }

    private static GameState OfferState() => new()
    {
        Phase = GamePhase.CustomerServe,
        TodayQueue = new() { new CustomerVisit { VisitId = "visit", Kind = VisitKind.TradeSellToShop, OfferItemId = "thermos" } }
    };
}
