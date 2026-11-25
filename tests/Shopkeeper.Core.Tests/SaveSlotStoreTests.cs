using System.Text.Json;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class SaveSlotStoreTests
{
    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"shopkeeper_saves_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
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

    private static GameState MakeState(
        int day,
        int cash,
        GamePhase phase = GamePhase.MorningBriefing,
        string? customerName = null)
    {
        var state = new GameState
        {
            Day = day,
            Cash = cash,
            Phase = phase,
            WarehouseWidth = 6,
            WarehouseHeight = 5,
            NextItemSerial = 4
        };
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = "item_1",
            ItemId = "comic_book",
            X = 0,
            Y = 0,
            Width = 1,
            Height = 1
        });
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = "item_2",
            ItemId = "thermos",
            X = 1,
            Y = 0,
            Width = 1,
            Height = 2
        });
        state.CounterItem = new CounterItem
        {
            InstanceId = "item_3",
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        new EconomySystem().AddMemorial(state, "memorial_pocket_watch");
        if (phase == GamePhase.CustomerServe && !string.IsNullOrWhiteSpace(customerName))
        {
            state.TodayQueue.Add(new CustomerVisit
            {
                VisitId = "v1",
                CustomerId = "customer_oldman",
                DisplayName = customerName,
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq1_oldman_regular"
            });
            state.TodayQueue.Add(new CustomerVisit
            {
                VisitId = "v2",
                CustomerId = "customer_collector",
                DisplayName = "阿明",
                Kind = VisitKind.TradeBuyCategoryFromShop,
                RequestCategory = ItemCategory.Collectible
            });
            state.CurrentCustomerIndex = 0;
        }
        return state;
    }

    [Fact]
    public void ListSlots_WhenEmpty_ReturnsAutoPlusSixManualSlots()
    {
        var root = CreateTempDir();
        try
        {
            var store = new SaveSlotStore(Path.Combine(root, "saves"));
            var slots = store.ListSlots();

            Assert.Equal(SaveSlotStore.DefaultManualSlotCount + 1, slots.Count);
            Assert.True(slots[0].IsAutoSave);
            Assert.Equal(SaveSlotStore.AutoSaveSlotId, slots[0].SlotId);
            Assert.Equal(0, slots[0].SlotIndex);
            Assert.All(slots, s =>
            {
                Assert.False(s.HasSave);
                Assert.False(s.IsCorrupted);
                Assert.False(s.IsUsable);
                Assert.Null(s.Metadata);
            });

            for (int i = 1; i <= SaveSlotStore.DefaultManualSlotCount; i++)
            {
                Assert.False(slots[i].IsAutoSave);
                Assert.Equal(i, slots[i].SlotIndex);
                Assert.Equal($"slot_{i}", slots[i].SlotId);
            }

            Assert.Null(store.GetMostRecentSlot());
            Assert.False(store.HasAnyValidSave());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveAndLoad_MultipleManualSlotsAndAutoSlot_AreIsolatedAndPersistGridAndCounter()
    {
        var root = CreateTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero);
            var store = new SaveSlotStore(Path.Combine(root, "saves"), utcNowProvider: () => now);

            var autoState = MakeState(day: 2, cash: 140, phase: GamePhase.MorningBriefing);
            store.SaveAuto(autoState);

            now = now.AddMinutes(5);
            var slot1State = MakeState(day: 5, cash: 215, phase: GamePhase.CustomerServe, customerName: "周老伯");
            slot1State.PendingDeliveryItemIds.Add("enamel_mug");
            store.SaveManual(1, slot1State);

            now = now.AddMinutes(5);
            var slot4State = MakeState(day: 11, cash: 360, phase: GamePhase.ClosingSettlement);
            store.SaveManual(4, slot4State);

            var slots = store.ListSlots();
            Assert.True(slots[0].IsUsable);
            Assert.True(slots[1].IsUsable);
            Assert.False(slots[2].HasSave);
            Assert.True(slots[4].IsUsable);

            // Verify metadata extraction (2 warehouse + 1 counter + 1 pending = 4 stock)
            var slot1Meta = slots[1].Metadata!;
            Assert.Equal(5, slot1Meta.Day);
            Assert.Equal(215, slot1Meta.Cash);
            Assert.Equal(4, slot1Meta.StockCount);
            Assert.Equal(1, slot1Meta.MemorialCount);
            Assert.Equal(1, slot1Meta.CustomerIndex);
            Assert.Equal(2, slot1Meta.CustomerCount);
            Assert.Equal("周老伯", slot1Meta.CustomerName);

            // Most recent is slot_4
            var latest = store.GetMostRecentSlot();
            Assert.NotNull(latest);
            Assert.Equal("slot_4", latest!.SlotId);

            // Auto-save later updates auto slot without touching manual slots
            now = now.AddMinutes(10);
            store.SaveAuto(MakeState(day: 12, cash: 390, phase: GamePhase.MorningBriefing));
            Assert.Equal(SaveSlotStore.AutoSaveSlotId, store.GetMostRecentSlot()!.SlotId);

            // Reload each slot and verify complete isolation + exact grid & counter preservation
            var loadedAuto = store.LoadSlot(SaveSlotStore.AutoSaveSlotId);
            var loaded1 = store.LoadSlot("slot_1");
            var loaded4 = store.LoadSlot("slot_4");
            var loadedEmpty = store.LoadSlot("slot_3");

            Assert.NotNull(loadedAuto);
            Assert.Equal(12, loadedAuto!.Day);
            Assert.Equal(390, loadedAuto.Cash);

            Assert.NotNull(loaded1);
            Assert.Equal(5, loaded1!.Day);
            Assert.Equal(215, loaded1.Cash);
            Assert.Equal("周老伯", loaded1.CurrentVisit?.DisplayName);
            Assert.Equal(6, loaded1.WarehouseWidth);
            Assert.Equal(5, loaded1.WarehouseHeight);
            Assert.Equal(2, loaded1.WarehouseItems.Count);
            var thermos = Assert.Single(loaded1.WarehouseItems, w => w.InstanceId == "item_2");
            Assert.Equal(("thermos", 1, 0, 1, 2), (thermos.ItemId, thermos.X, thermos.Y, thermos.Width, thermos.Height));
            Assert.NotNull(loaded1.CounterItem);
            Assert.Equal(("item_3", "milk_candy", 1, 1),
                (loaded1.CounterItem!.InstanceId, loaded1.CounterItem.ItemId, loaded1.CounterItem.Width, loaded1.CounterItem.Height));
            Assert.Equal(new[] { "enamel_mug" }, loaded1.PendingDeliveryItemIds);

            Assert.NotNull(loaded4);
            Assert.Equal(11, loaded4!.Day);
            Assert.Equal(360, loaded4.Cash);
            Assert.Equal(GamePhase.ClosingSettlement, loaded4.Phase);

            Assert.Null(loadedEmpty);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void OverwriteAndDelete_UpdateSlotSummariesAndRejectInvalidSlotIds()
    {
        var root = CreateTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);
            var store = new SaveSlotStore(Path.Combine(root, "saves"), utcNowProvider: () => now);

            store.SaveManual(2, MakeState(day: 3, cash: 120));
            now = now.AddMinutes(1);
            store.SaveManual(2, MakeState(day: 9, cash: 280));

            var overwritten = store.LoadSlot("slot_2");
            Assert.NotNull(overwritten);
            Assert.Equal(9, overwritten!.Day);
            Assert.Equal(280, overwritten.Cash);

            Assert.True(store.DeleteSlot("slot_2"));
            Assert.False(store.DeleteSlot("slot_2"));
            Assert.Null(store.LoadSlot("slot_2"));
            Assert.False(store.HasAnyValidSave());

            Assert.Throws<ArgumentException>(() => store.SaveManual(SaveSlotStore.AutoSaveSlotId, MakeState(1, 100)));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SaveManual(0, MakeState(1, 100)));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SaveManual(7, MakeState(1, 100)));
            Assert.Throws<ArgumentException>(() => store.LoadSlot("slot_99"));
            Assert.Throws<ArgumentException>(() => store.DeleteSlot("../evil"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LegacySingleSaveMigration_MovesLegacyFileToSlot1AndDoesNotResurrectAfterDelete()
    {
        var root = CreateTempDir();
        try
        {
            var legacyPath = Path.Combine(root, "save.json");
            var savesDir = Path.Combine(root, "saves");
            SaveManager.SaveToFile(MakeState(day: 8, cash: 245, phase: GamePhase.MorningBriefing), legacyPath);

            var store = new SaveSlotStore(savesDir, legacySingleSavePath: legacyPath);
            var slots = store.ListSlots();

            Assert.True(slots[1].IsUsable);
            Assert.Equal(8, slots[1].Metadata!.Day);
            Assert.Equal(245, slots[1].Metadata!.Cash);
            Assert.Equal(3, slots[1].Metadata!.StockCount);
            Assert.False(File.Exists(legacyPath));
            Assert.True(File.Exists(legacyPath + ".bak"));

            // Deleting migrated slot_1 must stay deleted on subsequent scans
            Assert.True(store.DeleteSlot("slot_1"));
            Assert.False(store.ListSlots()[1].HasSave);
            Assert.Null(store.GetMostRecentSlot());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LegacyInventoryJsonMigration_PacksMultiCellItemsCleanlyWithoutOverlapAndHandlesOverflow()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var root = CreateTempDir();

        try
        {
            // Legacy v1/v2 save with Dictionary<string,int> Inventory and no WarehouseItems/CounterItem fields
            const string legacyJson = """
                {
                  "day": 7,
                  "phase": "MorningBriefing",
                  "cash": 210,
                  "inventory": {
                    "broken_radio": 1,
                    "stamp_album": 1,
                    "thermos": 2,
                    "flashlight": 2,
                    "enamel_mug": 3
                  },
                  "memorialIds": ["memorial_pocket_watch"]
                }
                """;

            // 1. Direct SaveManager.Deserialize with GameDataRepository
            var migratedDirect = SaveManager.Deserialize(legacyJson, repo);
            Assert.NotNull(migratedDirect);
            Assert.Equal(7, migratedDirect!.Day);
            Assert.Equal(210, migratedDirect.Cash);
            Assert.Equal(6, migratedDirect.WarehouseWidth);
            Assert.Equal(5, migratedDirect.WarehouseHeight);
            Assert.Equal(9, migratedDirect.WarehouseItems.Count);
            Assert.Null(migratedDirect.CounterItem);
            Assert.Empty(migratedDirect.PendingDeliveryItemIds);
            AssertNoGridOverlapsOrOutOfBounds(migratedDirect, repo);

            // Verify exact multi-cell footprints were applied
            Assert.Equal((2, 2), GetFootprintOf(migratedDirect, "broken_radio"));
            Assert.Equal((2, 2), GetFootprintOf(migratedDirect, "stamp_album"));
            Assert.Equal((1, 2), GetFootprintOf(migratedDirect, "thermos"));
            Assert.Equal((2, 1), GetFootprintOf(migratedDirect, "flashlight"));
            Assert.Equal((1, 1), GetFootprintOf(migratedDirect, "enamel_mug"));

            // 2. Legacy save migrated via SaveSlotStore (initially without data) then loaded via GameSession.LoadState
            var legacyFilePath = Path.Combine(root, "legacy_save.json");
            File.WriteAllText(legacyFilePath, legacyJson);
            var store = new SaveSlotStore(Path.Combine(root, "saves"), legacySingleSavePath: legacyFilePath);

            var slots = store.ListSlots();
            Assert.True(slots[1].IsUsable);
            Assert.Equal(9, slots[1].Metadata!.StockCount);

            var loadedWithoutData = store.LoadSlot("slot_1");
            Assert.NotNull(loadedWithoutData);

            var session = new GameSession(repo);
            session.LoadState(loadedWithoutData!);
            Assert.Equal(9, session.State.TotalOwnedItemCount);
            Assert.Equal(9, session.State.WarehouseItems.Count);
            AssertNoGridOverlapsOrOutOfBounds(session.State, repo);

            // Adding a new item after reload must produce a brand-new non-colliding InstanceId
            var existingIds = session.State.WarehouseItems.Select(w => w.InstanceId).ToHashSet(StringComparer.Ordinal);
            var addRes = session.Economy.TryAddItemToWarehouse(session.State, repo, "comic_book", out var newItem);
            Assert.True(addRes.Success);
            Assert.NotNull(newItem);
            Assert.DoesNotContain(newItem!.InstanceId, existingIds);

            // 3. Overflow legacy save: 10 x 2x2 broken_radio = 40 cells > 30-cell 6x5 grid -> zero loss!
            const string overflowLegacyJson = """
                {
                  "day": 12,
                  "phase": "MorningBriefing",
                  "cash": 320,
                  "inventory": {
                    "broken_radio": 10
                  }
                }
                """;

            var overflowState = SaveManager.Deserialize(overflowLegacyJson, repo);
            Assert.NotNull(overflowState);
            Assert.Equal(10, overflowState!.TotalOwnedItemCount);
            AssertNoGridOverlapsOrOutOfBounds(overflowState, repo);
            Assert.True(overflowState.WarehouseItems.Count <= 6); // At most 6 2x2 blocks fit in 6x5
            Assert.NotEmpty(overflowState.PendingDeliveryItemIds);

            // Loading into session and discarding a 2x2 warehouse item auto-drains a pending broken_radio
            var overflowSession = new GameSession(repo);
            overflowSession.LoadState(overflowState);
            int pendingBefore = overflowSession.State.PendingDeliveryItemIds.Count;
            var toDiscard = overflowSession.State.WarehouseItems[0].InstanceId;
            var discardRes = overflowSession.DiscardWarehouseItem(toDiscard);
            Assert.True(discardRes.Success);
            Assert.Equal(pendingBefore - 1, overflowSession.State.PendingDeliveryItemIds.Count);
            AssertNoGridOverlapsOrOutOfBounds(overflowSession.State, repo);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CorruptSlotFile_IsIsolatedWithoutCrashingOtherSlots()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var store = new SaveSlotStore(savesDir);

            store.SaveManual(1, MakeState(day: 4, cash: 190));
            File.WriteAllText(store.GetSlotFilePath("slot_2"), "{broken json!!!");
            File.WriteAllText(store.GetSlotFilePath("slot_3"), "{}");

            // Also verify raw legacy GameState dropped directly into slot_4 is readable
            SaveManager.SaveToFile(MakeState(day: 6, cash: 210), store.GetSlotFilePath("slot_4"));

            var slots = store.ListSlots();
            Assert.True(slots[1].IsUsable);

            Assert.True(slots[2].HasSave);
            Assert.True(slots[2].IsCorrupted);
            Assert.False(slots[2].IsUsable);
            Assert.Null(store.LoadSlot("slot_2"));

            Assert.True(slots[3].HasSave);
            Assert.True(slots[3].IsCorrupted);
            Assert.Null(store.LoadSlot("slot_3"));

            Assert.True(slots[4].IsUsable);
            Assert.Equal(6, slots[4].Metadata!.Day);
            Assert.Equal(210, store.LoadSlot("slot_4")!.Cash);

            // Corrupted slot can be deleted cleanly
            Assert.True(store.DeleteSlot("slot_2"));
            Assert.False(store.ListSlots()[2].HasSave);
            Assert.False(store.ListSlots()[2].IsCorrupted);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MemorialVault_RoundTripsAndMigratesLegacyV2AndV3SavesWithoutOccupyingWarehouse()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var root = CreateTempDir();

        try
        {
            // 1. v4 SaveSlotStore round-trip: MemorialItems preserved separately, StockCount excludes memorials
            Assert.Equal(4, SaveSlotFile.CurrentVersion);
            var store = new SaveSlotStore(Path.Combine(root, "v4_saves"));
            var v4State = MakeState(day: 14, cash: 275, phase: GamePhase.MorningBriefing);
            new EconomySystem().AddMemorial(v4State, "memorial_teacup");
            var summary = store.SaveManual(1, v4State);

            Assert.Equal(3, summary.Metadata!.StockCount);    // 2 warehouse + 1 counter (excludes 2 memorials)
            Assert.Equal(2, summary.Metadata!.MemorialCount); // separate memorial vault count
            Assert.Equal(3, v4State.TotalOwnedItemCount);

            var reloadedV4 = store.LoadSlot("slot_1", repo);
            Assert.NotNull(reloadedV4);
            Assert.Equal(2, reloadedV4!.MemorialItems.Count);
            Assert.Contains(reloadedV4.MemorialItems, m => m.ItemId == "memorial_pocket_watch" && m.AcquiredDay == 14);
            Assert.Contains(reloadedV4.MemorialItems, m => m.ItemId == "memorial_teacup" && m.AcquiredDay == 14);
            Assert.Equal(3, reloadedV4.TotalOwnedItemCount);
            AssertNoGridOverlapsOrOutOfBounds(reloadedV4, repo);

            // 2. Legacy v2 JSON save with memorial inside "inventory" AND legacy "memorialIds" array
            const string legacyV2Json = """
                {
                  "day": 15,
                  "phase": "MorningBriefing",
                  "cash": 190,
                  "inventory": {
                    "enamel_mug": 1,
                    "memorial_pocket_watch": 1
                  },
                  "memorialIds": ["memorial_teacup"]
                }
                """;

            var migratedV2Direct = SaveManager.Deserialize(legacyV2Json, repo);
            Assert.NotNull(migratedV2Direct);
            Assert.Equal(2, migratedV2Direct!.MemorialItems.Count);
            Assert.Contains("memorial_pocket_watch", migratedV2Direct.MemorialIds);
            Assert.Contains("memorial_teacup", migratedV2Direct.MemorialIds);
            Assert.Single(migratedV2Direct.WarehouseItems);
            Assert.Equal("enamel_mug", migratedV2Direct.WarehouseItems[0].ItemId);
            Assert.Null(migratedV2Direct.CounterItem);
            Assert.Empty(migratedV2Direct.PendingDeliveryItemIds);
            Assert.Equal(1, migratedV2Direct.TotalOwnedItemCount);
            AssertNoGridOverlapsOrOutOfBounds(migratedV2Direct, repo);

            // Also verify v2 migration via SaveSlotStore (initial scan with data: null) followed by GameSession.LoadState
            var legacyFile = Path.Combine(root, "legacy_v2_mem.json");
            File.WriteAllText(legacyFile, legacyV2Json);
            var legacyStore = new SaveSlotStore(Path.Combine(root, "v2_migrated_saves"), legacySingleSavePath: legacyFile);
            var loadedRaw = legacyStore.LoadSlot("slot_1");
            Assert.NotNull(loadedRaw);
            var sessionV2 = new GameSession(repo);
            sessionV2.LoadState(loadedRaw!);
            Assert.Equal(2, sessionV2.State.MemorialItems.Count);
            Assert.Single(sessionV2.State.WarehouseItems);
            Assert.Equal("enamel_mug", sessionV2.State.WarehouseItems[0].ItemId);
            Assert.Equal(1, sessionV2.Economy.GetOccupiedCellCount(sessionV2.State));
            Assert.Null(sessionV2.State.CounterItem);

            // 3. Earlier v3 save where memorial items were misplaced in WarehouseItems, CounterItem, and PendingDeliveryItemIds
            var v3WarehouseEntries = new List<object>
            {
                new { instanceId = "item_1", itemId = "memorial_pocket_watch", x = 0, y = 0, width = 1, height = 1 }
            };
            int serial = 2;
            for (int y = 0; y < 5; y++)
            {
                for (int x = 0; x < 6; x++)
                {
                    if (x == 0 && y == 0) continue;
                    v3WarehouseEntries.Add(new { instanceId = $"item_{serial++}", itemId = "enamel_mug", x, y, width = 1, height = 1 });
                }
            }

            var v3Payload = new
            {
                day = 16,
                phase = "MorningBriefing",
                cash = 240,
                warehouseWidth = 6,
                warehouseHeight = 5,
                warehouseItems = v3WarehouseEntries,
                counterItem = new { instanceId = $"item_{serial++}", itemId = "memorial_teacup", width = 1, height = 1 },
                pendingDeliveryItemIds = new[] { "memorial_pocket_watch", "milk_candy" },
                nextItemSerial = serial
            };
            var v3Json = JsonSerializer.Serialize(v3Payload);

            var migratedV3 = SaveManager.Deserialize(v3Json, repo);
            Assert.NotNull(migratedV3);
            var sessionV3 = new GameSession(repo);
            sessionV3.LoadState(migratedV3!);

            // Both memorials migrated into separate MemorialItems (deduplicated -> 2), CounterItem freed,
            // misplaced warehouse memorial removed, and waiting milk_candy drained into freed (0,0) cell!
            Assert.Equal(2, sessionV3.State.MemorialItems.Count);
            Assert.Contains("memorial_pocket_watch", sessionV3.State.MemorialIds);
            Assert.Contains("memorial_teacup", sessionV3.State.MemorialIds);
            Assert.Null(sessionV3.State.CounterItem);
            Assert.Empty(sessionV3.State.PendingDeliveryItemIds);
            Assert.DoesNotContain(sessionV3.State.WarehouseItems, w => sessionV3.Economy.IsMemorialStorageItem(repo, w.ItemId));
            Assert.Contains(sessionV3.State.WarehouseItems, w => w.ItemId == "milk_candy");
            Assert.Equal(30, sessionV3.State.WarehouseItems.Count);
            Assert.Equal(30, sessionV3.Economy.GetOccupiedCellCount(sessionV3.State));
            AssertNoGridOverlapsOrOutOfBounds(sessionV3.State, repo);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static (int W, int H) GetFootprintOf(GameState state, string itemId)
    {
        var item = state.WarehouseItems.First(w => w.ItemId == itemId);
        return (item.Width, item.Height);
    }

    private static void AssertNoGridOverlapsOrOutOfBounds(GameState state, GameDataRepository repo)
    {
        var occupied = new HashSet<(int X, int Y)>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        if (state.CounterItem is not null)
        {
            Assert.True(seenIds.Add(state.CounterItem.InstanceId));
        }

        foreach (var item in state.WarehouseItems)
        {
            Assert.False(string.IsNullOrWhiteSpace(item.InstanceId));
            Assert.True(seenIds.Add(item.InstanceId), $"Duplicate instanceId '{item.InstanceId}'.");
            var def = repo.GetItem(item.ItemId);
            Assert.NotNull(def);
            Assert.Equal(def!.GridWidth, item.Width);
            Assert.Equal(def.GridHeight, item.Height);
            Assert.True(item.X >= 0 && item.Y >= 0);
            Assert.True(item.X + item.Width <= state.WarehouseWidth);
            Assert.True(item.Y + item.Height <= state.WarehouseHeight);

            for (int dy = 0; dy < item.Height; dy++)
            {
                for (int dx = 0; dx < item.Width; dx++)
                {
                    Assert.True(occupied.Add((item.X + dx, item.Y + dy)),
                        $"Overlap at cell ({item.X + dx}, {item.Y + dy}) for '{item.ItemId}'.");
                }
            }
        }
    }
}
