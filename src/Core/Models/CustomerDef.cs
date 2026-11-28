namespace Shopkeeper.Core.Models;

public sealed class CustomerDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public bool IsStoryCharacter { get; set; }
    public string PortraitKey { get; set; } = "";
    public List<string> SellPoolItemIds { get; set; } = new();
    public List<string> BuyPoolItemIds { get; set; } = new();
    public string DefaultGreeting { get; set; } = "老板，来看看这件东西。";
    public List<string> BuyGreetingTemplates { get; set; } = new();
    public List<string> SellGreetingTemplates { get; set; } = new();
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
    public bool AllowSameCustomerMultipleVisits { get; set; }

    public StoryTimeTriggerDef Time { get; set; } = new();
    public StoryPrerequisiteLockDef Lock { get; set; } = new();

    // Conditional completion guard for one-shot events.
    public List<string> CompleteOnFlags { get; set; } = new();
}
