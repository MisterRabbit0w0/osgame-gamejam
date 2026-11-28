using System.Text.Json.Serialization;
using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.State;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VisitKind
{
    TradeSellToShop,
    TradeBuyFromShop,
    StoryDialogue
}

public sealed class CustomerVisit
{
    public string VisitId { get; set; } = "";
    public string? ScheduledEventId { get; set; }
    public string? StoryArcId { get; set; }
    public int QueueSlot { get; set; }
    public string CustomerId { get; set; } = "";
    public VisitKind Kind { get; set; }
    public string? OfferItemId { get; set; }
    public string? RequestItemId { get; set; }
    public string? DialogueId { get; set; }
    public string? EntryNodeId { get; set; }
    public bool Resolved { get; set; }

    [JsonIgnore]
    public string DisplayName { get; set; } = "";

    [JsonIgnore]
    public string RoleTitle { get; set; } = "";

    [JsonIgnore]
    public string PortraitKey { get; set; } = "";

    [JsonIgnore]
    public int FixedPrice { get; set; }

    [JsonIgnore]
    public string Greeting { get; set; } = "";

    public void Hydrate(GameDataRepository data, int day)
    {
        var customer = data.GetCustomer(CustomerId);
        if (customer is not null)
        {
            DisplayName = customer.Name;
            RoleTitle = customer.RoleTitle;
            PortraitKey = customer.PortraitKey;
        }

        int slotSeed = Math.Max(0, QueueSlot - 1);
        if (Kind == VisitKind.TradeSellToShop && !string.IsNullOrWhiteSpace(OfferItemId))
        {
            var item = data.GetItem(OfferItemId);
            if (item is not null)
            {
                FixedPrice = item.BuyPrice;
                Greeting = FormatTradeGreeting(
                    customer?.SellGreetingTemplates,
                    data.NarrativeTexts.DefaultSellGreetingTemplate,
                    item,
                    item.BuyPrice,
                    day,
                    slotSeed);
            }
        }
        else if (Kind == VisitKind.TradeBuyFromShop && !string.IsNullOrWhiteSpace(RequestItemId))
        {
            var item = data.GetItem(RequestItemId);
            if (item is not null)
            {
                FixedPrice = item.SellPrice;
                Greeting = FormatTradeGreeting(
                    customer?.BuyGreetingTemplates,
                    data.NarrativeTexts.DefaultBuyGreetingTemplate,
                    item,
                    item.SellPrice,
                    day,
                    slotSeed);
            }
        }
        else
        {
            FixedPrice = 0;
            if (customer is not null)
            {
                Greeting = customer.DefaultGreeting;
            }
        }
    }

    internal static string FormatTradeGreeting(
        IReadOnlyList<string>? customerTemplates,
        string fallbackTemplate,
        ItemDef item,
        int price,
        int day,
        int slot)
    {
        var template = customerTemplates is { Count: > 0 }
            ? customerTemplates[Math.Abs(day + slot) % customerTemplates.Count]
            : fallbackTemplate;
        if (string.IsNullOrWhiteSpace(template))
        {
            template = fallbackTemplate;
        }
        return template
            .Replace("{item}", item.Name, StringComparison.Ordinal)
            .Replace("{price}", price.ToString(), StringComparison.Ordinal);
    }
}
