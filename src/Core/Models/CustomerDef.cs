using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Models;

public sealed class CustomerDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsStoryCharacter { get; set; }
    public string PortraitKey { get; set; } = "";
    public List<string> SellPoolItemIds { get; set; } = new();
    public List<string> BuyPoolItemIds { get; set; } = new();
    public string DefaultGreeting { get; set; } = "老板，来看看这件东西。";
    public List<string> BuyGreetingTemplates { get; set; } = new();
    public List<string> SellGreetingTemplates { get; set; } = new();
    public List<List<string>> SellAcceptedLines { get; set; } = new();
    public List<List<string>> BuyAcceptedLines { get; set; } = new();
    public List<List<string>> SellDeclinedLines { get; set; } = new();
    public List<List<string>> BuyDeclinedLines { get; set; } = new();
}

public sealed class ScheduledStoryVisitDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public string CustomerId { get; set; } = "";
    public string DialogueId { get; set; } = "";
    public int Priority { get; set; } = 0;
    public bool Urgent { get; set; }
    public bool AtClosing { get; set; }
    public StoryTimingDef? Timing { get; set; }
    public bool AllowSameCustomerMultipleVisits { get; set; }

    public StoryTimeTriggerDef Time { get; set; } = new();
    public StoryPrerequisiteLockDef Lock { get; set; } = new();

    // Conditional completion guard for one-shot events.
    public List<string> CompleteOnFlags { get; set; } = new();

    /// <summary>
    /// Resolves explicit <see cref="Timing"/> or legacy <see cref="AtClosing"/> to a concrete (Period, Moment) cell.
    /// Returns null for legacy daytime visits (no Timing and AtClosing == false), which may trigger during Forenoon.During or Afternoon.During.
    /// </summary>
    public (DayPeriod Period, PhaseMoment Moment)? ResolveTiming()
    {
        if (Timing is not null && Timing.Period.HasValue)
        {
            return (Timing.Period.Value, Timing.Moment ?? PhaseMoment.During);
        }

        if (AtClosing)
        {
            return (DayPeriod.Closing, PhaseMoment.Before);
        }

        return null;
    }
}
