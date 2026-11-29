using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI;

public sealed class GameSaveService
{
    public const string SavesUserDir = "user://saves";

    private SaveSlotStore? _store;

#if DEBUG
    internal string? OverrideSaveDirectory { get; set; }
#endif
    public string? ActiveManualSlotId { get; private set; }

    public event Action? SlotsChanged;

    public void Initialize()
    {
        EnsureStore();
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
        GamePhase.MorningBriefing when !string.IsNullOrWhiteSpace(meta.CustomerName) =>
            $"清晨 · {meta.CustomerName}",
        GamePhase.MorningBriefing => "晨间备货",
        GamePhase.CustomerServe when meta.Period == DayPeriod.Closing =>
            !string.IsNullOrWhiteSpace(meta.CustomerName) ? $"打烊前 · {meta.CustomerName}" : "打烊前",
        GamePhase.CustomerServe when meta.CustomerCount > 0 && !string.IsNullOrWhiteSpace(meta.CustomerName) =>
            $"{FormatPeriodLabel(meta.Period)} {meta.CustomerIndex}/{meta.CustomerCount} · {meta.CustomerName}",
        GamePhase.CustomerServe when meta.CustomerCount > 0 =>
            $"{FormatPeriodLabel(meta.Period)} {meta.CustomerIndex}/{meta.CustomerCount}",
        GamePhase.CustomerServe => FormatPeriodLabel(meta.Period),
        GamePhase.ClosingSettlement => "打烊结算",
        GamePhase.AfterHours when !string.IsNullOrWhiteSpace(meta.CustomerName) =>
            $"夜晚 · {meta.CustomerName}",
        GamePhase.AfterHours => "夜晚",
        GamePhase.GoodEnding => "二十日终",
        GamePhase.Bankruptcy => "资金断裂",
        _ => "店务中"
    };

    private static string FormatPeriodLabel(DayPeriod period) => period switch
    {
        DayPeriod.Morning => "清晨",
        DayPeriod.Forenoon => "上午",
        DayPeriod.Afternoon => "下午",
        DayPeriod.Closing => "打烊",
        DayPeriod.Night => "夜晚",
        _ => "柜台营业"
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

#if DEBUG
        var saveDir = !string.IsNullOrWhiteSpace(OverrideSaveDirectory)
            ? OverrideSaveDirectory!
            : ProjectSettings.GlobalizePath(SavesUserDir);
#else
        var saveDir = ProjectSettings.GlobalizePath(SavesUserDir);
#endif

        _store = new SaveSlotStore(saveDir);
    }
}
