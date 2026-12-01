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

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TradeVisitOutcome
{
    Pending = 0,
    AcceptedSellToShop,
    AcceptedBuyFromShop,
    DeclinedSellToShop,
    DeclinedBuyFromShop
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
    public TradeVisitOutcome TradeOutcome { get; set; } = TradeVisitOutcome.Pending;
    public int PostTradeLineIndex { get; set; }

    [JsonIgnore]
    public string DisplayName { get; set; } = "";

    [JsonIgnore]
    public string PortraitKey { get; set; } = "";

    [JsonIgnore]
    public int FixedPrice { get; set; }

    [JsonIgnore]
    public string Greeting { get; set; } = "";

    [JsonIgnore]
    public List<string> PostTradeLines { get; set; } = new();

    [JsonIgnore]
    public bool IsInPostTradeDialogue =>
        Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop &&
        TradeOutcome != TradeVisitOutcome.Pending &&
        PostTradeLines.Count > 0 &&
        PostTradeLineIndex >= 0 &&
        PostTradeLineIndex < PostTradeLines.Count;

    [JsonIgnore]
    public string? CurrentPostTradeLine =>
        IsInPostTradeDialogue ? PostTradeLines[PostTradeLineIndex] : null;

    [JsonIgnore]
    public bool HasMorePostTradeLines =>
        IsInPostTradeDialogue && PostTradeLineIndex + 1 < PostTradeLines.Count;

    internal CustomerVisit Copy()
    {
        var copy = (CustomerVisit)MemberwiseClone();
        copy.PostTradeLines = new List<string>(PostTradeLines);
        return copy;
    }

    public void Hydrate(GameDataRepository data, int day)
    {
        var customer = data.GetCustomer(CustomerId);
        if (customer is not null)
        {
            DisplayName = customer.Name;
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

        if (Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop &&
            TradeOutcome != TradeVisitOutcome.Pending)
        {
            PostTradeLines = ResolvePostTradeLines(data, day, this, TradeOutcome);
            PostTradeLineIndex = PostTradeLines.Count > 0
                ? Math.Clamp(PostTradeLineIndex, 0, PostTradeLines.Count - 1)
                : 0;
        }
        else
        {
            PostTradeLines = new List<string>();
            PostTradeLineIndex = 0;
        }
    }

    public static List<string> ResolvePostTradeLines(
        GameDataRepository data,
        int day,
        CustomerVisit visit,
        TradeVisitOutcome outcome)
    {
        if (outcome == TradeVisitOutcome.Pending)
        {
            return new List<string>();
        }

        var customer = data.GetCustomer(visit.CustomerId);
        var customerPool = outcome switch
        {
            TradeVisitOutcome.AcceptedSellToShop => customer?.SellAcceptedLines,
            TradeVisitOutcome.AcceptedBuyFromShop => customer?.BuyAcceptedLines,
            TradeVisitOutcome.DeclinedSellToShop => customer?.SellDeclinedLines,
            TradeVisitOutcome.DeclinedBuyFromShop => customer?.BuyDeclinedLines,
            _ => null
        };
        var defaultPool = outcome switch
        {
            TradeVisitOutcome.AcceptedSellToShop => data.NarrativeTexts.DefaultSellAcceptedLines,
            TradeVisitOutcome.AcceptedBuyFromShop => data.NarrativeTexts.DefaultBuyAcceptedLines,
            TradeVisitOutcome.DeclinedSellToShop => data.NarrativeTexts.DefaultSellDeclinedLines,
            TradeVisitOutcome.DeclinedBuyFromShop => data.NarrativeTexts.DefaultBuyDeclinedLines,
            _ => null
        };

        var validPool = CollectValidLineSequences(customerPool);
        if (validPool.Count == 0)
        {
            validPool = CollectValidLineSequences(defaultPool);
        }

        string? itemId = visit.Kind == VisitKind.TradeSellToShop ? visit.OfferItemId : visit.RequestItemId;
        var item = !string.IsNullOrWhiteSpace(itemId) ? data.GetItem(itemId) : null;
        string itemName = item?.Name ?? itemId ?? "东西";
        int price = visit.Kind == VisitKind.TradeSellToShop
            ? (item?.BuyPrice ?? visit.FixedPrice)
            : (item?.SellPrice ?? visit.FixedPrice);

        if (validPool.Count == 0)
        {
            return new List<string> { FallbackPostTradeLine(outcome) };
        }

        int slotSeed = Math.Max(0, visit.QueueSlot - 1);
        int hash = ComputeStableHash($"{day}|{slotSeed}|{visit.VisitId}|{visit.CustomerId}|{itemId}|{(int)outcome}");
        int idx = hash % validPool.Count;
        var selected = validPool[idx];
        var formatted = new List<string>(selected.Count);
        foreach (var raw in selected)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            formatted.Add(raw
                .Replace("{item}", itemName, StringComparison.Ordinal)
                .Replace("{price}", price.ToString(), StringComparison.Ordinal)
                .Trim());
        }

        if (formatted.Count == 0)
        {
            formatted.Add(FallbackPostTradeLine(outcome));
        }
        return formatted;
    }

    private static List<List<string>> CollectValidLineSequences(IReadOnlyList<List<string>>? pool)
    {
        var result = new List<List<string>>();
        if (pool is null) return result;
        foreach (var seq in pool)
        {
            if (seq is { Count: > 0 } && seq.Any(line => !string.IsNullOrWhiteSpace(line)))
            {
                result.Add(seq);
            }
        }
        return result;
    }

    private static string FallbackPostTradeLine(TradeVisitOutcome outcome) => outcome switch
    {
        TradeVisitOutcome.AcceptedSellToShop => "行，钱收好了，谢谢。",
        TradeVisitOutcome.AcceptedBuyFromShop => "拿好了，先走了。",
        TradeVisitOutcome.DeclinedSellToShop => "不要就算了，我先拿回去。",
        TradeVisitOutcome.DeclinedBuyFromShop => "没有就算了，我改天再来。",
        _ => "回见。"
    };

    private static int ComputeStableHash(string value)
    {
        unchecked
        {
            uint hash = 2166136261u;
            foreach (char c in value)
            {
                hash ^= c;
                hash *= 16777619u;
            }
            return (int)(hash & 0x7FFFFFFFu);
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
        int hash = ComputeStableHash($"{day}|{slot}|{item.Id}|{price}");
        var template = customerTemplates is { Count: > 0 }
            ? customerTemplates[hash % customerTemplates.Count]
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
