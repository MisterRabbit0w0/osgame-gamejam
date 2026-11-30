using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI;

public sealed class GameSaveService
{
    public const string SavesUserDir = "user://saves";

    private readonly object _ioLock = new();
    private readonly Dictionary<string, PreparedSaveEnvelope> _pendingSnapshots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SaveSlotSummary> _memoryOverrides = new(StringComparer.Ordinal);
    private Task _writeQueue = Task.CompletedTask;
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

    public void FlushPendingWrites()
    {
        while (true)
        {
            Task currentQueue;
            lock (_ioLock)
            {
                currentQueue = _writeQueue;
            }

            try
            {
                currentQueue.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                GD.PushWarning($"Failed while flushing save writes: {ex.Message}");
            }

            lock (_ioLock)
            {
                if (ReferenceEquals(_writeQueue, currentQueue))
                {
                    return;
                }
            }
        }
    }

    public IReadOnlyList<SaveSlotSummary> ListSlots(int totalDays = 20)
    {
        EnsureStore();
        try
        {
            var baseSlots = _store!.ListSlots(totalDays);
            lock (_ioLock)
            {
                if (_memoryOverrides.Count == 0)
                {
                    return baseSlots;
                }

                var merged = new List<SaveSlotSummary>(baseSlots.Count);
                foreach (var slot in baseSlots)
                {
                    merged.Add(_memoryOverrides.TryGetValue(slot.SlotId, out var pending) ? pending : slot);
                }
                return merged;
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to list save slots: {ex.Message}");
            return Array.Empty<SaveSlotSummary>();
        }
    }

    public SaveSlotSummary? GetMostRecentSlot(int totalDays = 20) =>
        SaveSlotStore.ResolveMostRecentSlot(ListSlots(totalDays));

    public SaveSlotSummary? GetQuickSlot(int totalDays = 20)
    {
        EnsureStore();
        try
        {
            lock (_ioLock)
            {
                if (_memoryOverrides.TryGetValue(SaveSlotStore.QuickSaveSlotId, out var pending))
                {
                    return pending;
                }
            }
            return _store!.GetSlot(SaveSlotStore.QuickSaveSlotId, totalDays);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to inspect quick save slot: {ex.Message}");
            return null;
        }
    }

    public SaveSlotSummary? GetQuickLoadTarget(int totalDays = 20)
    {
        var quick = GetQuickSlot(totalDays);
        return quick is { IsUsable: true } ? quick : null;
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
            var prepared = _store!.PrepareAuto(state, totalDays);
            EnqueuePreparedWrite(_store, prepared);
            SlotsChanged?.Invoke();
            return prepared.Summary;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to auto-save game: {ex.Message}");
            return null;
        }
    }

    public SaveSlotSummary? SaveQuick(GameState state, int totalDays = 20)
    {
        EnsureStore();
        try
        {
            var prepared = _store!.PrepareQuick(state, totalDays);
            EnqueuePreparedWrite(_store, prepared);
            SlotsChanged?.Invoke();
            return prepared.Summary;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to quick-save game: {ex.Message}");
            return null;
        }
    }

    public SaveSlotSummary? SaveManual(int slotIndex, GameState state, int totalDays = 20)
    {
        EnsureStore();
        try
        {
            var prepared = _store!.PrepareManual(slotIndex, state, totalDays);
            EnqueuePreparedWrite(_store, prepared);
            ActiveManualSlotId = prepared.SlotId;
            SlotsChanged?.Invoke();
            return prepared.Summary;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to save game to slot {slotIndex}: {ex.Message}");
            return null;
        }
    }

    public GameState? LoadSlot(string slotId, GameDataRepository? data = null)
    {
        EnsureStore();
        try
        {
            PreparedSaveEnvelope? pending = null;
            lock (_ioLock)
            {
                _pendingSnapshots.TryGetValue(slotId, out pending);
            }

            var state = pending is not null
                ? SaveSlotStore.DeserializeEnvelopeJson(pending.Json, data)
                : _store!.LoadSlot(slotId, data);
            if (state is not null)
            {
                ActiveManualSlotId = slotId is SaveSlotStore.AutoSaveSlotId or SaveSlotStore.QuickSaveSlotId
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
            bool hadPending;
            lock (_ioLock)
            {
                hadPending = _pendingSnapshots.Remove(slotId);
                _memoryOverrides.Remove(slotId);
            }

            FlushPendingWrites();
            bool deleted = _store!.DeleteSlot(slotId) || hadPending;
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

    public static string FormatSlotTitle(SaveSlotSummary slot) => slot.Kind switch
    {
        SaveSlotKind.Auto => "自动存档",
        SaveSlotKind.Quick => "快速存档",
        _ => $"存档 {slot.SlotIndex}"
    };

    public static string FormatShortSlotTag(SaveSlotSummary slot) => slot.Kind switch
    {
        SaveSlotKind.Auto => "自动",
        SaveSlotKind.Quick => "快存",
        _ => $"存档 {slot.SlotIndex}"
    };

    public static string FormatDayPhaseDigest(SaveSlotMetadata meta) =>
        $"第 {meta.Day} 日 {FormatPhaseLabel(meta)}";

    public static string FormatTitleContinueSummary(SaveSlotSummary slot)
    {
        if (slot.Metadata is null) return string.Empty;
        return $"{FormatShortSlotTag(slot)} {FormatDayPhaseDigest(slot.Metadata)}";
    }

    public static string FormatPhaseLabel(SaveSlotMetadata meta) => meta.Phase switch
    {
        GamePhase.GoodEnding => "二十日终",
        GamePhase.Bankruptcy => "资金断裂",
        GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours => FormatTimeMatrix(meta.Period, meta.Moment),
        _ => FormatTimeMatrix(meta.Period, meta.Moment)
    };

    public static string FormatTimeMatrix(DayPeriod period, PhaseMoment moment) =>
        $"{FormatPeriodLabel(period)}{FormatMomentLabel(moment)}";

    private static string FormatPeriodLabel(DayPeriod period) => period switch
    {
        DayPeriod.Morning => "清晨",
        DayPeriod.Forenoon => "上午",
        DayPeriod.Afternoon => "下午",
        DayPeriod.Closing => "打烊",
        DayPeriod.Night => "夜晚",
        _ => "清晨"
    };

    private static string FormatMomentLabel(PhaseMoment moment) => moment switch
    {
        PhaseMoment.Before => "前",
        PhaseMoment.During => string.Empty,
        PhaseMoment.After => "后",
        _ => string.Empty
    };

    public static string FormatTimestamp(DateTimeOffset savedAtUtc)
    {
        if (savedAtUtc == default) return string.Empty;
        var local = savedAtUtc.ToLocalTime();
        return local.Year == DateTimeOffset.Now.Year
            ? local.ToString("MM-dd HH:mm")
            : local.ToString("yyyy-MM-dd HH:mm");
    }

    private void EnqueuePreparedWrite(SaveSlotStore store, PreparedSaveEnvelope prepared)
    {
        lock (_ioLock)
        {
            _pendingSnapshots[prepared.SlotId] = prepared;
            _memoryOverrides[prepared.SlotId] = prepared.Summary;
            var slotId = prepared.SlotId;
            _writeQueue = _writeQueue.ContinueWith(
                _ => DrainPendingSlotWrite(store, slotId),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }

    private void DrainPendingSlotWrite(SaveSlotStore store, string slotId)
    {
        PreparedSaveEnvelope? toWrite;
        lock (_ioLock)
        {
            if (!_pendingSnapshots.TryGetValue(slotId, out toWrite))
            {
                return;
            }
        }

        try
        {
            store.WritePreparedAtomic(toWrite);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to persist save slot '{slotId}': {ex.Message}");
        }
        finally
        {
            lock (_ioLock)
            {
                if (_pendingSnapshots.TryGetValue(slotId, out var current) && ReferenceEquals(current, toWrite))
                {
                    _pendingSnapshots.Remove(slotId);
                    _memoryOverrides.Remove(slotId);
                }
            }
        }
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
