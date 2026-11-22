using System.Text.Json.Serialization;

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
    public Dictionary<string, int> Inventory { get; set; } = new(StringComparer.Ordinal);
    public List<string> MemorialIds { get; set; } = new();
    public List<ActiveCommission> ActiveCommissions { get; set; } = new();
    public HashSet<string> UnlockedCommissions { get; set; } = new(StringComparer.Ordinal);
    public StoryState Story { get; set; } = new();
    public DailyLedger TodayLedger { get; set; } = new();
    public List<DailyLedger> LedgerHistory { get; set; } = new();
    public List<CustomerVisit> TodayQueue { get; set; } = new();
    public int CurrentCustomerIndex { get; set; }
    public string? ActiveDialogueNodeId { get; set; }
    public int RngSeed { get; set; } = 1995;
    public int RngStep { get; set; }
    public int NextCommissionSerial { get; set; } = 1;

    public CustomerVisit? CurrentVisit =>
        CurrentCustomerIndex >= 0 && CurrentCustomerIndex < TodayQueue.Count
            ? TodayQueue[CurrentCustomerIndex]
            : null;
}
