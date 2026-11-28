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
            state.DayQuota = 2;
            state.TodayLedger.CustomersServed = 0;
            state.CurrentVisit = new CustomerVisit
            {
                VisitId = "v1",
                QueueSlot = 1,
                CustomerId = "customer_oldman",
                DisplayName = customerName,
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq1_oldman_regular"
            };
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
            var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
            var loadedAuto = store.LoadSlot(SaveSlotStore.AutoSaveSlotId, repo);
            var loaded1 = store.LoadSlot("slot_1", repo);
            var loaded4 = store.LoadSlot("slot_4", repo);
            var loadedEmpty = store.LoadSlot("slot_3", repo);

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
    public void SaveSlotStore_RejectsPreV5FutureMissingVersionAndRawGameStateFiles()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var store = new SaveSlotStore(savesDir);
            var validState = MakeState(day: 8, cash: 245, phase: GamePhase.MorningBriefing);

            // Valid v5 save in slot_1
            store.SaveManual(1, validState);

            // Explicit incompatible versions (v1..v4, v0, v6, v99)
            int[] rejectedVersions = [0, 1, 2, 3, 4, 6, 99];
            var stateJson = SaveManager.Serialize(validState);
            foreach (var badVersion in rejectedVersions)
            {
                var payload = $"{{\"Version\": {badVersion}, \"State\": {stateJson}}}";
                File.WriteAllText(store.GetSlotFilePath("slot_2"), payload);

                var summary = store.GetSlot("slot_2");
                Assert.True(summary.HasSave);
                Assert.True(summary.IsCorrupted);
                Assert.True(summary.IsIncompatibleVersion);
                Assert.False(summary.IsUsable);
                Assert.Null(summary.Metadata);
                Assert.Null(store.LoadSlot("slot_2"));
            }

            // Missing Version field on wrapped State object -> rejected
            File.WriteAllText(store.GetSlotFilePath("slot_3"), $"{{\"State\": {stateJson}}}");
            var missingVersionSlot = store.GetSlot("slot_3");
            Assert.True(missingVersionSlot.HasSave);
            Assert.True(missingVersionSlot.IsCorrupted);
            Assert.False(missingVersionSlot.IsIncompatibleVersion);
            Assert.False(missingVersionSlot.IsUsable);
            Assert.Null(store.LoadSlot("slot_3"));

            // Raw v1 GameState JSON without Version/State envelope -> rejected
            SaveManager.SaveToFile(validState, store.GetSlotFilePath("slot_4"));
            var rawV1Slot = store.GetSlot("slot_4");
            Assert.True(rawV1Slot.HasSave);
            Assert.True(rawV1Slot.IsCorrupted);
            Assert.False(rawV1Slot.IsUsable);
            Assert.Null(store.LoadSlot("slot_4"));

            // Non-numeric Version field -> rejected
            File.WriteAllText(store.GetSlotFilePath("slot_5"), $"{{\"Version\": \"5\", \"State\": {stateJson}}}");
            Assert.True(store.GetSlot("slot_5").IsCorrupted);
            Assert.Null(store.LoadSlot("slot_5"));

            // Most recent usable slot ignores all rejected slots and resolves to slot_1
            var latest = store.GetMostRecentSlot();
            Assert.NotNull(latest);
            Assert.Equal("slot_1", latest!.SlotId);

            // Rejected slot can be cleanly overwritten with a valid v5 save
            store.SaveManual(2, MakeState(day: 12, cash: 310));
            var overwritten = store.GetSlot("slot_2");
            Assert.True(overwritten.IsUsable);
            Assert.False(overwritten.IsCorrupted);
            Assert.False(overwritten.IsIncompatibleVersion);
            Assert.Equal(310, store.LoadSlot("slot_2")!.Cash);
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

            // Raw unwrapped GameState (v1 format) is strictly rejected under v5 gate
            Assert.True(slots[4].HasSave);
            Assert.True(slots[4].IsCorrupted);
            Assert.False(slots[4].IsUsable);
            Assert.Null(store.LoadSlot("slot_4"));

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
    public void MemorialVault_RoundTripsInV5WithoutOccupyingWarehouse()
    {
        var repo = GameDataRepository.LoadFromDirectory(LocateDataDir());
        var root = CreateTempDir();

        try
        {
            Assert.Equal(5, SaveSlotFile.CurrentVersion);
            var store = new SaveSlotStore(Path.Combine(root, "v5_saves"));
            var v5State = MakeState(day: 14, cash: 275, phase: GamePhase.MorningBriefing);
            new EconomySystem().AddMemorial(v5State, "memorial_teacup");
            var summary = store.SaveManual(1, v5State);

            Assert.Equal(3, summary.Metadata!.StockCount);    // 2 warehouse + 1 counter (excludes 2 memorials)
            Assert.Equal(2, summary.Metadata!.MemorialCount); // separate memorial vault count
            Assert.Equal(3, v5State.TotalOwnedItemCount);

            using (var doc = JsonDocument.Parse(File.ReadAllText(store.GetSlotFilePath("slot_1"))))
            {
                Assert.Equal(5, doc.RootElement.GetProperty("Version").GetInt32());
            }

            var reloadedV5 = store.LoadSlot("slot_1", repo);
            Assert.NotNull(reloadedV5);
            Assert.Equal(2, reloadedV5!.MemorialItems.Count);
            Assert.Contains(reloadedV5.MemorialItems, m => m.ItemId == "memorial_pocket_watch" && m.AcquiredDay == 14);
            Assert.Contains(reloadedV5.MemorialItems, m => m.ItemId == "memorial_teacup" && m.AcquiredDay == 14);
            Assert.Equal(3, reloadedV5.TotalOwnedItemCount);
            AssertNoGridOverlapsOrOutOfBounds(reloadedV5, repo);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
