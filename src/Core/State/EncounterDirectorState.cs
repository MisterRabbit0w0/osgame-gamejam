namespace Shopkeeper.Core.State;

/// <summary>
/// Persisted deterministic state for the Inventory-Aware Encounter Director.
/// Serialized inside v5 saves; missing fields in legacy saves normalize safely to defaults.
/// </summary>
public sealed class EncounterDirectorState
{
    /// <summary>
    /// Remaining tokens in the buy/sell shuffle bag (<c>true</c> = buyer, <c>false</c> = seller).
    /// </summary>
    public List<bool> BuySellBag { get; set; } = new();

    /// <summary>
    /// Bounded rolling feedback damper (1.0 = neutral; rises on setbacks, decays on healthy streaks).
    /// </summary>
    public double AdaptationFactor { get; set; } = 1.0;

    /// <summary>
    /// Consecutive ordinary buyer visits that requested an out-of-stock item.
    /// </summary>
    public int ConsecutiveStockoutCount { get; set; }

    /// <summary>
    /// Consecutive ordinary seller visits an active supply directive has gone unoffered (directiveId -> visits).
    /// </summary>
    public Dictionary<string, int> DirectiveDroughtVisits { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Consecutive ordinary seller visits a missing unlocked commission input has gone unoffered (itemId -> visits).
    /// </summary>
    public Dictionary<string, int> CommissionInputDroughtVisits { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Consecutive ordinary buyer visits a stocked item has gone unrequested (itemId -> visits).
    /// </summary>
    public Dictionary<string, int> UnsoldItemDroughtVisits { get; set; } = new(StringComparer.Ordinal);

    public EncounterDirectorState Copy()
    {
        return new EncounterDirectorState
        {
            BuySellBag = new List<bool>(BuySellBag),
            AdaptationFactor = AdaptationFactor,
            ConsecutiveStockoutCount = ConsecutiveStockoutCount,
            DirectiveDroughtVisits = new Dictionary<string, int>(DirectiveDroughtVisits, StringComparer.Ordinal),
            CommissionInputDroughtVisits = new Dictionary<string, int>(CommissionInputDroughtVisits, StringComparer.Ordinal),
            UnsoldItemDroughtVisits = new Dictionary<string, int>(UnsoldItemDroughtVisits, StringComparer.Ordinal)
        };
    }

    public void EnsureNormalized(double minAdaptation = 0.5, double maxAdaptation = 1.5)
    {
        BuySellBag ??= new List<bool>();
        if (double.IsNaN(AdaptationFactor) || double.IsInfinity(AdaptationFactor) || AdaptationFactor <= 0.0)
        {
            AdaptationFactor = 1.0;
        }
        else
        {
            AdaptationFactor = Math.Clamp(AdaptationFactor, minAdaptation, maxAdaptation);
        }

        if (ConsecutiveStockoutCount < 0)
        {
            ConsecutiveStockoutCount = 0;
        }

        DirectiveDroughtVisits = NormalizeCounterMap(DirectiveDroughtVisits);
        CommissionInputDroughtVisits = NormalizeCounterMap(CommissionInputDroughtVisits);
        UnsoldItemDroughtVisits = NormalizeCounterMap(UnsoldItemDroughtVisits);
    }

    private static Dictionary<string, int> NormalizeCounterMap(Dictionary<string, int>? raw)
    {
        var normalized = new Dictionary<string, int>(StringComparer.Ordinal);
        if (raw is null)
        {
            return normalized;
        }

        foreach (var (key, value) in raw)
        {
            if (!string.IsNullOrWhiteSpace(key) && value > 0)
            {
                normalized[key] = value;
            }
        }
        return normalized;
    }
}
