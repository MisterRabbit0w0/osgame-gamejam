using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI;

public sealed class GameSaveService
{
    public const string SavesUserDir = "user://saves";

    // The scene thread owns the slot catalog and queue. Workers only touch snapshots and the store.
    private readonly Dictionary<string, SaveSlotSummary> _slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task> _slotWrites = new(StringComparer.Ordinal);
    private Task _diskQueue = Task.CompletedTask;
    private SaveSlotStore _store = null!;
    private int _totalDays;
    private bool _refreshing;

#if DEBUG
    internal string? OverrideSaveDirectory { get; set; }
#endif
    public string? ActiveManualSlotId { get; private set; }
    public bool IsCatalogReady { get; private set; }

    public event Action? SlotsChanged;
    public event Action<string>? SlotWriteFailed;

    public void Initialize(int totalDays)
    {
#if DEBUG
        var saveDir = !string.IsNullOrWhiteSpace(OverrideSaveDirectory)
            ? OverrideSaveDirectory!
            : ProjectSettings.GlobalizePath(SavesUserDir);
#else
        var saveDir = ProjectSettings.GlobalizePath(SavesUserDir);
#endif

        _store = new SaveSlotStore(saveDir);
        _totalDays = totalDays;
        _slots.Add(SaveSlotStore.AutoSaveSlotId, _store.GetEmptySlot(SaveSlotStore.AutoSaveSlotId));
        _slots.Add(SaveSlotStore.QuickSaveSlotId, _store.GetEmptySlot(SaveSlotStore.QuickSaveSlotId));
        for (int index = 1; index <= _store.ManualSlotCount; index++)
        {
            string slotId = SaveSlotStore.GetManualSlotId(index);
            _slots.Add(slotId, _store.GetEmptySlot(slotId));
        }
    }

    public void ClearActiveManualSlot() => ActiveManualSlotId = null;

    public void SetActiveLoadedSlot(string slotId) =>
        ActiveManualSlotId = _slots[slotId].Kind == SaveSlotKind.Manual ? slotId : null;

    public void FlushPendingWrites()
    {
        try
        {
            _diskQueue.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed while flushing save writes: {ex.Message}");
        }
    }

    public IReadOnlyList<SaveSlotSummary> ListSlots() => _slots.Values.ToArray();

    public SaveSlotSummary? GetQuickLoadTarget()
    {
        var quick = _slots[SaveSlotStore.QuickSaveSlotId];
        return quick.IsUsable ? quick : null;
    }

    public bool HasAnySlotEntry() => _slots.Values.Any(slot => slot.HasSave || slot.IsCorrupted);

    public async Task RefreshSlotsAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        var writesAtStart = new Dictionary<string, Task>(_slotWrites, StringComparer.Ordinal);
        bool changed = !IsCatalogReady;
        try
        {
            var slots = await EnqueueDisk(() => _store.ListSlots(_totalDays));
            foreach (var slot in slots)
            {
                // A save or delete queued after this scan already has a newer summary.
                if (!ReferenceEquals(writesAtStart.GetValueOrDefault(slot.SlotId), _slotWrites.GetValueOrDefault(slot.SlotId)))
                {
                    continue;
                }

                if (_slots[slot.SlotId] != slot)
                {
                    _slots[slot.SlotId] = slot;
                    changed = true;
                }
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to list save slots: {ex.Message}");
        }
        finally
        {
            IsCatalogReady = true;
            _refreshing = false;
        }

        if (changed) SlotsChanged?.Invoke();
    }

    public SaveSlotSummary? SaveAuto(GameState state) => Save(SaveSlotStore.AutoSaveSlotId, state);

    public SaveSlotSummary? SaveQuick(GameState state, bool requireOverwriteConfirmation = false) =>
        Save(SaveSlotStore.QuickSaveSlotId, state, requireOverwriteConfirmation);

    public SaveSlotSummary? SaveManual(int slotIndex, GameState state) =>
        Save(SaveSlotStore.GetManualSlotId(slotIndex), state, requireOverwriteConfirmation: true);

    private SaveSlotSummary? Save(string slotId, GameState state, bool requireOverwriteConfirmation = false)
    {
        GameState snapshot;
        SaveSlotSummary summary;
        try
        {
            snapshot = state.CreateSaveSnapshot();
            summary = _store.DescribeSave(slotId, snapshot, _totalDays);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to capture save slot '{slotId}': {ex.Message}");
            return null;
        }

        if (summary.Kind == SaveSlotKind.Manual)
        {
            ActiveManualSlotId = slotId;
        }
        // The catalog can be a frame behind a file imported by another process.
        bool overwrite = !requireOverwriteConfirmation || _slots[slotId].HasSave;
        QueueSlotWrite(summary, () => _store.WriteSnapshotAtomic(snapshot, summary, _totalDays, overwrite));
        return summary;
    }

    public async Task<GameState?> LoadSlotAsync(string slotId, GameDataRepository? data = null)
    {
        _slotWrites.TryGetValue(slotId, out var pendingWrite);
        try
        {
            return await Task.Run(async () =>
            {
                if (pendingWrite is not null)
                {
                    // A failed write leaves the last committed file available for loading.
                    await pendingWrite.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }

                return _store.LoadSlot(slotId, data);
            });
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to load save slot '{slotId}': {ex.Message}");
            return null;
        }
    }

    public void DeleteSlot(string slotId)
    {
        var empty = _store.GetEmptySlot(slotId);
        QueueSlotWrite(empty, () =>
        {
            _store.DeleteSlot(slotId);
            return empty;
        });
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

    public static string FormatSlotDigest(SaveSlotSummary slot)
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

    private Task<T> EnqueueDisk<T>(Func<T> work)
    {
        var task = _diskQueue.ContinueWith(
            _ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        _diskQueue = task;
        return task;
    }

    private void QueueSlotWrite(SaveSlotSummary optimistic, Func<SaveSlotSummary> work)
    {
        string slotId = optimistic.SlotId;
        var write = EnqueueDisk(work);
        _slotWrites[slotId] = write;
        _slots[slotId] = optimistic;
        SlotsChanged?.Invoke();
        _ = ObserveSlotWriteAsync(slotId, write, optimistic.HasSave);
    }

    private async Task ObserveSlotWriteAsync(string slotId, Task write, bool isSave)
    {
        try
        {
            await write;
            if (!isSave && ActiveManualSlotId == slotId && ReferenceEquals(_slotWrites[slotId], write))
            {
                ClearActiveManualSlot();
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to update save slot '{slotId}': {ex.Message}");
            if (!ReferenceEquals(_slotWrites[slotId], write)) return;

            try
            {
                var actual = await EnqueueDisk(() => _store.GetSlot(slotId, _totalDays));
                if (!ReferenceEquals(_slotWrites[slotId], write)) return;

                _slots[slotId] = actual;
                if (ActiveManualSlotId == slotId && !actual.IsUsable) ClearActiveManualSlot();
                SlotsChanged?.Invoke();
            }
            catch (Exception refreshError)
            {
                GD.PushWarning($"Failed to refresh save slot '{slotId}': {refreshError.Message}");
            }
            SlotWriteFailed?.Invoke(isSave ? "存档失败" : "删除存档失败");
        }
    }
}
