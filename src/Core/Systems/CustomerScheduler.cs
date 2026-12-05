using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class CustomerScheduler
{
    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;

    public InventoryEncounterDirector Director { get; }
    public EncounterDecisionTrace? LastDecisionTrace => Director.LastDecisionTrace;
    public IReadOnlyList<EncounterDecisionTrace> RecentDecisionTraces => Director.RecentDecisionTraces;

    public CustomerScheduler(EconomySystem economy, StoryProcessor? story = null)
    {
        _economy = economy;
        _story = story ?? new StoryProcessor(economy);
        Director = new InventoryEncounterDirector(_economy, _story, _story.Commissions);
    }

    public CustomerVisit? PickStoryEventForSlot(
        GameState state,
        GameDataRepository data,
        DayPeriod period,
        PhaseMoment moment)
    {
        var candidates = _story.GetEligibleStoryVisitsForSlot(state, data, period, moment);
        if (candidates.Count == 0)
        {
            return null;
        }

        var plan = candidates
            .OrderByDescending(p => p.IsLastChance ? 1 : 0)
            .ThenByDescending(p => p.IsUrgent ? 1 : 0)
            .ThenByDescending(p => p.Event.Priority)
            .ThenBy(p => p.Event.Id, StringComparer.Ordinal)
            .First();

        bool isClosingBefore = period == DayPeriod.Closing && moment == PhaseMoment.Before;
        int quota = state.DayQuota > 0 ? state.DayQuota : data.Config.GetQuotaForDay(state.Day);
        string visitId = isClosingBefore
            ? $"d{state.Day}_closing"
            : $"d{state.Day}_{period.ToString().ToLowerInvariant()}_{moment.ToString().ToLowerInvariant()}_{plan.Event.Id}";
        int queueSlot = isClosingBefore ? Math.Max(1, quota) + 1 : 0;

        return SpawnStoryVisit(state, data, plan, queueSlot, visitId, isClosing: true);
    }

    public CustomerVisit? PickNextVisitor(GameState state, GameDataRepository data)
    {
        int quota = state.DayQuota > 0 ? state.DayQuota : data.Config.GetQuotaForDay(state.Day);
        if (quota <= 0)
        {
            return null;
        }

        int forenoonQuota = state.ForenoonQuota;
        int afternoonQuota = state.AfternoonQuota;
        if (forenoonQuota <= 0 && afternoonQuota <= 0)
        {
            (forenoonQuota, afternoonQuota) = GameConfig.SplitDailyQuota(quota);
        }

        int served = state.TodayLedger.CustomersServed;

        // Enforce Plan A period boundary when called during Forenoon.During or Afternoon.During.
        if (state.Period == DayPeriod.Forenoon && state.Moment == PhaseMoment.During && state.ForenoonServed >= forenoonQuota)
        {
            return null;
        }
        if (state.Period == DayPeriod.Afternoon && state.Moment == PhaseMoment.During && state.AfternoonServed >= afternoonQuota)
        {
            return null;
        }

        // Closing hook (Closing.Before / legacy AtClosing: true): fires after all DayQuota regular customers finish,
        // before closing settlement, without incrementing CustomersServed.
        if (served >= quota)
        {
            return PickStoryEventForSlot(state, data, DayPeriod.Closing, PhaseMoment.Before);
        }

        int nextSlot = served + 1;
        int remainingSlots = quota - served;
        var activePeriod = state.Period == DayPeriod.Afternoon ? DayPeriod.Afternoon : DayPeriod.Forenoon;
        var eligibleStories = _story.GetEligibleStoryVisitsForSlot(state, data, activePeriod, PhaseMoment.During);

        // 1. Pinned exact-slot story visits whose target slot is now (or missed/displaced earlier).
        var pinnedDue = eligibleStories
            .Where(p => p.CustomerSlot.HasValue && ResolveTargetSlot(p.CustomerSlot.Value, quota) <= nextSlot)
            .OrderByDescending(p => ResolveTargetSlot(p.CustomerSlot!.Value, quota) == nextSlot ? 1 : 0)
            .ThenByDescending(p => p.Event.Priority)
            .ThenBy(p => p.Event.Id, StringComparer.Ordinal)
            .FirstOrDefault();

        if (pinnedDue is not null)
        {
            return SpawnStoryVisit(state, data, pinnedDue, nextSlot, $"d{state.Day}_v{nextSlot}", isClosing: false);
        }

        // Count future pinned stories (deduplicated by customer) so unpinned stories respect
        // daily caps, trade-slot reservation, and last-ordinary-slot pity guarantees.
        var futurePinned = CollectFuturePinnedStories(eligibleStories, nextSlot, quota);
        int futurePinnedCount = futurePinned.Count;

        // 2. Unpinned story visits (ordered: last-chance -> urgent -> priority -> id).
        int maxStoryPerDay = quota <= 5 ? 2 : 3;
        int reservedForTrade = quota >= 4 ? 1 : 0;
        int maxUrgentNonPinned = Math.Max(2, quota - reservedForTrade);
        int effectiveStoryCount = state.TodayStoryCount + futurePinnedCount;

        var unpinnedStory = eligibleStories
            .Where(p => !p.CustomerSlot.HasValue)
            .OrderByDescending(p => p.IsLastChance ? 1 : 0)
            .ThenByDescending(p => p.IsUrgent ? 1 : 0)
            .ThenByDescending(p => p.Event.Priority)
            .ThenBy(p => p.Event.Id, StringComparer.Ordinal)
            .FirstOrDefault(p =>
                p.IsUrgent
                    ? effectiveStoryCount < maxUrgentNonPinned
                    : effectiveStoryCount < maxStoryPerDay);

        if (unpinnedStory is not null)
        {
            return SpawnStoryVisit(state, data, unpinnedStory, nextSlot, $"d{state.Day}_v{nextSlot}", isClosing: false);
        }

        // 3. Ordinary trade visitor.
        int afternoonBlockedByStories = state.Period == DayPeriod.Forenoon
            ? CountAfternoonBlockedByStories(
                _story.GetEligibleStoryVisitsForSlot(state, data, DayPeriod.Afternoon, PhaseMoment.During),
                afternoonQuota,
                forenoonQuota,
                quota,
                futurePinned,
                effectiveStoryCount,
                maxStoryPerDay,
                maxUrgentNonPinned)
            : 0;
        int remainingOrdinarySlots = Math.Max(1, remainingSlots - futurePinnedCount - afternoonBlockedByStories);
        bool isLastOrdinarySlot = remainingSlots - futurePinnedCount - afternoonBlockedByStories <= 1;
        var reservedCustomerIds = eligibleStories
            .Where(p => !p.Event.AllowSameCustomerMultipleVisits)
            .Select(p => p.Customer.Id)
            .ToHashSet(StringComparer.Ordinal);

        if (data.Config.EncounterDirector is null || data.Config.EncounterDirector.Enabled)
        {
            return Director.SelectOrdinaryVisit(
                state,
                data,
                nextSlot,
                isLastOrdinarySlot,
                remainingOrdinarySlots,
                reservedCustomerIds);
        }

        return SpawnOrdinaryVisit(state, data, nextSlot, isLastOrdinarySlot, reservedCustomerIds);
    }

    internal static int ResolveTargetSlot(int customerSlot, int quota)
    {
        if (customerSlot < 0)
        {
            return Math.Clamp(quota + customerSlot + 1, 1, quota);
        }
        return Math.Clamp(customerSlot, 1, quota);
    }

    private static List<PlannedStoryVisit> CollectFuturePinnedStories(List<PlannedStoryVisit> eligibleStories, int nextSlot, int quota)
    {
        var countedCustomers = new HashSet<string>(StringComparer.Ordinal);
        var planned = new List<PlannedStoryVisit>();
        foreach (var plan in eligibleStories
                     .Where(p => p.CustomerSlot.HasValue && ResolveTargetSlot(p.CustomerSlot.Value, quota) > nextSlot)
                     .OrderByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            if (!plan.Event.AllowSameCustomerMultipleVisits && !countedCustomers.Add(plan.Customer.Id))
            {
                continue;
            }
            planned.Add(plan);
        }
        return planned;
    }

    private static int CountAfternoonBlockedByStories(
        List<PlannedStoryVisit> afternoonStories,
        int afternoonQuota,
        int forenoonQuota,
        int quota,
        List<PlannedStoryVisit> futurePinnedInCurrentPeriod,
        int effectiveStoryCount,
        int maxStoryPerDay,
        int maxUrgentNonPinned)
    {
        if (afternoonQuota <= 0 || afternoonStories.Count == 0)
        {
            return 0;
        }

        var alreadyCountedEventIds = new HashSet<string>(StringComparer.Ordinal);
        var countedCustomers = new HashSet<string>(StringComparer.Ordinal);
        int pinnedOverflowIntoAfternoon = 0;
        foreach (var plan in futurePinnedInCurrentPeriod)
        {
            alreadyCountedEventIds.Add(plan.Event.Id);
            if (!plan.Event.AllowSameCustomerMultipleVisits)
            {
                countedCustomers.Add(plan.Customer.Id);
            }
            if (plan.CustomerSlot.HasValue && ResolveTargetSlot(plan.CustomerSlot.Value, quota) > forenoonQuota)
            {
                pinnedOverflowIntoAfternoon++;
            }
        }

        int remainingAfternoonCapacity = Math.Max(0, afternoonQuota - pinnedOverflowIntoAfternoon);
        if (remainingAfternoonCapacity <= 0)
        {
            return 0;
        }

        int blocked = 0;

        // 1. Pinned Afternoon story visits always consume Afternoon slots (unconstrained by unpinned caps)
        //    and increment the running story count seen by subsequent unpinned Afternoon visits.
        foreach (var plan in afternoonStories
                     .Where(p => p.CustomerSlot.HasValue && !alreadyCountedEventIds.Contains(p.Event.Id))
                     .OrderByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            if (blocked >= remainingAfternoonCapacity)
            {
                return remainingAfternoonCapacity;
            }
            if (!plan.Event.AllowSameCustomerMultipleVisits && !countedCustomers.Add(plan.Customer.Id))
            {
                continue;
            }
            alreadyCountedEventIds.Add(plan.Event.Id);
            blocked++;
            effectiveStoryCount++;
        }

        // 2. Unpinned Afternoon story visits mirror Afternoon's exact priority and caps:
        //    urgent/last-chance up to maxUrgentNonPinned, non-urgent up to maxStoryPerDay.
        foreach (var plan in afternoonStories
                     .Where(p => !p.CustomerSlot.HasValue && !alreadyCountedEventIds.Contains(p.Event.Id))
                     .OrderByDescending(p => p.IsLastChance ? 1 : 0)
                     .ThenByDescending(p => p.IsUrgent ? 1 : 0)
                     .ThenByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            if (blocked >= remainingAfternoonCapacity)
            {
                return remainingAfternoonCapacity;
            }
            if (!plan.Event.AllowSameCustomerMultipleVisits && countedCustomers.Contains(plan.Customer.Id))
            {
                continue;
            }

            int cap = (plan.IsUrgent || plan.IsLastChance) ? maxUrgentNonPinned : maxStoryPerDay;
            if (effectiveStoryCount >= cap)
            {
                continue;
            }

            if (!plan.Event.AllowSameCustomerMultipleVisits)
            {
                countedCustomers.Add(plan.Customer.Id);
            }
            blocked++;
            effectiveStoryCount++;
        }

        return blocked;
    }

    private static CustomerVisit SpawnStoryVisit(
        GameState state,
        GameDataRepository data,
        PlannedStoryVisit plan,
        int queueSlot,
        string visitId,
        bool isClosing)
    {
        var visit = new CustomerVisit
        {
            VisitId = visitId,
            ScheduledEventId = plan.Event.Id,
            StoryArcId = plan.Event.StoryArcId,
            QueueSlot = queueSlot,
            CustomerId = plan.Customer.Id,
            Kind = VisitKind.StoryDialogue,
            DialogueId = plan.DialogueId,
            EntryNodeId = data.GetDialogue(plan.DialogueId)?.EntryNodeId
        };
        visit.Hydrate(data, state.Day);

        state.TodayTriggeredEventIds.Add(plan.Event.Id);
        if (!isClosing)
        {
            state.TodayStoryCount++;
            state.TodayVisitedCustomerIds.Add(plan.Customer.Id);
        }

        return visit;
    }

    private CustomerVisit? SpawnOrdinaryVisit(
        GameState state,
        GameDataRepository data,
        int nextSlot,
        bool isLastOrdinarySlot,
        HashSet<string> reservedCustomerIds)
    {
        var ordinaryPool = data.Customers.Values
            .Where(c => !c.IsStoryCharacter)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var allTradeItems = data.Items.Values
            .Where(i => !i.StoryTradeOnly && !i.IsNonSellableKeepsake && i.BuyPrice > 0 && i.SellPrice > 0)
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();

        if (ordinaryPool.Count == 0 || allTradeItems.Count == 0)
        {
            return null;
        }

        var activeDirectives = _story.GetActiveItemDirectives(state, data);
        var protectedItemIds = activeDirectives
            .Where(d => d.ProtectFromOrdinaryBuyers)
            .Select(d => d.ItemId)
            .ToHashSet(StringComparer.Ordinal);
        var pityItemIds = activeDirectives
            .Where(d => d.PityDays.Contains(state.Day))
            .Select(d => d.ItemId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var boostDirectives = activeDirectives
            .Where(d => d.BoostChance > 0 &&
                        (!d.BoostMinDay.HasValue || state.Day >= d.BoostMinDay.Value) &&
                        (!d.BoostMaxDay.HasValue || state.Day <= d.BoostMaxDay.Value))
            .ToList();

        var liveStock = GetLiveTradableStock(state, data);
        double buyProbability = Math.Clamp(data.Config.NormalNpcBuyProbability, 0.0, 1.0);

        // Cash-tight buyer bias at draw time when sellable stock exists.
        if (state.Cash < 45 && liveStock.Count > 0)
        {
            buyProbability = Math.Max(buyProbability, 0.75);
        }
        if (state.Cash < data.Config.DailyUtilityCost && liveStock.Count > 0)
        {
            buyProbability = Math.Max(buyProbability, 0.85);
        }

        bool wantToBuyFromShop = DeterministicRng.NextDouble(state) < buyProbability;

        // FTUE pacing: guarantee Day 1's first ordinary visitor is a buyer requesting an in-stock
        // item so every new player practices cabinet-to-counter drag-and-drop during Forenoon.
        bool isDay1FirstOrdinary = state.Day == 1 &&
                                   state.TodayVisitedOrdinaryCustomerIds.Count == 0 &&
                                   state.TodayOrdinarySellerCount == 0 &&
                                   liveStock.Count > 0;
        if (isDay1FirstOrdinary)
        {
            wantToBuyFromShop = true;
        }

        // Pity-day last-slot seller guarantee (overrides both RNG and cash-tight bias).
        if (wantToBuyFromShop &&
            isLastOrdinarySlot &&
            state.TodayOrdinarySellerCount == 0 &&
            pityItemIds.Any(id => !state.TodayOfferedItemIds.Contains(id) && data.Items.ContainsKey(id)))
        {
            wantToBuyFromShop = false;
        }

        CustomerVisit visit;
        if (wantToBuyFromShop)
        {
            var stockedItems = GetStockedItems(liveStock, data);
            var customer = PickOrdinaryCustomer(
                state,
                ordinaryPool,
                reservedCustomerIds,
                stockedItems.Count > 0
                    ? c => stockedItems.Any(i => c.BuyPoolItemIds.Contains(i.Id))
                    : null,
                requireFilterMatch: false);

            var ftueStockedPool = isDay1FirstOrdinary
                ? stockedItems.Where(i => !protectedItemIds.Contains(i.Id)).ToList()
                : null;
            var candidatePool = ftueStockedPool is { Count: > 0 } ? ftueStockedPool : allTradeItems;

            var target = PickBuyTarget(
                state,
                data.Config,
                customer,
                liveStock,
                candidatePool,
                state.TodayRequestedItemIds,
                protectedItemIds);

            state.TodayRequestedItemIds.Add(target.Id);
            MarkOrdinaryCustomerUsed(state, customer.Id, ordinaryPool.Count);

            visit = new CustomerVisit
            {
                VisitId = $"d{state.Day}_v{nextSlot}",
                QueueSlot = nextSlot,
                CustomerId = customer.Id,
                Kind = VisitKind.TradeBuyFromShop,
                RequestItemId = target.Id
            };
        }
        else
        {
            var forcedQuestItemId = pityItemIds.FirstOrDefault(id =>
                !state.TodayOfferedItemIds.Contains(id) && data.Items.ContainsKey(id));

            CustomerDef customer;
            ItemDef offer;

            if (forcedQuestItemId is not null)
            {
                customer = PickOrdinaryCustomer(
                    state,
                    ordinaryPool,
                    reservedCustomerIds,
                    c => c.SellPoolItemIds.Contains(forcedQuestItemId),
                    requireFilterMatch: true);
                offer = data.Items[forcedQuestItemId];
            }
            else
            {
                customer = PickOrdinaryCustomer(
                    state,
                    ordinaryPool,
                    reservedCustomerIds,
                    preferredFilter: null,
                    requireFilterMatch: false);

                offer = PickSellOffer(
                    state,
                    customer,
                    data,
                    allTradeItems,
                    state.TodayOfferedItemIds,
                    boostDirectives);
            }

            state.TodayOrdinarySellerCount++;
            state.TodayOfferedItemIds.Add(offer.Id);
            MarkOrdinaryCustomerUsed(state, customer.Id, ordinaryPool.Count);

            visit = new CustomerVisit
            {
                VisitId = $"d{state.Day}_v{nextSlot}",
                QueueSlot = nextSlot,
                CustomerId = customer.Id,
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = offer.Id
            };
        }

        visit.Hydrate(data, state.Day);
        return visit;
    }

    private Dictionary<string, int> GetLiveTradableStock(GameState state, GameDataRepository data)
    {
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawCounts = _economy.GetStockCountsByItemId(state, includeCounter: true, includePending: true);
        foreach (var (itemId, qty) in rawCounts)
        {
            if (qty <= 0) continue;
            var def = data.GetItem(itemId);
            if (def is not null && !def.StoryTradeOnly && !def.IsNonSellableKeepsake && def.SellPrice > 0)
            {
                stock[itemId] = qty;
            }
        }
        return stock;
    }

    private static List<ItemDef> GetStockedItems(Dictionary<string, int> stock, GameDataRepository data)
    {
        var list = new List<ItemDef>();
        foreach (var (itemId, qty) in stock)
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

    private static CustomerDef PickOrdinaryCustomer(
        GameState state,
        List<CustomerDef> ordinaryPool,
        HashSet<string> reservedCustomerIds,
        Func<CustomerDef, bool>? preferredFilter,
        bool requireFilterMatch)
    {
        var usedToday = state.TodayVisitedOrdinaryCustomerIds;
        var lastCustomerId = state.LastOrdinaryCustomerId;

        var candidates = ordinaryPool
            .Where(c => !usedToday.Contains(c.Id) && c.Id != lastCustomerId && !reservedCustomerIds.Contains(c.Id))
            .ToList();
        if (candidates.Count == 0)
        {
            candidates = ordinaryPool
                .Where(c => !usedToday.Contains(c.Id) && c.Id != lastCustomerId)
                .ToList();
        }
        if (candidates.Count == 0)
        {
            candidates = ordinaryPool
                .Where(c => c.Id != lastCustomerId && !reservedCustomerIds.Contains(c.Id))
                .ToList();
        }
        if (candidates.Count == 0)
        {
            candidates = ordinaryPool.Where(c => c.Id != lastCustomerId).ToList();
        }
        if (candidates.Count == 0)
        {
            candidates = ordinaryPool;
        }

        if (preferredFilter is not null)
        {
            var preferred = candidates.Where(preferredFilter).ToList();
            if (preferred.Count > 0)
            {
                return preferred[DeterministicRng.NextInt(state, preferred.Count)];
            }

            if (requireFilterMatch)
            {
                var preferredNonConsecutive = ordinaryPool
                    .Where(c => c.Id != lastCustomerId && !reservedCustomerIds.Contains(c.Id) && preferredFilter(c))
                    .ToList();
                if (preferredNonConsecutive.Count > 0)
                {
                    return preferredNonConsecutive[DeterministicRng.NextInt(state, preferredNonConsecutive.Count)];
                }

                var preferredAnyOther = ordinaryPool
                    .Where(c => c.Id != lastCustomerId && preferredFilter(c))
                    .ToList();
                if (preferredAnyOther.Count > 0)
                {
                    return preferredAnyOther[DeterministicRng.NextInt(state, preferredAnyOther.Count)];
                }

                var fallbackMatch = ordinaryPool.Where(preferredFilter).ToList();
                if (fallbackMatch.Count > 0)
                {
                    return fallbackMatch[DeterministicRng.NextInt(state, fallbackMatch.Count)];
                }
            }
        }

        return candidates[DeterministicRng.NextInt(state, candidates.Count)];
    }

    private static void MarkOrdinaryCustomerUsed(GameState state, string customerId, int poolCount)
    {
        state.TodayVisitedCustomerIds.Add(customerId);
        state.TodayVisitedOrdinaryCustomerIds.Add(customerId);
        if (state.TodayVisitedOrdinaryCustomerIds.Count >= poolCount)
        {
            state.TodayVisitedOrdinaryCustomerIds.Clear();
        }
        state.LastOrdinaryCustomerId = customerId;
    }

    private static ItemDef PickBuyTarget(
        GameState state,
        GameConfig config,
        CustomerDef customer,
        Dictionary<string, int> liveStock,
        List<ItemDef> allTradeItems,
        HashSet<string> usedRequestItemIds,
        HashSet<string> protectedItemIds)
    {
        double inStockWeight = config.NormalNpcInStockBuyWeight > 0 ? config.NormalNpcInStockBuyWeight : 20.0;
        double outOfStockWeight = config.NormalNpcOutOfStockBuyWeight >= 0 ? config.NormalNpcOutOfStockBuyWeight : 1.0;
        double preferredMul = config.NormalNpcPreferredItemMultiplier > 0 ? config.NormalNpcPreferredItemMultiplier : 1.5;

        bool hasNonProtectedStock = liveStock.Any(kv =>
            kv.Value > 0 && !protectedItemIds.Contains(kv.Key));

        var weights = new double[allTradeItems.Count];
        double totalWeight = 0.0;

        for (int i = 0; i < allTradeItems.Count; i++)
        {
            var item = allTradeItems[i];
            bool inStock = liveStock.GetValueOrDefault(item.Id) > 0;

            double weight;
            if (inStock)
            {
                // Avoid poaching quest-protected items when other stock is available.
                bool isProtectedQuestPart = hasNonProtectedStock && protectedItemIds.Contains(item.Id);
                weight = isProtectedQuestPart ? 0.0 : inStockWeight;
            }
            else
            {
                // When cash is below tonight's utility bill and sellable non-protected stock sits on the shelf,
                // avoid unfair multi-stockout RNG starvation while preserving overspend bankruptcy tension.
                weight = (state.Cash < config.DailyUtilityCost && hasNonProtectedStock) ? 0.0 : outOfStockWeight;
            }

            if (customer.BuyPoolItemIds.Contains(item.Id))
            {
                weight *= preferredMul;
            }

            if (usedRequestItemIds.Contains(item.Id))
            {
                weight *= 0.25;
            }

            weights[i] = weight;
            totalWeight += weight;
        }

        if (totalWeight <= 0.0)
        {
            return allTradeItems[DeterministicRng.NextInt(state, allTradeItems.Count)];
        }

        double roll = DeterministicRng.NextDouble(state) * totalWeight;
        double cumulative = 0.0;
        for (int i = 0; i < allTradeItems.Count; i++)
        {
            cumulative += weights[i];
            if (roll < cumulative)
            {
                return allTradeItems[i];
            }
        }

        return allTradeItems[^1];
    }

    private static ItemDef PickSellOffer(
        GameState state,
        CustomerDef customer,
        GameDataRepository data,
        List<ItemDef> allTradeItems,
        HashSet<string> offeredItemIds,
        List<StoryItemDirectiveDef> boostDirectives)
    {
        foreach (var directive in boostDirectives)
        {
            if (offeredItemIds.Contains(directive.ItemId)) continue;
            if (!customer.SellPoolItemIds.Contains(directive.ItemId)) continue;
            if (!data.Items.TryGetValue(directive.ItemId, out var boostedItem)) continue;
            if (state.Cash < boostedItem.BuyPrice) continue;
            if (DeterministicRng.NextDouble(state) < directive.BoostChance)
            {
                return boostedItem;
            }
        }

        var pool = allTradeItems.Where(i => customer.SellPoolItemIds.Contains(i.Id)).ToList();
        if (pool.Count == 0) pool = allTradeItems;

        var freshPool = pool.Where(i => !offeredItemIds.Contains(i.Id)).ToList();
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
}
