using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI;

public sealed class GameSaveService
{
    public const string SavesUserDir = "user://saves";
    public const string LegacySaveUserPath = "user://save.json";

    private SaveSlotStore? _store;

    public string? OverrideSaveDirectory { get; set; }
    public string? OverrideLegacySavePath { get; set; }
    public bool DisableLegacyMigration { get; set; }
    public string? ActiveManualSlotId { get; private set; }

    public event Action? SlotsChanged;

    public void Initialize(int totalDays = 20)
    {
        EnsureStore();
        try
        {
            _store!.MigrateLegacySaveIfNeeded(totalDays);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to migrate legacy save: {ex.Message}");
        }
    }

    public void ClearActiveManualSlot()
    {
        ActiveManualSlotId = null;
    }

    public IReadOnlyList<SaveSlotSummary> ListSlots(int totalDays = 20)
    {
        EnsureStore();
        try
        {
            return _store!.ListSlots(totalDays);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to list save slots: {ex.Message}");
            return Array.Empty<SaveSlotSummary>();
        }
    }

    public SaveSlotSummary? GetMostRecentSlot(int totalDays = 20)
    {
        EnsureStore();
        try
        {
            return _store!.GetMostRecentSlot(totalDays);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to find most recent save slot: {ex.Message}");
            return null;
        }
    }

    public bool HasAnySlotEntry(int totalDays = 20) =>
        ListSlots(totalDays).Any(s => s.HasSave || s.IsCorrupted);

    public bool HasAnyUsableSave(int totalDays = 20) =>
        ListSlots(totalDays).Any(s => s.IsUsable);

    public int GetUsableSaveCount(int totalDays = 20) =>
        ListSlots(totalDays).Count(s => s.IsUsable);

    public SaveSlotSummary? SaveAuto(GameState state, int totalDays = 20)
    {
        EnsureStore();
        try
        {
            var summary = _store!.SaveAuto(state, totalDays);
            SlotsChanged?.Invoke();
            return summary;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to auto-save game: {ex.Message}");
            return null;
        }
    }

    public SaveSlotSummary? SaveManual(int slotIndex, GameState state, int totalDays = 20)
    {
        EnsureStore();
        try
        {
            var summary = _store!.SaveManual(slotIndex, state, totalDays);
            ActiveManualSlotId = summary.SlotId;
            SlotsChanged?.Invoke();
            return summary;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to save game to slot {slotIndex}: {ex.Message}");
            return null;
        }
    }

    public GameState? LoadSlot(string slotId)
    {
        EnsureStore();
        try
        {
            var state = _store!.LoadSlot(slotId);
            if (state is not null)
            {
                ActiveManualSlotId = string.Equals(slotId, SaveSlotStore.AutoSaveSlotId, StringComparison.Ordinal)
                    ? null
                    : slotId;
            }
            return state;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to load save slot '{slotId}': {ex.Message}");
            return null;
        }
    }

    public bool DeleteSlot(string slotId)
    {
        EnsureStore();
        try
        {
            bool deleted = _store!.DeleteSlot(slotId);
            if (deleted)
            {
                if (string.Equals(ActiveManualSlotId, slotId, StringComparison.Ordinal))
                {
                    ActiveManualSlotId = null;
                }
                SlotsChanged?.Invoke();
            }
            return deleted;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to delete save slot '{slotId}': {ex.Message}");
            return false;
        }
    }

    public static string FormatSlotTitle(SaveSlotSummary slot) =>
        slot.IsAutoSave ? "自动存档" : $"存档 {slot.SlotIndex}";

    public static string FormatShortSlotTag(SaveSlotSummary slot) =>
        slot.IsAutoSave ? "自动" : $"存档 {slot.SlotIndex}";

    public static string FormatTitleContinueSummary(SaveSlotSummary slot)
    {
        if (slot.Metadata is null) return string.Empty;
        return $"{FormatShortSlotTag(slot)} · 第 {slot.Metadata.Day} 日 · {ShopTheme.FormatMoney(slot.Metadata.Cash)}";
    }

    public static string FormatPhaseLabel(SaveSlotMetadata meta) => meta.Phase switch
    {
        GamePhase.MorningBriefing => "晨间备货",
        GamePhase.CustomerServe when meta.CustomerCount > 0 && !string.IsNullOrWhiteSpace(meta.CustomerName) =>
            $"接待 {meta.CustomerIndex}/{meta.CustomerCount} · {meta.CustomerName}",
        GamePhase.CustomerServe when meta.CustomerCount > 0 =>
            $"接待 {meta.CustomerIndex}/{meta.CustomerCount}",
        GamePhase.CustomerServe => "柜台营业",
        GamePhase.ClosingSettlement => "打烊结算",
        GamePhase.GoodEnding => "二十日终",
        GamePhase.Bankruptcy => "资金断裂",
        _ => "店务中"
    };

    public static string FormatTimestamp(DateTimeOffset savedAtUtc)
    {
        if (savedAtUtc == default) return string.Empty;
        var local = savedAtUtc.ToLocalTime();
        return local.Year == DateTimeOffset.Now.Year
            ? local.ToString("MM-dd HH:mm")
            : local.ToString("yyyy-MM-dd HH:mm");
    }

    private void EnsureStore()
    {
        if (_store is not null) return;

        var saveDir = !string.IsNullOrWhiteSpace(OverrideSaveDirectory)
            ? OverrideSaveDirectory!
            : ProjectSettings.GlobalizePath(SavesUserDir);
        string? legacyPath = DisableLegacyMigration
            ? null
            : (!string.IsNullOrWhiteSpace(OverrideLegacySavePath)
                ? OverrideLegacySavePath
                : ProjectSettings.GlobalizePath(LegacySaveUserPath));

        _store = new SaveSlotStore(saveDir, legacyPath);
    }
}
