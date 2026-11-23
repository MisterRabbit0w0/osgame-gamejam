using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class CustomerScheduler
{
    private readonly EconomySystem _economy;

    public CustomerScheduler(EconomySystem economy)
    {
        _economy = economy;
    }

    public List<CustomerVisit> BuildDailyQueue(GameState state, GameDataRepository data)
    {
        var quota = data.Config.GetQuotaForDay(state.Day);
        var queue = new List<CustomerVisit>();
        var usedCustomerIds = new HashSet<string>(StringComparer.Ordinal);
        int serial = 1;

        // 1. Scheduled story visits (priority descending).
        // Cap non-urgent story visits so daily trade cashflow is never starved,
        // while still allowing critical (priority >= 95) or last-day-window events through.
        var maxStoryPerDay = quota <= 5 ? 2 : Math.Min(3, Math.Max(2, quota - 4));
        var storyCount = 0;

        var candidates = data.ScheduledVisits
            .Where(e => IsEventEligible(e, state))
            .OrderByDescending(e => e.Priority)
            .ThenBy(e => e.Id, StringComparer.Ordinal);

        foreach (var evt in candidates)
        {
            if (queue.Count >= quota) break;
            bool isUrgent = evt.Priority >= 95 || evt.MaxDay <= state.Day;
            if (storyCount >= maxStoryPerDay && !isUrgent) continue;
            if (usedCustomerIds.Contains(evt.CustomerId)) continue;

            var customer = data.GetCustomer(evt.CustomerId);
            if (customer is null || !data.Dialogues.ContainsKey(evt.DialogueId)) continue;

            queue.Add(new CustomerVisit
            {
                VisitId = $"d{state.Day}_v{serial++}",
                ScheduledEventId = evt.Id,
                CustomerId = customer.Id,
                DisplayName = customer.Name,
                RoleTitle = customer.RoleTitle,
                PortraitKey = customer.PortraitKey,
                Kind = VisitKind.StoryDialogue,
                DialogueId = evt.DialogueId,
                Greeting = customer.DefaultGreeting
            });
            usedCustomerIds.Add(customer.Id);
            storyCount++;
        }

        // 2. SideQuest 4: Daily collectible enthusiast visits every day
        ItemCategory? collectorCategory = null;
        if (queue.Count < quota &&
            data.Customers.TryGetValue("customer_collector", out var collector) &&
            !usedCustomerIds.Contains(collector.Id))
        {
            var preferredCat = collector.PreferredBuyCategories.Count > 0
                ? collector.PreferredBuyCategories[0]
                : ItemCategory.Collectible;

            queue.Add(new CustomerVisit
            {
                VisitId = $"d{state.Day}_v{serial++}",
                CustomerId = collector.Id,
                DisplayName = collector.Name,
                RoleTitle = collector.RoleTitle,
                PortraitKey = collector.PortraitKey,
                Kind = VisitKind.TradeBuyCategoryFromShop,
                RequestCategory = preferredCat,
                Greeting = collector.DefaultGreeting
            });
            usedCustomerIds.Add(collector.Id);
            collectorCategory = preferredCat;
        }

        // 3. Fill remaining slots with ordinary townsfolk
        var ordinaryPool = data.Customers.Values
            .Where(c => !c.IsStoryCharacter)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var allTradeItems = data.Items.Values
            .Where(i => !i.IsMemorial && i.BuyPrice > 0 && i.SellPrice > 0)
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();

        var remainingSlots = quota - queue.Count;
        if (remainingSlots <= 0 || ordinaryPool.Count == 0 || allTradeItems.Count == 0)
        {
            return queue;
        }

        // Track projected stock so multiple buyers don't all request the same lone item.
        var projectedStock = BuildProjectedStock(state, data, collectorCategory);
        var usedOrdinaryCustomerIds = new HashSet<string>(
            usedCustomerIds.Where(id => ordinaryPool.Any(c => c.Id == id)),
            StringComparer.Ordinal);
        if (usedOrdinaryCustomerIds.Count >= ordinaryPool.Count)
        {
            usedOrdinaryCustomerIds.Clear();
        }
        string? lastOrdinaryCustomerId = queue.Count > 0 ? queue[^1].CustomerId : null;
        var usedOfferItemIds = new HashSet<string>(StringComparer.Ordinal);
        var usedRequestItemIds = new HashSet<string>(StringComparer.Ordinal);

        bool sq2Incomplete = !state.Story.HasFlag("sq2_got_radio");
        bool hasFixRadioActive = state.ActiveCommissions.Any(c => !c.Claimed && c.RecipeId == "comm_fix_radio");
        bool needsBrokenRadio = sq2Incomplete &&
                                _economy.GetItemCount(state, "broken_radio") == 0 &&
                                _economy.GetItemCount(state, "working_radio") == 0 &&
                                !hasFixRadioActive;
        bool needsRadioParts = sq2Incomplete &&
                               _economy.GetItemCount(state, "broken_radio") > 0 &&
                               _economy.GetItemCount(state, "radio_parts") == 0 &&
                               _economy.GetItemCount(state, "working_radio") == 0 &&
                               !hasFixRadioActive;

        bool brokenRadioPityDay = needsBrokenRadio && state.Day is 4 or 7 or 10;
        bool radioPartsPityDay = needsRadioParts && state.Day is 6 or 9 or 12;
        bool brokenRadioOfferedToday = false;
        bool radioPartsOfferedToday = false;

        var ordinaryVisits = new List<CustomerVisit>();
        var buyFromShopCount = 0;
        var sellToShopCount = 0;

        for (int slot = 0; slot < remainingSlots; slot++)
        {
            var remainingProjectedUnits = projectedStock.Values.Sum();
            bool wantToBuyFromShop;

            if (remainingProjectedUnits <= 0)
            {
                wantToBuyFromShop = false;
            }
            else if (state.Cash < 20 && buyFromShopCount == 0)
            {
                // Low-cash rescue: guarantee a buyer when player has sellable stock.
                wantToBuyFromShop = true;
            }
            else if ((brokenRadioPityDay && !brokenRadioOfferedToday || radioPartsPityDay && !radioPartsOfferedToday) &&
                     sellToShopCount == 0 &&
                     slot == remainingSlots - 1)
            {
                wantToBuyFromShop = false;
            }
            else if (sellToShopCount == 0 && slot == remainingSlots - 1)
            {
                wantToBuyFromShop = false;
            }
            else if (buyFromShopCount == 0 && sellToShopCount >= 1)
            {
                wantToBuyFromShop = true;
            }
            else
            {
                double buyChance = remainingProjectedUnits switch
                {
                    <= 4 => 0.35,
                    >= 8 => 0.65,
                    _ => 0.48
                };
                wantToBuyFromShop = DeterministicRng.NextDouble(state) < buyChance;
            }

            if (wantToBuyFromShop)
            {
                var stockedItems = GetStockedItems(projectedStock, data);
                var customer = PickOrdinaryCustomer(
                    state,
                    ordinaryPool,
                    usedOrdinaryCustomerIds,
                    lastOrdinaryCustomerId,
                    c => stockedItems.Any(i => c.BuyPoolItemIds.Contains(i.Id)),
                    requireFilterMatch: false);

                var target = PickBuyTarget(
                    state,
                    customer,
                    stockedItems,
                    allTradeItems,
                    usedRequestItemIds,
                    sq2Incomplete);

                DecrementStock(projectedStock, target.Id);
                usedRequestItemIds.Add(target.Id);
                MarkOrdinaryCustomerUsed(customer.Id, ordinaryPool.Count, usedOrdinaryCustomerIds, ref lastOrdinaryCustomerId);

                ordinaryVisits.Add(new CustomerVisit
                {
                    CustomerId = customer.Id,
                    DisplayName = customer.Name,
                    RoleTitle = customer.RoleTitle,
                    PortraitKey = customer.PortraitKey,
                    Kind = VisitKind.TradeBuyFromShop,
                    RequestItemId = target.Id,
                    FixedPrice = target.SellPrice,
                    Greeting = FormatTradeGreeting(
                        customer.BuyGreetingTemplates,
                        data.NarrativeTexts.DefaultBuyGreetingTemplate,
                        target,
                        target.SellPrice,
                        state.Day,
                        slot)
                });
                buyFromShopCount++;
            }
            else
            {
                string? forcedQuestItemId = null;
                if (brokenRadioPityDay && !brokenRadioOfferedToday && data.Items.ContainsKey("broken_radio"))
                {
                    forcedQuestItemId = "broken_radio";
                }
                else if (radioPartsPityDay && !radioPartsOfferedToday && data.Items.ContainsKey("radio_parts"))
                {
                    forcedQuestItemId = "radio_parts";
                }

                CustomerDef customer;
                ItemDef offer;

                if (forcedQuestItemId is not null)
                {
                    customer = PickOrdinaryCustomer(
                        state,
                        ordinaryPool,
                        usedOrdinaryCustomerIds,
                        lastOrdinaryCustomerId,
                        c => c.SellPoolItemIds.Contains(forcedQuestItemId),
                        requireFilterMatch: true);
                    offer = data.Items[forcedQuestItemId];
                }
                else
                {
                    customer = PickOrdinaryCustomer(
                        state,
                        ordinaryPool,
                        usedOrdinaryCustomerIds,
                        lastOrdinaryCustomerId,
                        preferredFilter: null,
                        requireFilterMatch: false);

                    offer = PickSellOffer(
                        state,
                        customer,
                        data,
                        allTradeItems,
                        usedOfferItemIds,
                        needsBrokenRadio && !brokenRadioOfferedToday,
                        needsRadioParts && !radioPartsOfferedToday);
                }

                usedOfferItemIds.Add(offer.Id);
                if (offer.Id == "broken_radio") brokenRadioOfferedToday = true;
                if (offer.Id == "radio_parts") radioPartsOfferedToday = true;
                MarkOrdinaryCustomerUsed(customer.Id, ordinaryPool.Count, usedOrdinaryCustomerIds, ref lastOrdinaryCustomerId);

                ordinaryVisits.Add(new CustomerVisit
                {
                    CustomerId = customer.Id,
                    DisplayName = customer.Name,
                    RoleTitle = customer.RoleTitle,
                    PortraitKey = customer.PortraitKey,
                    Kind = VisitKind.TradeSellToShop,
                    OfferItemId = offer.Id,
                    FixedPrice = offer.BuyPrice,
                    Greeting = FormatTradeGreeting(
                        customer.SellGreetingTemplates,
                        data.NarrativeTexts.DefaultSellGreetingTemplate,
                        offer,
                        offer.BuyPrice,
                        state.Day,
                        slot)
                });
                sellToShopCount++;
            }
        }

        // When cash is tight, let ordinary buyers arrive before ordinary sellers so the player can sell stock first.
        if (state.Cash < 45)
        {
            ordinaryVisits = ordinaryVisits
                .OrderBy(v => v.Kind == VisitKind.TradeBuyFromShop ? 0 : 1)
                .ToList();
        }
        AvoidConsecutiveDuplicateCustomers(ordinaryVisits);

        foreach (var visit in ordinaryVisits)
        {
            visit.VisitId = $"d{state.Day}_v{serial++}";
            queue.Add(visit);
        }

        return queue;
    }

    private bool IsEventEligible(ScheduledStoryVisitDef evt, GameState state)
    {
        if (state.Day < evt.MinDay || state.Day > evt.MaxDay) return false;
        if (evt.EvenDaysOnly && state.Day % 2 != 0) return false;
        if (evt.OddDaysOnly && state.Day % 2 == 0) return false;

        if (state.Story.CompletedVisitDay.TryGetValue(evt.Id, out var lastDay))
        {
            if (!evt.Repeatable) return false;
            if (state.Day - lastDay < evt.CooldownDays) return false;
        }

        foreach (var flag in evt.RequiredFlags)
        {
            if (!state.Story.HasFlag(flag)) return false;
        }
        foreach (var flag in evt.ForbiddenFlags)
        {
            if (state.Story.HasFlag(flag)) return false;
        }
        foreach (var topic in evt.RequiredTodayTopics)
        {
            if (!state.Story.TodayTopics.Contains(topic)) return false;
        }
        if (!string.IsNullOrWhiteSpace(evt.RequireInventoryItemId) &&
            _economy.GetItemCount(state, evt.RequireInventoryItemId) <= 0)
        {
            return false;
        }

        return true;
    }

    private static Dictionary<string, int> BuildProjectedStock(
        GameState state,
        GameDataRepository data,
        ItemCategory? collectorCategory)
    {
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (itemId, qty) in state.Inventory)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.IsMemorial && def.SellPrice > 0)
            {
                stock[itemId] = qty;
            }
        }

        // Reserve 1 item for the daily Collector visit if a matching collectible is in stock.
        if (collectorCategory.HasValue)
        {
            var collectorMatch = stock
                .Where(kv => kv.Value > 0 && data.GetItem(kv.Key)?.Category == collectorCategory.Value)
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key)
                .FirstOrDefault();

            if (collectorMatch is not null)
            {
                DecrementStock(stock, collectorMatch);
            }
        }

        return stock;
    }

    private static List<ItemDef> GetStockedItems(Dictionary<string, int> projectedStock, GameDataRepository data)
    {
        var list = new List<ItemDef>();
        foreach (var (itemId, qty) in projectedStock)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null)
            {
                list.Add(def);
            }
        }
        list.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.Ordinal));
        return list;
    }

    private static void DecrementStock(Dictionary<string, int> stock, string itemId)
    {
        if (!stock.TryGetValue(itemId, out var qty)) return;
        if (qty <= 1)
        {
            stock.Remove(itemId);
        }
        else
        {
            stock[itemId] = qty - 1;
        }
    }

    private static CustomerDef PickOrdinaryCustomer(
        GameState state,
        List<CustomerDef> ordinaryPool,
        HashSet<string> usedToday,
        string? lastCustomerId,
        Func<CustomerDef, bool>? preferredFilter,
        bool requireFilterMatch)
    {
        var unused = ordinaryPool
            .Where(c => !usedToday.Contains(c.Id) && c.Id != lastCustomerId)
            .ToList();
        if (unused.Count == 0)
        {
            unused = ordinaryPool.Where(c => !usedToday.Contains(c.Id)).ToList();
        }

        var baseCandidates = unused.Count > 0
            ? unused
            : ordinaryPool.Where(c => c.Id != lastCustomerId).ToList();
        if (baseCandidates.Count == 0)
        {
            baseCandidates = ordinaryPool;
        }

        if (preferredFilter is not null)
        {
            var preferredUnused = baseCandidates.Where(preferredFilter).ToList();
            if (preferredUnused.Count > 0)
            {
                return preferredUnused[DeterministicRng.NextInt(state, preferredUnused.Count)];
            }

            if (requireFilterMatch)
            {
                var preferredAny = ordinaryPool.Where(c => c.Id != lastCustomerId && preferredFilter(c)).ToList();
                if (preferredAny.Count > 0)
                {
                    return preferredAny[DeterministicRng.NextInt(state, preferredAny.Count)];
                }

                var fallbackMatch = ordinaryPool.Where(preferredFilter).ToList();
                if (fallbackMatch.Count > 0)
                {
                    return fallbackMatch[DeterministicRng.NextInt(state, fallbackMatch.Count)];
                }
            }
        }

        return baseCandidates[DeterministicRng.NextInt(state, baseCandidates.Count)];
    }

    private static void AvoidConsecutiveDuplicateCustomers(List<CustomerVisit> visits)
    {
        for (int i = 1; i < visits.Count; i++)
        {
            if (visits[i].CustomerId != visits[i - 1].CustomerId) continue;

            for (int j = i + 1; j < visits.Count; j++)
            {
                if (visits[j].CustomerId != visits[i - 1].CustomerId)
                {
                    (visits[i], visits[j]) = (visits[j], visits[i]);
                    break;
                }
            }
        }
    }

    private static void MarkOrdinaryCustomerUsed(
        string customerId,
        int poolCount,
        HashSet<string> usedToday,
        ref string? lastCustomerId)
    {
        usedToday.Add(customerId);
        if (usedToday.Count >= poolCount)
        {
            usedToday.Clear();
        }
        lastCustomerId = customerId;
    }

    private static ItemDef PickBuyTarget(
        GameState state,
        CustomerDef customer,
        List<ItemDef> stockedItems,
        List<ItemDef> allTradeItems,
        HashSet<string> usedRequestItemIds,
        bool sq2Incomplete)
    {
        if (stockedItems.Count > 0 && DeterministicRng.NextDouble(state) < 0.90)
        {
            // Keep quest radio components and collectibles from being poached by ordinary buyers when other stock exists.
            var normalStock = stockedItems
                .Where(i => i.Category != ItemCategory.Collectible &&
                            (!sq2Incomplete || (i.Id != "broken_radio" && i.Id != "radio_parts")))
                .ToList();
            var stockPool = normalStock.Count > 0 ? normalStock : stockedItems;

            var preferredFresh = stockPool
                .Where(i => customer.BuyPoolItemIds.Contains(i.Id) && !usedRequestItemIds.Contains(i.Id))
                .ToList();
            if (preferredFresh.Count > 0)
            {
                return preferredFresh[DeterministicRng.NextInt(state, preferredFresh.Count)];
            }

            var preferredStock = stockPool
                .Where(i => customer.BuyPoolItemIds.Contains(i.Id))
                .ToList();
            if (preferredStock.Count > 0)
            {
                return preferredStock[DeterministicRng.NextInt(state, preferredStock.Count)];
            }

            var freshStock = stockPool
                .Where(i => !usedRequestItemIds.Contains(i.Id))
                .ToList();
            if (freshStock.Count > 0)
            {
                return freshStock[DeterministicRng.NextInt(state, freshStock.Count)];
            }

            return stockPool[DeterministicRng.NextInt(state, stockPool.Count)];
        }

        var pool = allTradeItems.Where(i => customer.BuyPoolItemIds.Contains(i.Id)).ToList();
        if (pool.Count == 0) pool = allTradeItems;

        var freshPool = pool.Where(i => !usedRequestItemIds.Contains(i.Id)).ToList();
        if (freshPool.Count > 0) pool = freshPool;

        return pool[DeterministicRng.NextInt(state, pool.Count)];
    }

    private static ItemDef PickSellOffer(
        GameState state,
        CustomerDef customer,
        GameDataRepository data,
        List<ItemDef> allTradeItems,
        HashSet<string> usedOfferItemIds,
        bool boostBrokenRadio,
        bool boostRadioParts)
    {
        // Boost SideQuest 2 radio components during early-mid game so the player can reliably craft working_radio.
        if (boostBrokenRadio &&
            state.Day is >= 2 and <= 12 &&
            customer.SellPoolItemIds.Contains("broken_radio") &&
            data.Items.TryGetValue("broken_radio", out var brokenRadio) &&
            state.Cash >= brokenRadio.BuyPrice &&
            DeterministicRng.NextDouble(state) < 0.40)
        {
            return brokenRadio;
        }

        if (boostRadioParts &&
            state.Day is >= 3 and <= 14 &&
            customer.SellPoolItemIds.Contains("radio_parts") &&
            data.Items.TryGetValue("radio_parts", out var radioParts) &&
            state.Cash >= radioParts.BuyPrice &&
            DeterministicRng.NextDouble(state) < 0.45)
        {
            return radioParts;
        }

        var pool = allTradeItems.Where(i => customer.SellPoolItemIds.Contains(i.Id)).ToList();
        if (pool.Count == 0) pool = allTradeItems;

        var freshPool = pool.Where(i => !usedOfferItemIds.Contains(i.Id)).ToList();
        if (freshPool.Count > 0)
        {
            pool = freshPool;
        }

        var affordable = pool.Where(i => i.BuyPrice <= state.Cash).ToList();
        if (affordable.Count > 0 && (state.Cash < 60 || DeterministicRng.NextDouble(state) < 0.85))
        {
            return affordable[DeterministicRng.NextInt(state, affordable.Count)];
        }
        return pool[DeterministicRng.NextInt(state, pool.Count)];
    }

    private static string FormatTradeGreeting(
        List<string> customerTemplates,
        string fallbackTemplate,
        ItemDef item,
        int price,
        int day,
        int slot)
    {
        var template = customerTemplates.Count > 0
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
