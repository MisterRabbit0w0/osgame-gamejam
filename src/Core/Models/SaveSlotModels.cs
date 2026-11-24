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
        int totalDays = 20)
    {
        var visit = state.Phase == GamePhase.CustomerServe ? state.CurrentVisit : null;
        int customerCount = state.Phase == GamePhase.CustomerServe ? state.TodayQueue.Count : 0;
        int customerIndex = customerCount > 0
            ? Math.Clamp(state.CurrentCustomerIndex + 1, 1, customerCount)
            : 0;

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
            StockCount = state.Inventory.Values.Where(qty => qty > 0).Sum(),
            MemorialCount = state.MemorialIds.Count,
            CustomerIndex = customerIndex,
            CustomerCount = customerCount,
            CustomerName = string.IsNullOrWhiteSpace(visit?.DisplayName) ? null : visit.DisplayName
        };
    }
}

public sealed class SaveSlotFile
{
    public const int CurrentVersion = 3;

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
    SaveSlotMetadata? Metadata)
{
    public bool IsUsable => HasSave && !IsCorrupted && Metadata is not null;
}
