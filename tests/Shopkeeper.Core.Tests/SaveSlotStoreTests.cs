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
            Width = 2,
            Height = 1
        });
        state.WarehouseItems.Add(new WarehouseItem
        {
            InstanceId = "item_2",
            ItemId = "thermos",
            X = 2,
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
        new EconomySystem().AddMemorial(state, "memorial_snow_globe");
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
                DialogueId = "sq1_day2"
            };
        }
        return state;
    }

    [Fact]
    public void SaveSnapshot_PersistsCapturedStateAfterLiveStateChanges()
    {
        var root = CreateTempDir();
        try
        {
            var store = new SaveSlotStore(root);
            var state = MakeState(day: 3, cash: 220, GamePhase.CustomerServe, customerName: "老客");
            state.StoragePlacements["item_1"] = new StoragePlacement { X = 2 };
            state.ActiveCommissions.Add(new ActiveCommission { RecipeId = "recipe", DueDay = 5 });
            state.Story.SetFlag("visited", 1, day: 3);
            state.Story.RecordEventVisit("event", 3);
            state.LedgerHistory.Add(new DailyLedger { CompletedCommissionOutputs = { "output" } });
            state.TodayVisitedCustomerIds.Add("customer_oldman");
            state.EnsureNormalized();

            string captured = SaveManager.Serialize(state);
            var snapshot = state.CreateSaveSnapshot();
            var summary = store.DescribeSave("slot_1", snapshot, 20);

            state.Cash = 5;
            state.StoragePlacements["item_1"].X++;
            state.WarehouseItems[0].X++;
            state.CounterItem!.Width++;
            state.MemorialItems[0].AcquiredDay++;
            state.ActiveCommissions[0].Claimed = true;
            state.Story.ClearFlag("visited");
            state.Story.RecordEventVisit("event", 4);
            state.LedgerHistory[0].CompletedCommissionOutputs.Clear();
            state.TodayLedger.CustomersServed++;
            state.TodayVisitedCustomerIds.Clear();
            state.CurrentVisit!.QueueSlot++;

            Assert.Equal(captured, SaveManager.Serialize(snapshot));
            store.WriteSnapshotAtomic(snapshot, summary, 20, overwrite: false);

            var newerSummary = store.DescribeSave("slot_1", state, 20);
            Assert.Throws<IOException>(() => store.WriteSnapshotAtomic(state, newerSummary, 20, overwrite: false));

            var reopenedStore = new SaveSlotStore(root);
            Assert.Equal(220, reopenedStore.GetSlot("slot_1").Metadata!.Cash);
            Assert.Equal(captured, SaveManager.Serialize(reopenedStore.LoadSlot("slot_1")!));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ListSlots_WhenEmpty_ReturnsAutoQuickAndSixManualSlots()
    {
        var root = CreateTempDir();
        try
        {
            var store = new SaveSlotStore(Path.Combine(root, "saves"));
            var slots = store.ListSlots();

            Assert.Equal(SaveSlotStore.DefaultManualSlotCount + 2, slots.Count);
            Assert.True(slots[0].IsAutoSave);
            Assert.False(slots[0].IsQuickSave);
            Assert.Equal(SaveSlotKind.Auto, slots[0].Kind);
            Assert.Equal(SaveSlotStore.AutoSaveSlotId, slots[0].SlotId);
            Assert.Equal(0, slots[0].SlotIndex);

            Assert.False(slots[1].IsAutoSave);
            Assert.True(slots[1].IsQuickSave);
            Assert.Equal(SaveSlotKind.Quick, slots[1].Kind);
            Assert.Equal(SaveSlotStore.QuickSaveSlotId, slots[1].SlotId);
            Assert.Equal(SaveSlotStore.QuickSaveSlotIndex, slots[1].SlotIndex);

            Assert.All(slots, s =>
            {
                Assert.False(s.HasSave);
                Assert.False(s.IsCorrupted);
                Assert.False(s.IsUsable);
                Assert.Null(s.Metadata);
            });

            for (int i = 1; i <= SaveSlotStore.DefaultManualSlotCount; i++)
            {
                var manual = slots[i + 1];
                Assert.False(manual.IsAutoSave);
                Assert.False(manual.IsQuickSave);
                Assert.Equal(SaveSlotKind.Manual, manual.Kind);
                Assert.Equal(i, manual.SlotIndex);
                Assert.Equal($"slot_{i}", manual.SlotId);
            }

            Assert.Null(store.GetMostRecentSlot());
            Assert.Null(store.ResolveQuickLoadSlot());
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
            Assert.True(slots.Single(s => s.SlotId == SaveSlotStore.AutoSaveSlotId).IsUsable);
            Assert.False(slots.Single(s => s.SlotId == SaveSlotStore.QuickSaveSlotId).HasSave);
            Assert.True(slots.Single(s => s.SlotId == "slot_1").IsUsable);
            Assert.False(slots.Single(s => s.SlotId == "slot_2").HasSave);
            Assert.True(slots.Single(s => s.SlotId == "slot_4").IsUsable);

            // Verify metadata extraction (2 warehouse + 1 counter + 1 pending = 4 stock)
            var slot1Meta = slots.Single(s => s.SlotId == "slot_1").Metadata!;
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
            Assert.Equal("纪叔", loaded1.CurrentVisit?.DisplayName);
            Assert.Equal(6, loaded1.WarehouseWidth);
            Assert.Equal(5, loaded1.WarehouseHeight);
            Assert.Equal(2, loaded1.WarehouseItems.Count);
            var thermos = Assert.Single(loaded1.WarehouseItems, w => w.InstanceId == "item_2");
            Assert.Equal(("thermos", 2, 0, 1, 2), (thermos.ItemId, thermos.X, thermos.Y, thermos.Width, thermos.Height));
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
            Assert.Throws<ArgumentException>(() => store.SaveManual(SaveSlotStore.QuickSaveSlotId, MakeState(1, 100)));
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
            Assert.True(slots.Single(s => s.SlotId == "slot_1").IsUsable);

            var slot2 = slots.Single(s => s.SlotId == "slot_2");
            Assert.True(slot2.HasSave);
            Assert.True(slot2.IsCorrupted);
            Assert.False(slot2.IsUsable);
            Assert.Null(store.LoadSlot("slot_2"));

            var slot3 = slots.Single(s => s.SlotId == "slot_3");
            Assert.True(slot3.HasSave);
            Assert.True(slot3.IsCorrupted);
            Assert.Null(store.LoadSlot("slot_3"));

            // Raw unwrapped GameState (v1 format) is strictly rejected under v5 gate
            var slot4 = slots.Single(s => s.SlotId == "slot_4");
            Assert.True(slot4.HasSave);
            Assert.True(slot4.IsCorrupted);
            Assert.False(slot4.IsUsable);
            Assert.Null(store.LoadSlot("slot_4"));

            // Corrupted slot can be deleted cleanly
            Assert.True(store.DeleteSlot("slot_2"));
            Assert.False(store.ListSlots().Single(s => s.SlotId == "slot_2").HasSave);
            Assert.False(store.ListSlots().Single(s => s.SlotId == "slot_2").IsCorrupted);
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
            new EconomySystem().AddMemorial(v5State, "simin_essay");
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
            Assert.Contains(reloadedV5.MemorialItems, m => m.ItemId == "memorial_snow_globe" && m.AcquiredDay == 14);
            Assert.Contains(reloadedV5.MemorialItems, m => m.ItemId == "simin_essay" && m.AcquiredDay == 14);
            Assert.Equal(3, reloadedV5.TotalOwnedItemCount);
            AssertNoGridOverlapsOrOutOfBounds(reloadedV5, repo);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ListSlots_UsesSummaryCache_AndInvalidatesOnExternalDiskChange()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var now = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
            var writerStore = new SaveSlotStore(savesDir, utcNowProvider: () => now);

            var state1 = MakeState(day: 4, cash: 195, phase: GamePhase.CustomerServe);
            state1.Period = DayPeriod.Afternoon;
            state1.Moment = PhaseMoment.During;
            writerStore.SaveManual(1, state1);

            // Saving populates the cache directly: subsequent ListSlots calls perform zero disk reads.
            Assert.Equal(0, writerStore.SummaryDiskReadCount);
            var cachedSlots = writerStore.ListSlots();
            Assert.Equal(0, writerStore.SummaryDiskReadCount);
            Assert.Equal(DayPeriod.Afternoon, cachedSlots.Single(s => s.SlotId == "slot_1").Metadata!.Period);
            Assert.Equal(PhaseMoment.During, cachedSlots.Single(s => s.SlotId == "slot_1").Metadata!.Moment);

            // A fresh store reads the existing slot once from disk, then serves subsequent calls from cache.
            var readerStore = new SaveSlotStore(savesDir);
            var firstRead = readerStore.ListSlots();
            Assert.Equal(1, readerStore.SummaryDiskReadCount);
            Assert.Equal(195, firstRead.Single(s => s.SlotId == "slot_1").Metadata!.Cash);
            Assert.Equal(DayPeriod.Afternoon, firstRead.Single(s => s.SlotId == "slot_1").Metadata!.Period);

            var secondRead = readerStore.ListSlots();
            var thirdRead = readerStore.ListSlots();
            Assert.Equal(1, readerStore.SummaryDiskReadCount);
            Assert.Equal(195, secondRead.Single(s => s.SlotId == "slot_1").Metadata!.Cash);
            Assert.Equal(195, thirdRead.Single(s => s.SlotId == "slot_1").Metadata!.Cash);

            // External disk write invalidates the cached summary via length/mtime check.
            var state2 = MakeState(day: 9, cash: 410, phase: GamePhase.AfterHours);
            state2.Period = DayPeriod.Night;
            state2.Moment = PhaseMoment.After;
            now = now.AddMinutes(5);
            writerStore.SaveManual(1, state2);
            File.SetLastWriteTimeUtc(readerStore.GetSlotFilePath("slot_1"), DateTime.UtcNow.AddSeconds(5));

            var afterExternalWrite = readerStore.ListSlots();
            Assert.Equal(2, readerStore.SummaryDiskReadCount);
            Assert.Equal(9, afterExternalWrite.Single(s => s.SlotId == "slot_1").Metadata!.Day);
            Assert.Equal(410, afterExternalWrite.Single(s => s.SlotId == "slot_1").Metadata!.Cash);
            Assert.Equal(DayPeriod.Night, afterExternalWrite.Single(s => s.SlotId == "slot_1").Metadata!.Period);
            Assert.Equal(PhaseMoment.After, afterExternalWrite.Single(s => s.SlotId == "slot_1").Metadata!.Moment);

            // External file deletion invalidates cache back to empty.
            File.Delete(readerStore.GetSlotFilePath("slot_1"));
            var afterDelete = readerStore.ListSlots();
            Assert.False(afterDelete.Single(s => s.SlotId == "slot_1").HasSave);
            Assert.Null(afterDelete.Single(s => s.SlotId == "slot_1").Metadata);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PreparedEnvelope_ProducesCompactJson_AndFastReadHandlesMetadataOmittedFallback()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var store = new SaveSlotStore(savesDir);
            var state = MakeState(day: 7, cash: 275, phase: GamePhase.CustomerServe);
            state.Period = DayPeriod.Closing;
            state.Moment = PhaseMoment.Before;

            var prepared = store.PrepareManual(2, state, totalDays: 20);
            Assert.DoesNotContain('\n', prepared.Json);
            Assert.Equal("slot_2", prepared.SlotId);
            Assert.Equal(DayPeriod.Closing, prepared.Summary.Metadata!.Period);
            Assert.Equal(PhaseMoment.Before, prepared.Summary.Metadata!.Moment);

            // DeserializeEnvelopeJson supports zero-disk-wait load directly from an in-memory snapshot.
            var fromSnapshot = SaveSlotStore.DeserializeEnvelopeJson(prepared.Json);
            Assert.NotNull(fromSnapshot);
            Assert.Equal(7, fromSnapshot!.Day);
            Assert.Equal(275, fromSnapshot.Cash);
            Assert.Equal(DayPeriod.Closing, fromSnapshot.Period);
            Assert.Equal(PhaseMoment.Before, fromSnapshot.Moment);

            store.WritePreparedAtomic(prepared);
            Assert.Equal(275, store.LoadSlot("slot_2")!.Cash);

            // Hand-authored v5 file omitting Metadata falls back cleanly to State deserialization.
            var stateJson = SaveManager.Serialize(state);
            File.WriteAllText(store.GetSlotFilePath("slot_3"), $"{{\"Version\":5,\"State\":{stateJson}}}");
            var fallbackSummary = store.GetSlot("slot_3");
            Assert.True(fallbackSummary.IsUsable);
            Assert.Equal(7, fallbackSummary.Metadata!.Day);
            Assert.Equal(275, fallbackSummary.Metadata!.Cash);
            Assert.Equal(DayPeriod.Closing, fallbackSummary.Metadata!.Period);
            Assert.Equal(PhaseMoment.Before, fallbackSummary.Metadata!.Moment);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveQuick_IsolatesFromAutoAndManualSlots_AndRoundTripsState()
    {
        var root = CreateTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
            var store = new SaveSlotStore(Path.Combine(root, "saves"), utcNowProvider: () => now);

            store.SaveAuto(MakeState(day: 2, cash: 140, phase: GamePhase.MorningBriefing));
            now = now.AddMinutes(3);
            store.SaveManual(1, MakeState(day: 4, cash: 210, phase: GamePhase.CustomerServe));
            now = now.AddMinutes(3);

            var quickState = MakeState(day: 5, cash: 295, phase: GamePhase.CustomerServe, customerName: "杜子隐");
            quickState.Period = DayPeriod.Afternoon;
            quickState.Moment = PhaseMoment.During;
            var quickSummary = store.SaveQuick(quickState);

            Assert.Equal(SaveSlotStore.QuickSaveSlotId, quickSummary.SlotId);
            Assert.Equal(SaveSlotStore.QuickSaveSlotIndex, quickSummary.SlotIndex);
            Assert.True(quickSummary.IsQuickSave);
            Assert.False(quickSummary.IsAutoSave);
            Assert.True(quickSummary.IsSpecialSlot);
            Assert.Equal(SaveSlotKind.Quick, quickSummary.Kind);
            Assert.True(quickSummary.Metadata!.IsQuickSave);
            Assert.False(quickSummary.Metadata.IsAutoSave);

            // Auto & manual slots remain untouched
            Assert.Equal(140, store.LoadSlot(SaveSlotStore.AutoSaveSlotId)!.Cash);
            Assert.Equal(210, store.LoadSlot("slot_1")!.Cash);

            var loadedQuick = store.LoadSlot(SaveSlotStore.QuickSaveSlotId);
            Assert.NotNull(loadedQuick);
            Assert.Equal(5, loadedQuick!.Day);
            Assert.Equal(295, loadedQuick.Cash);
            Assert.Equal(DayPeriod.Afternoon, loadedQuick.Period);
            Assert.Equal(PhaseMoment.During, loadedQuick.Moment);

            // Most recent resolves to quick (newest timestamp)
            Assert.Equal(SaveSlotStore.QuickSaveSlotId, store.GetMostRecentSlot()!.SlotId);

            // Tie-breaker prefers Quick over Manual and Auto on identical timestamp
            store.SaveManual(2, MakeState(day: 6, cash: 330));
            Assert.Equal(SaveSlotStore.QuickSaveSlotId, store.GetMostRecentSlot()!.SlotId);

            // Delete quick slot leaves auto & manual intact
            Assert.True(store.DeleteSlot(SaveSlotStore.QuickSaveSlotId));
            Assert.False(store.DeleteSlot(SaveSlotStore.QuickSaveSlotId));
            Assert.Null(store.LoadSlot(SaveSlotStore.QuickSaveSlotId));
            Assert.Equal(140, store.LoadSlot(SaveSlotStore.AutoSaveSlotId)!.Cash);
            Assert.Equal(210, store.LoadSlot("slot_1")!.Cash);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveQuickLoadSlot_ReturnsOnlyUsableQuickSlot_AndNullWhenMissingOrCorrupted()
    {
        var root = CreateTempDir();
        try
        {
            var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
            var store = new SaveSlotStore(Path.Combine(root, "saves"), utcNowProvider: () => now);

            // Even with valid auto and manual saves, ResolveQuickLoadSlot must return null when quick is absent.
            store.SaveAuto(MakeState(day: 2, cash: 150));
            now = now.AddMinutes(5);
            store.SaveManual(1, MakeState(day: 4, cash: 260));
            Assert.Null(store.ResolveQuickLoadSlot());
            Assert.Null(SaveSlotStore.ResolveQuickLoadSlot(store.ListSlots()));

            // Once quick is saved, ResolveQuickLoadSlot returns quick even if a newer manual save is written later.
            now = now.AddMinutes(5);
            store.SaveQuick(MakeState(day: 3, cash: 185));
            now = now.AddMinutes(5);
            store.SaveManual(2, MakeState(day: 8, cash: 400));

            var resolved = store.ResolveQuickLoadSlot();
            Assert.NotNull(resolved);
            Assert.Equal(SaveSlotStore.QuickSaveSlotId, resolved!.SlotId);
            Assert.Equal(185, resolved.Metadata!.Cash);
            Assert.Equal("slot_2", store.GetMostRecentSlot()!.SlotId);

            // Corrupted quick file -> ResolveQuickLoadSlot returns null (does NOT fall back to auto/manual).
            File.WriteAllText(store.GetSlotFilePath(SaveSlotStore.QuickSaveSlotId), "{corrupt!!!");
            File.SetLastWriteTimeUtc(store.GetSlotFilePath(SaveSlotStore.QuickSaveSlotId), DateTime.UtcNow.AddSeconds(5));
            var quickInfo = store.GetSlot(SaveSlotStore.QuickSaveSlotId);
            Assert.True(quickInfo.HasSave);
            Assert.True(quickInfo.IsCorrupted);
            Assert.False(quickInfo.IsUsable);
            Assert.Null(store.ResolveQuickLoadSlot());
            Assert.Null(SaveSlotStore.ResolveQuickLoadSlot(store.ListSlots()));

            // Incompatible version in quick.json -> rejected and returns null.
            var stateJson = SaveManager.Serialize(MakeState(day: 4, cash: 200));
            File.WriteAllText(store.GetSlotFilePath(SaveSlotStore.QuickSaveSlotId), $"{{\"Version\":4,\"State\":{stateJson}}}");
            File.SetLastWriteTimeUtc(store.GetSlotFilePath(SaveSlotStore.QuickSaveSlotId), DateTime.UtcNow.AddSeconds(10));
            var badVersionQuick = store.GetSlot(SaveSlotStore.QuickSaveSlotId);
            Assert.True(badVersionQuick.IsIncompatibleVersion);
            Assert.False(badVersionQuick.IsUsable);
            Assert.Null(store.ResolveQuickLoadSlot());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void QuickSlot_UsesSummaryCache_AndInvalidatesOnExternalDiskChange()
    {
        var root = CreateTempDir();
        try
        {
            var savesDir = Path.Combine(root, "saves");
            var writer = new SaveSlotStore(savesDir);
            writer.SaveQuick(MakeState(day: 3, cash: 175));
            Assert.Equal(0, writer.SummaryDiskReadCount);
            Assert.Equal(175, writer.ResolveQuickLoadSlot()!.Metadata!.Cash);
            Assert.Equal(0, writer.SummaryDiskReadCount);

            var reader = new SaveSlotStore(savesDir);
            Assert.Equal(175, reader.ResolveQuickLoadSlot()!.Metadata!.Cash);
            Assert.Equal(1, reader.SummaryDiskReadCount);
            Assert.Equal(175, reader.ResolveQuickLoadSlot()!.Metadata!.Cash);
            Assert.Equal(1, reader.SummaryDiskReadCount);

            writer.SaveQuick(MakeState(day: 7, cash: 325));
            File.SetLastWriteTimeUtc(reader.GetSlotFilePath(SaveSlotStore.QuickSaveSlotId), DateTime.UtcNow.AddSeconds(5));
            Assert.Equal(325, reader.ResolveQuickLoadSlot()!.Metadata!.Cash);
            Assert.Equal(2, reader.SummaryDiskReadCount);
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
