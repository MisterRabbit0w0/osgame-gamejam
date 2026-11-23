namespace Shopkeeper.Core.Models;

public sealed class CustomerDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public bool IsStoryCharacter { get; set; }
    public string PortraitKey { get; set; } = "";
    public List<ItemCategory> PreferredBuyCategories { get; set; } = new();
    public List<string> SellPoolItemIds { get; set; } = new();
    public List<string> BuyPoolItemIds { get; set; } = new();
    public string DefaultGreeting { get; set; } = "老板，来看看这件东西。";
    public List<string> BuyGreetingTemplates { get; set; } = new();
    public List<string> SellGreetingTemplates { get; set; } = new();
}

public sealed class ScheduledStoryVisitDef
{
    public string Id { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public string DialogueId { get; set; } = "";
    public int Priority { get; set; } = 100;
    public int MinDay { get; set; } = 1;
    public int MaxDay { get; set; } = 20;
    public bool EvenDaysOnly { get; set; }
    public bool OddDaysOnly { get; set; }
    public bool Repeatable { get; set; }
    public int CooldownDays { get; set; }
    public List<string> RequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();
    public List<string> RequiredTodayTopics { get; set; } = new();
    public string? RequireInventoryItemId { get; set; }
}
