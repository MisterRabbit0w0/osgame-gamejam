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

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DayPeriod
{
    Morning = 0,
    Forenoon = 1,
    Afternoon = 2,
    Closing = 3,
    Night = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PhaseMoment
{
    Before = 0,
    During = 1,
    After = 2
}

public sealed class GameState
{
    public int Day { get; set; } = 1;
    public GamePhase Phase { get; set; } = GamePhase.Title;
    public DayPeriod Period { get; set; } = DayPeriod.Morning;
    public PhaseMoment Moment { get; set; } = PhaseMoment.During;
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
            if (value is null) return;
            foreach (var (id, count) in value)
            {
                stock[id] = count;
            }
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
    public StoryState Story { get; set; } = new();
    public EncounterDirectorState Director { get; set; } = new();
    public DailyLedger TodayLedger { get; set; } = new();
    public List<DailyLedger> LedgerHistory { get; set; } = new();

    public CustomerVisit? CurrentVisit { get; set; }
    public int DayQuota { get; set; }
    public int ForenoonQuota { get; set; }
    public int AfternoonQuota { get; set; }
    public int ForenoonServed { get; set; }
    public int AfternoonServed { get; set; }
    public bool TodaySettlementApplied { get; set; }
    public bool TodayAfterHoursExecuted { get; set; }
    public int TodayStoryCount { get; set; }
    public int TodayOrdinarySellerCount { get; set; }
    public string? LastOrdinaryCustomerId { get; set; }
    public HashSet<string> TodayVisitedCustomerIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayVisitedOrdinaryCustomerIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayTriggeredEventIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayOfferedItemIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> TodayRequestedItemIds { get; set; } = new(StringComparer.Ordinal);
    public string? ActiveDialogueNodeId { get; set; }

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

    public GameState CreateSaveSnapshot()
    {
        // The save worker owns this copy while the session continues mutating the live state.
        var snapshot = (GameState)MemberwiseClone();
        snapshot.StoragePlacements = StoragePlacements.ToDictionary(
            entry => entry.Key, entry => entry.Value?.Copy()!, StoragePlacements.Comparer);
        snapshot.WarehouseItems = WarehouseItems.ConvertAll(item => item?.Copy()!);
        snapshot.CounterItem = CounterItem?.Copy();
        snapshot.PendingDeliveryItemIds = new List<string>(PendingDeliveryItemIds);
        snapshot.MemorialItems = MemorialItems.ConvertAll(item => item?.Copy()!);
        snapshot.ActiveCommissions = ActiveCommissions.ConvertAll(commission => commission?.Copy()!);
        snapshot.Story = Story.Copy();
        snapshot.Director = Director.Copy();
        snapshot.TodayLedger = TodayLedger.Copy();
        snapshot.LedgerHistory = LedgerHistory.ConvertAll(ledger => ledger?.Copy()!);
        snapshot.CurrentVisit = CurrentVisit?.Copy();
        snapshot.TodayVisitedCustomerIds = new HashSet<string>(TodayVisitedCustomerIds, TodayVisitedCustomerIds.Comparer);
        snapshot.TodayVisitedOrdinaryCustomerIds = new HashSet<string>(TodayVisitedOrdinaryCustomerIds, TodayVisitedOrdinaryCustomerIds.Comparer);
        snapshot.TodayTriggeredEventIds = new HashSet<string>(TodayTriggeredEventIds, TodayTriggeredEventIds.Comparer);
        snapshot.TodayOfferedItemIds = new HashSet<string>(TodayOfferedItemIds, TodayOfferedItemIds.Comparer);
        snapshot.TodayRequestedItemIds = new HashSet<string>(TodayRequestedItemIds, TodayRequestedItemIds.Comparer);
        return snapshot;
    }

    public void ResetDailyVisitorTracking()
    {
        CurrentVisit = null;
        ActiveDialogueNodeId = null;
        ForenoonServed = 0;
        AfternoonServed = 0;
        TodaySettlementApplied = false;
        TodayAfterHoursExecuted = false;
        TodayStoryCount = 0;
        TodayOrdinarySellerCount = 0;
        LastOrdinaryCustomerId = null;
        TodayVisitedCustomerIds.Clear();
        TodayVisitedOrdinaryCustomerIds.Clear();
        TodayTriggeredEventIds.Clear();
        TodayOfferedItemIds.Clear();
        TodayRequestedItemIds.Clear();
    }

    public void EnsureNormalized()
    {
        var normalizedPlacements = new Dictionary<string, StoragePlacement>(StringComparer.Ordinal);
        if (StoragePlacements is not null)
        {
            foreach (var (key, placement) in StoragePlacements)
            {
                if (!string.IsNullOrWhiteSpace(key) && placement is not null)
                {
                    normalizedPlacements[key] = placement;
                }
            }
        }
        StoragePlacements = normalizedPlacements;

        if (!Enum.IsDefined(Period)) Period = DayPeriod.Morning;
        if (!Enum.IsDefined(Moment)) Moment = PhaseMoment.During;
        if (ForenoonServed < 0) ForenoonServed = 0;
        if (AfternoonServed < 0) AfternoonServed = 0;
        if (DayQuota > 0 && ForenoonQuota <= 0 && AfternoonQuota <= 0)
        {
            (ForenoonQuota, AfternoonQuota) = GameConfig.SplitDailyQuota(DayQuota);
        }
        int served = Math.Max(0, TodayLedger?.CustomersServed ?? 0);
        if (ForenoonServed == 0 && AfternoonServed == 0 && served > 0 && ForenoonQuota > 0)
        {
            ForenoonServed = Math.Min(served, ForenoonQuota);
            AfternoonServed = Math.Max(0, served - ForenoonServed);
        }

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
        Story ??= new StoryState();
        Story.EnsureNormalized();
        Director ??= new EncounterDirectorState();
        Director.EnsureNormalized();
        TodayLedger ??= new DailyLedger();
        TodayLedger.CompletedCommissionOutputs ??= new List<string>();
        TodayLedger.StolenCounterItems ??= new List<string>();
        LedgerHistory ??= new List<DailyLedger>();
        foreach (var ledger in LedgerHistory)
        {
            if (ledger is null) continue;
            ledger.CompletedCommissionOutputs ??= new List<string>();
            ledger.StolenCounterItems ??= new List<string>();
        }
        TodayVisitedCustomerIds = TodayVisitedCustomerIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayVisitedCustomerIds, StringComparer.Ordinal);
        TodayVisitedOrdinaryCustomerIds = TodayVisitedOrdinaryCustomerIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayVisitedOrdinaryCustomerIds, StringComparer.Ordinal);
        TodayTriggeredEventIds = TodayTriggeredEventIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayTriggeredEventIds, StringComparer.Ordinal);
        TodayOfferedItemIds = TodayOfferedItemIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayOfferedItemIds, StringComparer.Ordinal);
        TodayRequestedItemIds = TodayRequestedItemIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(TodayRequestedItemIds, StringComparer.Ordinal);
    }
}
