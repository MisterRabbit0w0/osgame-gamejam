using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Models;

public sealed class SaveSlotMetadata
{
    public string SlotId { get; set; } = string.Empty;
    public int SlotIndex { get; set; }
    public bool IsAutoSave { get; set; }
    public DateTimeOffset SavedAtUtc { get; set; }
    public int Day { get; set; }
    public int TotalDays { get; set; } = 20;
    public GamePhase Phase { get; set; } = GamePhase.MorningBriefing;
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
        int totalDays = 20,
        GameDataRepository? data = null,
        string? fallbackCustomerName = null)
    {
        var visit = state.Phase == GamePhase.CustomerServe ? state.CurrentVisit : null;
        int customerCount = state.Phase == GamePhase.CustomerServe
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
            SavedAtUtc = savedAtUtc,
            Day = Math.Max(1, state.Day),
            TotalDays = Math.Max(1, totalDays),
            Phase = state.Phase,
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
    bool IsIncompatibleVersion = false)
{
    public bool IsUsable => HasSave && !IsCorrupted && Metadata is not null;
}
