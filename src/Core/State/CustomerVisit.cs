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
    public string VisitId { get; set; } = "";
    public string? ScheduledEventId { get; set; }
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
    public bool Resolved { get; set; }
}
