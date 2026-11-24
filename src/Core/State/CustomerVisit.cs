using System.Text.Json.Serialization;
using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.State;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisitKind
{
    TradeSellToShop,
    TradeBuyFromShop,
    TradeBuyCategoryFromShop,
    StoryDialogue
}

public sealed class CustomerVisit
{
    public const string ShopPurchaseGreeting = "家里闲着的，拿来给你瞧瞧。";

    public string VisitId { get; set; } = "";
    public string? ScheduledEventId { get; set; }
    public string? StoryArcId { get; set; }
    public string? RecurringRuleId { get; set; }
    public string? SalesCounterFlag { get; set; }
    public int QueueSlot { get; set; }
    public string CustomerId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public string PortraitKey { get; set; } = "";
    public VisitKind Kind { get; set; }
    public string? OfferItemId { get; set; }
    public string? RequestItemId { get; set; }
    public ItemCategory? RequestCategory { get; set; }
    public int FixedPrice { get; set; }
    public string Greeting { get; set; } = "";
    public string? DialogueId { get; set; }
    public string? EntryNodeId { get; set; }
    public Dictionary<string, string> InheritedVars { get; set; } = new(StringComparer.Ordinal);
    public bool Resolved { get; set; }

    public string GetGreeting()
    {
        // Earlier saves can contain the old composed seller greeting.
        if (Kind == VisitKind.TradeSellToShop &&
            Greeting.StartsWith("家里闲着件「", StringComparison.Ordinal) &&
            Greeting.Contains("」，照店里规矩 ¥", StringComparison.Ordinal))
        {
            return ShopPurchaseGreeting;
        }

        return Greeting;
    }
}
