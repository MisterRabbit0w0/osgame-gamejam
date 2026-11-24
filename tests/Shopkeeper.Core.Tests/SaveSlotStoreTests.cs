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
            Phase = phase
        };
        state.Inventory["comic_book"] = 2;
        state.Inventory["tin_candy"] = 1;
        state.MemorialIds.Add("memorial_pocket_watch");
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
    public void SaveAndLoad_MultipleManualSlotsAndAutoSlot_AreIsolatedAndTrackMostRecent()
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
            store.SaveManual(1, slot1State);

            now = now.AddMinutes(5);
            var slot4State = MakeState(day: 11, cash: 360, phase: GamePhase.ClosingSettlement);
            store.SaveManual(4, slot4State);

            var slots = store.ListSlots();
            Assert.True(slots[0].IsUsable);
            Assert.True(slots[1].IsUsable);
            Assert.False(slots[2].HasSave);
            Assert.True(slots[4].IsUsable);

            // Verify metadata extraction
            var slot1Meta = slots[1].Metadata!;
            Assert.Equal(5, slot1Meta.Day);
            Assert.Equal(215, slot1Meta.Cash);
            Assert.Equal(3, slot1Meta.StockCount);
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

            // Reload each slot and verify complete isolation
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
}
