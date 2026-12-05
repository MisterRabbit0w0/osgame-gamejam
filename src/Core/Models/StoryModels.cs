using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Models;

/// <summary>
/// Two-dimensional timing coordinate on the daily timeline (DayPeriod x PhaseMoment).
/// All 5 x 3 = 15 combinations are valid and executable.
/// </summary>
public sealed class StoryTimingDef
{
    public DayPeriod? Period { get; set; }
    public PhaseMoment? Moment { get; set; }
}

/// <summary>
/// Trigger 1 (Time Trigger): controls when a story beat, mail, commission, or item directive may activate.
/// Supports day windows, even-day parity, exact customer slot targeting ("Day N, Customer #K"), cooldowns,
/// and cross-day relative delays after events or flags.
/// </summary>
public sealed class StoryTimeTriggerDef
{
    public int? MinDay { get; set; }
    public int? MaxDay { get; set; }
    public bool EvenDaysOnly { get; set; }

    /// <summary>
    /// 1-based target slot in the daily customer queue (1 = first customer, 2 = second, -1 = last customer).
    /// </summary>
    public int? CustomerSlot { get; set; }

    public bool Repeatable { get; set; }
    public int CooldownDays { get; set; }

    /// <summary>
    /// Relative day delays after specified story events completed (eventId -> minDays).
    /// </summary>
    public Dictionary<string, int> MinDaysAfterEvent { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Exact number of days since a story event completed (0 = the same day).
    /// </summary>
    public Dictionary<string, int> DaysAfterEvent { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Relative day delays after specified flags were set (flag -> minDays).
    /// </summary>
    public Dictionary<string, int> MinDaysAfterFlag { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Trigger 2 (Prerequisite Lock): controls required/forbidden flags, completed events,
/// newspaper topics, inventory requirements, and active commission guards.
/// </summary>
public sealed class StoryPrerequisiteLockDef
{
    public List<string> RequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();
    public List<string> RequiredCompletedEvents { get; set; } = new();
    public List<string> RequiredTodayTopics { get; set; } = new();
    public List<ItemStack> RequireInventoryItems { get; set; } = new();
    public List<ItemStack> ForbidInventoryItems { get; set; } = new();
    public List<string> ForbiddenActiveCommissions { get; set; } = new();

    public bool IsEmpty =>
        RequiredFlags.Count == 0 &&
        ForbiddenFlags.Count == 0 &&
        RequiredCompletedEvents.Count == 0 &&
        RequiredTodayTopics.Count == 0 &&
        RequireInventoryItems.Count == 0 &&
        ForbidInventoryItems.Count == 0 &&
        ForbiddenActiveCommissions.Count == 0;
}

/// <summary>
/// Metadata registry entry for a main or side story arc.
/// </summary>
public sealed class StoryArcDef
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
}

/// <summary>
/// Data-driven quest item sourcing &amp; protection rule used by CustomerScheduler via StoryProcessor.
/// </summary>
public sealed class StoryItemDirectiveDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public string ItemId { get; set; } = "";
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public int? BoostMinDay { get; set; }
    public int? BoostMaxDay { get; set; }
    public double BoostChance { get; set; }
    public List<int> PityDays { get; set; } = new();
    public int? SoftPityVisits { get; set; }
    public int? HardPityVisits { get; set; }
    public bool ProtectFromOrdinaryBuyers { get; set; }
}

/// <summary>
/// Generic data-driven milestone triggered once when a numeric counter flag reaches a threshold.
/// </summary>
public sealed class FlagCounterMilestoneDef
{
    public string CounterFlag { get; set; } = "";
    public int Threshold { get; set; } = 1;
    public string GrantFlag { get; set; } = "";
    public int NeighborHelpBonus { get; set; }
    public string ToastMessage { get; set; } = "";
}

/// <summary>
/// Data-driven protagonist perspective milestone rule evaluated via an explicit condition expression
/// (e.g. "day>=7 || help>=1").
/// </summary>
public sealed class PerspectiveMilestoneDef
{
    public int TargetPerspective { get; set; }
    public string Condition { get; set; } = "";
}

/// <summary>
/// Centralized story rules loaded from data/story_rules.json.
/// </summary>
public sealed class StoryRulesDef
{
    public List<StoryArcDef> Arcs { get; set; } = new();
    public List<StoryItemDirectiveDef> ItemDirectives { get; set; } = new();
    public List<FlagCounterMilestoneDef> FlagCounterMilestones { get; set; } = new();
    public List<PerspectiveMilestoneDef> PerspectiveMilestones { get; set; } = new();
}
