using System.Text.Json.Serialization;
using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.State;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GamePhase
{
    Title,
    MorningBriefing,
    CustomerServe,
    ClosingSettlement,
    AfterHours,
    Bankruptcy,
    GoodEnding
}

public sealed class GameState
{
    public int Day { get; set; } = 1;
    public GamePhase Phase { get; set; } = GamePhase.Title;
    public int Cash { get; set; }
    public Dictionary<string, StoragePlacement> StoragePlacements { get; set; } = new(StringComparer.Ordinal);

    [JsonIgnore]
    public LegacyStockView Inventory
    {
        get => new(this);
        set
        {
            var stock = new LegacyStockView(this);
            stock.Clear();
            foreach (var (id, count) in value) stock[id] = count;
        }
    }
    public int WarehouseWidth { get; set; } = GameConfig.DefaultWarehouseWidth;
    public int WarehouseHeight { get; set; } = GameConfig.DefaultWarehouseHeight;
    public List<WarehouseItem> WarehouseItems { get; set; } = new();
    public CounterItem? CounterItem { get; set; }
    public List<string> PendingDeliveryItemIds { get; set; } = new();
    public int NextItemSerial { get; set; } = 1;
    public List<MemorialItem> MemorialItems { get; set; } = new();
    public List<ActiveCommission> ActiveCommissions { get; set; } = new();
    public HashSet<string> UnlockedCommissions { get; set; } = new(StringComparer.Ordinal);
    public StoryState Story { get; set; } = new();
    public DailyLedger TodayLedger { get; set; } = new();
    public List<DailyLedger> LedgerHistory { get; set; } = new();
    public List<CustomerVisit> TodayQueue { get; set; } = new();
    public int CurrentCustomerIndex { get; set; }
    public string? ActiveDialogueNodeId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StoryVisitSnapshot? ActiveVisitSnapshot { get; set; }

    public int RngSeed { get; set; } = 1995;
    public int RngStep { get; set; }
    public int NextCommissionSerial { get; set; } = 1;

    /// <summary>
    /// Read-only projection of item IDs stored in the separate memorial vault (<see cref="MemorialItems"/>).
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> MemorialIds => MemorialItems.Select(m => m.ItemId).ToList();

    /// <summary>
    /// Total count of tradable stock items in warehouse, counter, and pending overflow (excludes <see cref="MemorialItems"/>).
    /// </summary>
    [JsonIgnore]
    public int TotalOwnedItemCount =>
        WarehouseItems.Count + (CounterItem is not null ? 1 : 0) + PendingDeliveryItemIds.Count;

    [JsonIgnore]
    public CustomerVisit? CurrentVisit =>
        CurrentCustomerIndex >= 0 && CurrentCustomerIndex < TodayQueue.Count
            ? TodayQueue[CurrentCustomerIndex]
            : null;

    public void EnsureNormalized()
    {
        StoragePlacements ??= new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        if (WarehouseWidth < 2) WarehouseWidth = GameConfig.DefaultWarehouseWidth;
        if (WarehouseHeight < 2) WarehouseHeight = GameConfig.DefaultWarehouseHeight;
        WarehouseItems ??= new List<WarehouseItem>();
        WarehouseItems.RemoveAll(w => w is null);
        PendingDeliveryItemIds ??= new List<string>();
        PendingDeliveryItemIds.RemoveAll(string.IsNullOrWhiteSpace);
        MemorialItems ??= new List<MemorialItem>();
        MemorialItems.RemoveAll(m => m is null);
        if (NextItemSerial < 1) NextItemSerial = 1;
        ActiveCommissions ??= new List<ActiveCommission>();
        UnlockedCommissions = UnlockedCommissions is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(UnlockedCommissions, StringComparer.Ordinal);
        Story ??= new StoryState();
        Story.EnsureNormalized();
        TodayLedger ??= new DailyLedger();
        LedgerHistory ??= new List<DailyLedger>();
        TodayQueue ??= new List<CustomerVisit>();
        TodayQueue.RemoveAll(v => v is null);
        foreach (var visit in TodayQueue)
        {
            visit.InheritedVars = visit.InheritedVars is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(visit.InheritedVars, StringComparer.Ordinal);
        }
        ActiveVisitSnapshot?.EnsureNormalized();
    }
}
