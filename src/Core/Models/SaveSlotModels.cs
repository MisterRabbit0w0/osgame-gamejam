using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Models;

public enum SaveSlotKind
{
    Auto,
    Quick,
    Manual
}

public sealed class SaveSlotMetadata
{
    public string SlotId { get; set; } = string.Empty;
    public int SlotIndex { get; set; }
    public bool IsAutoSave { get; set; }
    public bool IsQuickSave { get; set; }
    public DateTimeOffset SavedAtUtc { get; set; }
    public int Day { get; set; }
    public int TotalDays { get; set; } = 15;
    public GamePhase Phase { get; set; } = GamePhase.MorningBriefing;
    public DayPeriod Period { get; set; } = DayPeriod.Morning;
    public PhaseMoment Moment { get; set; } = PhaseMoment.During;
    public int Cash { get; set; }
    public int StockCount { get; set; }
    public int MemorialCount { get; set; }
    public int CustomerIndex { get; set; }
    public int CustomerCount { get; set; }
    public string? CustomerName { get; set; }

    public static SaveSlotMetadata FromState(
        string slotId,
        int slotIndex,
        bool isAutoSave,
        GameState state,
        DateTimeOffset savedAtUtc,
        int totalDays = 15,
        GameDataRepository? data = null,
        string? fallbackCustomerName = null,
        bool isQuickSave = false)
    {
        var visit = state.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours
            ? state.CurrentVisit
            : null;
        bool isBusinessServing = state.Phase == GamePhase.CustomerServe &&
                                 state.Period != DayPeriod.Closing &&
                                 state.Period != DayPeriod.Night;
        int customerCount = isBusinessServing
            ? (state.DayQuota > 0 ? state.DayQuota : (visit is not null ? Math.Max(1, visit.QueueSlot) : 0))
            : 0;
        int customerIndex = customerCount > 0 && visit is not null
            ? Math.Clamp(visit.QueueSlot > 0 ? visit.QueueSlot : state.TodayLedger.CustomersServed + 1, 1, customerCount)
            : 0;

        string? customerName = null;
        if (visit is not null)
        {
            if (data is not null && data.GetCustomer(visit.CustomerId) is { } cust && !string.IsNullOrWhiteSpace(cust.Name))
            {
                customerName = cust.Name;
            }
            else if (!string.IsNullOrWhiteSpace(visit.DisplayName))
            {
                customerName = visit.DisplayName;
            }
            else if (!string.IsNullOrWhiteSpace(fallbackCustomerName))
            {
                customerName = fallbackCustomerName;
            }
        }

        return new SaveSlotMetadata
        {
            SlotId = slotId,
            SlotIndex = slotIndex,
            IsAutoSave = isAutoSave,
            IsQuickSave = isQuickSave,
            SavedAtUtc = savedAtUtc,
            Day = Math.Max(1, state.Day),
            TotalDays = Math.Max(1, totalDays),
            Phase = state.Phase,
            Period = state.Period,
            Moment = state.Moment,
            Cash = state.Cash,
            StockCount = state.TotalOwnedItemCount,
            MemorialCount = state.MemorialItems.Count,
            CustomerIndex = customerIndex,
            CustomerCount = customerCount,
            CustomerName = customerName
        };
    }
}

public sealed class SaveSlotFile
{
    public const int CurrentVersion = 5;

    public int Version { get; set; } = CurrentVersion;
    public SaveSlotMetadata Metadata { get; set; } = new();
    public GameState State { get; set; } = new();
}

public sealed record SaveSlotSummary(
    string SlotId,
    int SlotIndex,
    bool IsAutoSave,
    bool HasSave,
    bool IsCorrupted,
    SaveSlotMetadata? Metadata,
    bool IsIncompatibleVersion = false,
    bool IsQuickSave = false)
{
    public SaveSlotKind Kind => IsAutoSave
        ? SaveSlotKind.Auto
        : (IsQuickSave ? SaveSlotKind.Quick : SaveSlotKind.Manual);

    public bool IsSpecialSlot => IsAutoSave || IsQuickSave;
    public bool IsUsable => HasSave && !IsCorrupted && Metadata is not null;
}
