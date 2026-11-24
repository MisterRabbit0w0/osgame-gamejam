using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class CustomerScheduler
{
    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;

    public CustomerScheduler(EconomySystem economy, StoryProcessor? story = null)
    {
        _economy = economy;
        _story = story ?? new StoryProcessor(economy);
    }

    public List<CustomerVisit> BuildDailyQueue(GameState state, GameDataRepository data)
    {
        var quota = data.Config.GetQuotaForDay(state.Day);
        if (quota <= 0)
        {
            return new List<CustomerVisit>();
        }

        var slots = new CustomerVisit?[quota];
        var usedCustomerIds = new HashSet<string>(StringComparer.Ordinal);

        // 1. Gather planned story visits and data-driven recurring trade visits via StoryProcessor.
        var plannedStories = _story.PlanDailyStoryVisits(state, data, quota);
        var activeRecurring = _story.GetActiveRecurringVisits(state, data);
        var reservedCategories = new List<ItemCategory>();
        var reservedItemIds = new List<string>();

        void TryPlaceRecurring(RecurringTradeVisitDef rule, int placedIdx)
        {
            if (placedIdx < 0) return;
            if (usedCustomerIds.Contains(rule.CustomerId)) return;
            if (!data.Customers.TryGetValue(rule.CustomerId, out var customer)) return;

            var visit = BuildRecurringTradeVisit(rule, customer, data, state.Day, placedIdx + 1);
            if (visit is null) return;

            slots[placedIdx] = visit;
            usedCustomerIds.Add(customer.Id);

            if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
            {
                reservedCategories.Add(visit.RequestCategory.Value);
            }
            else if (visit.Kind == VisitKind.TradeBuyFromShop && !string.IsNullOrWhiteSpace(visit.RequestItemId))
            {
                reservedItemIds.Add(visit.RequestItemId);
            }
        }

        // 1a. Pinned exact-slot story visits first (higher priority wins target slot; conflicts shift to nearest free slot).
        foreach (var plan in plannedStories
                     .Where(p => p.CustomerSlot.HasValue)
                     .OrderByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            var targetIdx = ResolveSlotIndex(plan.CustomerSlot!.Value, quota);
            var placedIdx = FindNearestFreeSlot(slots, targetIdx, plan.MinCustomerSlot, plan.MaxCustomerSlot);
            if (placedIdx < 0) continue;

            slots[placedIdx] = CreateStoryVisit(plan, placedIdx + 1);
            usedCustomerIds.Add(plan.Customer.Id);
        }

        // 1b. Pinned exact-slot recurring visits (placed before unpinned visits so unpinned stories never steal their slot).
        foreach (var rule in activeRecurring.Where(r => r.Time?.CustomerSlot.HasValue == true))
        {
            if (usedCustomerIds.Contains(rule.CustomerId)) continue;
            var targetIdx = ResolveSlotIndex(rule.Time!.CustomerSlot!.Value, quota);
            var placedIdx = FindNearestFreeSlot(slots, targetIdx, rule.Time.MinCustomerSlot, rule.Time.MaxCustomerSlot);
            TryPlaceRecurring(rule, placedIdx);
        }

        // 1c. Windowed story visits (MinCustomerSlot / MaxCustomerSlot without exact CustomerSlot).
        foreach (var plan in plannedStories
                     .Where(p => !p.CustomerSlot.HasValue && (p.MinCustomerSlot.HasValue || p.MaxCustomerSlot.HasValue))
                     .OrderByDescending(p => p.IsUrgent ? 1 : 0)
                     .ThenByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            var placedIdx = FindFirstFreeSlotInWindow(slots, plan.MinCustomerSlot, plan.MaxCustomerSlot);
            if (placedIdx < 0) continue;

            slots[placedIdx] = CreateStoryVisit(plan, placedIdx + 1);
            usedCustomerIds.Add(plan.Customer.Id);
        }

        // 1d. Windowed recurring visits.
        foreach (var rule in activeRecurring.Where(r =>
                     r.Time is { CustomerSlot: null } &&
                     (r.Time.MinCustomerSlot.HasValue || r.Time.MaxCustomerSlot.HasValue)))
        {
            if (usedCustomerIds.Contains(rule.CustomerId)) continue;
            var placedIdx = FindFirstFreeSlotInWindow(slots, rule.Time!.MinCustomerSlot, rule.Time.MaxCustomerSlot);
            TryPlaceRecurring(rule, placedIdx);
        }

        // 1e. Unpinned story visits take earliest free slots in priority order.
        foreach (var plan in plannedStories
                     .Where(p => !p.CustomerSlot.HasValue && !p.MinCustomerSlot.HasValue && !p.MaxCustomerSlot.HasValue)
                     .OrderByDescending(p => p.IsUrgent ? 1 : 0)
                     .ThenByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            var placedIdx = FindFirstFreeSlot(slots);
            if (placedIdx < 0) continue;

            slots[placedIdx] = CreateStoryVisit(plan, placedIdx + 1);
            usedCustomerIds.Add(plan.Customer.Id);
        }

        // 2. Unpinned data-driven recurring trade visits (e.g. SideQuest 4 daily collectible enthusiast).
        foreach (var rule in activeRecurring.Where(r =>
                     r.Time is null ||
                     (!r.Time.CustomerSlot.HasValue && !r.Time.MinCustomerSlot.HasValue && !r.Time.MaxCustomerSlot.HasValue)))
        {
            if (usedCustomerIds.Contains(rule.CustomerId)) continue;
            var placedIdx = FindFirstFreeSlot(slots);
            TryPlaceRecurring(rule, placedIdx);
        }

        // 3. Fill remaining free slots with ordinary townsfolk.
        var freeIndices = new List<int>();
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is null)
            {
                freeIndices.Add(i);
            }
        }

        var ordinaryPool = data.Customers.Values
            .Where(c => !c.IsStoryCharacter)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var allTradeItems = data.Items.Values
            .Where(i => !i.IsMemorial && i.BuyPrice > 0 && i.SellPrice > 0)
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();

        if (freeIndices.Count > 0 && ordinaryPool.Count > 0 && allTradeItems.Count > 0)
        {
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

            var projectedStock = BuildProjectedStock(state, data, reservedCategories, reservedItemIds);
            var usedOrdinaryCustomerIds = new HashSet<string>(
                usedCustomerIds.Where(id => ordinaryPool.Any(c => c.Id == id)),
                StringComparer.Ordinal);
            if (usedOrdinaryCustomerIds.Count >= ordinaryPool.Count)
            {
                usedOrdinaryCustomerIds.Clear();
            }

            string? lastOrdinaryCustomerId = null;
            var usedOfferItemIds = new HashSet<string>(StringComparer.Ordinal);
            var usedRequestItemIds = new HashSet<string>(StringComparer.Ordinal);
            var offeredDirectiveItems = new HashSet<string>(StringComparer.Ordinal);

            var ordinaryVisits = new List<CustomerVisit>();
            var buyFromShopCount = 0;
            var sellToShopCount = 0;
            int remainingSlots = freeIndices.Count;

            for (int slot = 0; slot < remainingSlots; slot++)
            {
                var remainingProjectedUnits = projectedStock.Values.Sum();
                int pendingPityCount = pityItemIds.Count(id => !offeredDirectiveItems.Contains(id));
                int slotsLeftAfterThis = remainingSlots - 1 - slot;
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
                else if (pendingPityCount > 0 && pendingPityCount >= slotsLeftAfterThis + 1)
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
                        protectedItemIds);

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
                    var forcedQuestItemId = pityItemIds.FirstOrDefault(id =>
                        !offeredDirectiveItems.Contains(id) && data.Items.ContainsKey(id));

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
                            boostDirectives,
                            offeredDirectiveItems);
                    }

                    usedOfferItemIds.Add(offer.Id);
                    offeredDirectiveItems.Add(offer.Id);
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

            for (int i = 0; i < freeIndices.Count && i < ordinaryVisits.Count; i++)
            {
                slots[freeIndices[i]] = ordinaryVisits[i];
            }
        }

        // 4. Compact populated slots into the final ordered daily queue and stamp VisitId + QueueSlot.
        var queue = new List<CustomerVisit>(quota);
        int serial = 1;
        for (int i = 0; i < slots.Length; i++)
        {
            var visit = slots[i];
            if (visit is null) continue;
            visit.VisitId = $"d{state.Day}_v{serial}";
            visit.QueueSlot = serial;
            serial++;
            queue.Add(visit);
        }

        return queue;
    }

    /// <summary>
    /// Dynamically injects newly eligible same-day story visits (unlocked during CustomerServe via reading
    /// the newspaper, reading mail, or completing an earlier customer's dialogue/trade) into remaining
    /// unserved ordinary customer slots (index &gt; CurrentCustomerIndex).
    /// Preserves TodayQueue.Count, existing QueueSlot numbers, current/past visits, and existing
    /// story/recurring visits while honoring CustomerSlot/MinCustomerSlot/MaxCustomerSlot + fallback,
    /// daily story caps, and character deduplication.
    /// </summary>
    public int RefreshRemainingQueue(GameState state, GameDataRepository data)
    {
        if (state.Phase != GamePhase.CustomerServe)
        {
            return 0;
        }

        var queue = state.TodayQueue;
        int quota = queue.Count;
        if (quota <= 0 || state.CurrentCustomerIndex < 0 || state.CurrentCustomerIndex >= quota - 1)
        {
            return 0;
        }

        var slots = new CustomerVisit?[quota];
        var existingEventIds = new HashSet<string>(StringComparer.Ordinal);
        var lockedCustomerIds = new HashSet<string>(StringComparer.Ordinal);
        int existingStoryCount = 0;
        int existingRecurringCount = 0;
        int replaceableCount = 0;

        for (int i = 0; i < quota; i++)
        {
            var visit = queue[i];
            if (visit.Kind == VisitKind.StoryDialogue || !string.IsNullOrWhiteSpace(visit.ScheduledEventId))
            {
                existingStoryCount++;
                if (!string.IsNullOrWhiteSpace(visit.ScheduledEventId))
                {
                    existingEventIds.Add(visit.ScheduledEventId);
                    var canonicalId = data.GetScheduledVisit(visit.ScheduledEventId)?.Id;
                    if (!string.IsNullOrWhiteSpace(canonicalId))
                    {
                        existingEventIds.Add(canonicalId);
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(visit.RecurringRuleId))
            {
                existingRecurringCount++;
            }

            bool isReplaceable = i > state.CurrentCustomerIndex && IsReplaceableOrdinaryVisit(visit);
            if (isReplaceable)
            {
                slots[i] = null;
                replaceableCount++;
            }
            else
            {
                slots[i] = visit;
                if (!string.IsNullOrWhiteSpace(visit.CustomerId))
                {
                    lockedCustomerIds.Add(visit.CustomerId);
                }
            }
        }

        if (replaceableCount == 0)
        {
            return 0;
        }

        var additionalStories = _story.PlanAdditionalStoryVisits(
            state,
            data,
            quota,
            existingStoryCount,
            existingEventIds,
            lockedCustomerIds,
            maxAdditionalVisits: replaceableCount,
            existingRecurringCount: existingRecurringCount);

        if (additionalStories.Count == 0)
        {
            return 0;
        }

        var pityItemIds = _story.GetActiveItemDirectives(state, data)
            .Where(d => d.PityDays.Contains(state.Day))
            .Select(d => d.ItemId)
            .ToHashSet(StringComparer.Ordinal);

        bool IsPityProtectedSlot(int idx) =>
            pityItemIds.Count > 0 &&
            queue[idx].Kind == VisitKind.TradeSellToShop &&
            !string.IsNullOrWhiteSpace(queue[idx].OfferItemId) &&
            pityItemIds.Contains(queue[idx].OfferItemId!);

        var injectedUniqueCustomerIds = new HashSet<string>(StringComparer.Ordinal);
        int injected = 0;

        void PlaceAt(PlannedStoryVisit plan, int placedIdx)
        {
            if (placedIdx < 0 || slots[placedIdx] is not null) return;
            var existing = queue[placedIdx];
            int queueSlot = existing.QueueSlot > 0 ? existing.QueueSlot : placedIdx + 1;
            var visitId = !string.IsNullOrWhiteSpace(existing.VisitId)
                ? existing.VisitId
                : $"d{state.Day}_v{queueSlot}";

            // If this slot held an active quest pity-item offer, relocate it to another free
            // non-pity ordinary slot so pinned/windowed injection never destroys pity supply.
            if (IsPityProtectedSlot(placedIdx))
            {
                int relocateIdx = FindFirstFreeSlot(slots, idx => idx != placedIdx && !IsPityProtectedSlot(idx));
                if (relocateIdx >= 0)
                {
                    var displaced = queue[relocateIdx];
                    int targetQueueSlot = displaced.QueueSlot > 0 ? displaced.QueueSlot : relocateIdx + 1;
                    existing.QueueSlot = targetQueueSlot;
                    existing.VisitId = !string.IsNullOrWhiteSpace(displaced.VisitId)
                        ? displaced.VisitId
                        : $"d{state.Day}_v{targetQueueSlot}";
                    queue[relocateIdx] = existing;
                }
            }

            var replacement = CreateStoryVisit(plan, queueSlot);
            replacement.VisitId = visitId;

            queue[placedIdx] = replacement;
            slots[placedIdx] = replacement;
            if (!plan.Event.AllowSameCustomerMultipleVisits && !string.IsNullOrWhiteSpace(plan.Customer.Id))
            {
                injectedUniqueCustomerIds.Add(plan.Customer.Id);
            }
            injected++;
        }

        // 1. Pinned exact-slot story visits first (higher priority wins target slot; conflicts shift to nearest free slot).
        foreach (var plan in additionalStories
                     .Where(p => p.CustomerSlot.HasValue)
                     .OrderByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            var targetIdx = ResolveSlotIndex(plan.CustomerSlot!.Value, quota);
            var placedIdx = FindNearestFreeSlot(slots, targetIdx, plan.MinCustomerSlot, plan.MaxCustomerSlot);
            PlaceAt(plan, placedIdx);
        }

        // 2. Windowed story visits (MinCustomerSlot / MaxCustomerSlot without exact CustomerSlot).
        foreach (var plan in additionalStories
                     .Where(p => !p.CustomerSlot.HasValue && (p.MinCustomerSlot.HasValue || p.MaxCustomerSlot.HasValue))
                     .OrderByDescending(p => p.IsUrgent ? 1 : 0)
                     .ThenByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            int placedIdx = FindFirstFreeSlotInWindow(
                slots,
                plan.MinCustomerSlot,
                plan.MaxCustomerSlot,
                preferPredicate: idx => !IsPityProtectedSlot(idx));
            PlaceAt(plan, placedIdx);
        }

        // 3. Unpinned story visits take earliest free slot (preferring non-pity ordinary slots).
        foreach (var plan in additionalStories
                     .Where(p => !p.CustomerSlot.HasValue && !p.MinCustomerSlot.HasValue && !p.MaxCustomerSlot.HasValue)
                     .OrderByDescending(p => p.IsUrgent ? 1 : 0)
                     .ThenByDescending(p => p.Event.Priority)
                     .ThenBy(p => p.Event.Id, StringComparer.Ordinal))
        {
            int placedIdx = FindFirstFreeSlot(slots, idx => !IsPityProtectedSlot(idx));
            if (placedIdx < 0)
            {
                placedIdx = FindFirstFreeSlot(slots);
            }
            PlaceAt(plan, placedIdx);
        }

        if (injectedUniqueCustomerIds.Count > 0)
        {
            DeduplicateRemainingOrdinaryCustomers(state, data, queue, slots, injectedUniqueCustomerIds);
        }

        return injected;
    }

    private static void DeduplicateRemainingOrdinaryCustomers(
        GameState state,
        GameDataRepository data,
        List<CustomerVisit> queue,
        CustomerVisit?[] slots,
        HashSet<string> injectedUniqueCustomerIds)
    {
        var ordinaryPool = data.Customers.Values
            .Where(c => !c.IsStoryCharacter)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        if (ordinaryPool.Count <= 1) return;

        var usedCustomerIds = new HashSet<string>(
            queue.Select(v => v.CustomerId).Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);

        for (int i = state.CurrentCustomerIndex + 1; i < queue.Count; i++)
        {
            if (slots[i] is not null) continue;
            var visit = queue[i];
            if (!injectedUniqueCustomerIds.Contains(visit.CustomerId)) continue;

            var prevId = i > 0 ? queue[i - 1].CustomerId : null;
            var nextId = i + 1 < queue.Count ? queue[i + 1].CustomerId : null;

            bool MatchesItemPool(CustomerDef c) =>
                (visit.Kind == VisitKind.TradeSellToShop && !string.IsNullOrWhiteSpace(visit.OfferItemId) &&
                 c.SellPoolItemIds.Contains(visit.OfferItemId)) ||
                (visit.Kind == VisitKind.TradeBuyFromShop && !string.IsNullOrWhiteSpace(visit.RequestItemId) &&
                 c.BuyPoolItemIds.Contains(visit.RequestItemId));

            var nonInjected = ordinaryPool
                .Where(c => !injectedUniqueCustomerIds.Contains(c.Id))
                .ToList();
            if (nonInjected.Count == 0) continue;

            var unused = nonInjected
                .Where(c => !usedCustomerIds.Contains(c.Id) && c.Id != prevId && c.Id != nextId)
                .ToList();
            if (unused.Count == 0)
            {
                unused = nonInjected.Where(c => !usedCustomerIds.Contains(c.Id)).ToList();
            }

            var candidates = unused.Count > 0
                ? unused
                : nonInjected.Where(c => c.Id != prevId && c.Id != nextId).ToList();
            if (candidates.Count == 0)
            {
                candidates = nonInjected;
            }

            var preferred = candidates.Where(MatchesItemPool).ToList();
            var replacement = preferred.Count > 0 ? preferred[0] : candidates[0];

            visit.CustomerId = replacement.Id;
            visit.DisplayName = replacement.Name;
            visit.RoleTitle = replacement.RoleTitle;
            visit.PortraitKey = replacement.PortraitKey;

            if (visit.Kind == VisitKind.TradeSellToShop &&
                !string.IsNullOrWhiteSpace(visit.OfferItemId) &&
                data.Items.TryGetValue(visit.OfferItemId, out var offerItem))
            {
                visit.Greeting = FormatTradeGreeting(
                    replacement.SellGreetingTemplates,
                    data.NarrativeTexts.DefaultSellGreetingTemplate,
                    offerItem,
                    visit.FixedPrice,
                    state.Day,
                    visit.QueueSlot);
            }
            else if (visit.Kind == VisitKind.TradeBuyFromShop &&
                     !string.IsNullOrWhiteSpace(visit.RequestItemId) &&
                     data.Items.TryGetValue(visit.RequestItemId, out var reqItem))
            {
                visit.Greeting = FormatTradeGreeting(
                    replacement.BuyGreetingTemplates,
                    data.NarrativeTexts.DefaultBuyGreetingTemplate,
                    reqItem,
                    visit.FixedPrice,
                    state.Day,
                    visit.QueueSlot);
            }

            usedCustomerIds.Add(replacement.Id);
        }
    }

    private static bool IsReplaceableOrdinaryVisit(CustomerVisit visit) =>
        !visit.Resolved &&
        visit.Kind is VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop &&
        string.IsNullOrWhiteSpace(visit.ScheduledEventId) &&
        string.IsNullOrWhiteSpace(visit.RecurringRuleId);

    private static CustomerVisit CreateStoryVisit(PlannedStoryVisit plan, int queueSlot)
    {
        return new CustomerVisit
        {
            ScheduledEventId = plan.Event.Id,
            StoryArcId = plan.Event.StoryArcId,
            QueueSlot = queueSlot,
            CustomerId = plan.Customer.Id,
            DisplayName = plan.Customer.Name,
            RoleTitle = plan.Customer.RoleTitle,
            PortraitKey = plan.Customer.PortraitKey,
            Kind = VisitKind.StoryDialogue,
            DialogueId = plan.DialogueId,
            EntryNodeId = plan.EntryNodeId,
            Greeting = plan.Customer.DefaultGreeting,
            InheritedVars = new Dictionary<string, string>(plan.InheritedVars, StringComparer.Ordinal)
        };
    }

    private static CustomerVisit? BuildRecurringTradeVisit(
        RecurringTradeVisitDef rule,
        CustomerDef customer,
        GameDataRepository data,
        int day,
        int queueSlot)
    {
        switch (rule.Kind)
        {
            case VisitKind.TradeBuyCategoryFromShop:
                var cat = rule.RequestCategory
                          ?? (customer.PreferredBuyCategories.Count > 0
                              ? customer.PreferredBuyCategories[0]
                              : ItemCategory.Collectible);
                return new CustomerVisit
                {
                    RecurringRuleId = rule.Id,
                    StoryArcId = rule.StoryArcId,
                    SalesCounterFlag = rule.SalesCounterFlag,
                    QueueSlot = queueSlot,
                    CustomerId = customer.Id,
                    DisplayName = customer.Name,
                    RoleTitle = customer.RoleTitle,
                    PortraitKey = customer.PortraitKey,
                    Kind = VisitKind.TradeBuyCategoryFromShop,
                    RequestCategory = cat,
                    Greeting = customer.DefaultGreeting
                };

            case VisitKind.TradeBuyFromShop when !string.IsNullOrWhiteSpace(rule.RequestItemId):
                var reqItem = data.GetItem(rule.RequestItemId);
                if (reqItem is null) return null;
                return new CustomerVisit
                {
                    RecurringRuleId = rule.Id,
                    StoryArcId = rule.StoryArcId,
                    SalesCounterFlag = rule.SalesCounterFlag,
                    QueueSlot = queueSlot,
                    CustomerId = customer.Id,
                    DisplayName = customer.Name,
                    RoleTitle = customer.RoleTitle,
                    PortraitKey = customer.PortraitKey,
                    Kind = VisitKind.TradeBuyFromShop,
                    RequestItemId = reqItem.Id,
                    FixedPrice = reqItem.SellPrice,
                    Greeting = FormatTradeGreeting(
                        customer.BuyGreetingTemplates,
                        data.NarrativeTexts.DefaultBuyGreetingTemplate,
                        reqItem,
                        reqItem.SellPrice,
                        day,
                        queueSlot)
                };

            case VisitKind.TradeSellToShop when !string.IsNullOrWhiteSpace(rule.OfferItemId):
                var offerItem = data.GetItem(rule.OfferItemId);
                if (offerItem is null) return null;
                return new CustomerVisit
                {
                    RecurringRuleId = rule.Id,
                    StoryArcId = rule.StoryArcId,
                    SalesCounterFlag = rule.SalesCounterFlag,
                    QueueSlot = queueSlot,
                    CustomerId = customer.Id,
                    DisplayName = customer.Name,
                    RoleTitle = customer.RoleTitle,
                    PortraitKey = customer.PortraitKey,
                    Kind = VisitKind.TradeSellToShop,
                    OfferItemId = offerItem.Id,
                    FixedPrice = offerItem.BuyPrice,
                    Greeting = FormatTradeGreeting(
                        customer.SellGreetingTemplates,
                        data.NarrativeTexts.DefaultSellGreetingTemplate,
                        offerItem,
                        offerItem.BuyPrice,
                        day,
                        queueSlot)
                };

            default:
                return null;
        }
    }

    private static int ResolveSlotIndex(int oneBasedSlot, int quota)
    {
        if (oneBasedSlot < 0)
        {
            return Math.Clamp(quota + oneBasedSlot, 0, quota - 1);
        }
        return Math.Clamp(oneBasedSlot - 1, 0, quota - 1);
    }

    private static int FindNearestFreeSlot(CustomerVisit?[] slots, int targetIdx, int? minSlot, int? maxSlot)
    {
        int quota = slots.Length;
        int minIdx = minSlot.HasValue ? ResolveSlotIndex(minSlot.Value, quota) : 0;
        int maxIdx = maxSlot.HasValue ? ResolveSlotIndex(maxSlot.Value, quota) : quota - 1;
        if (minIdx > maxIdx) (minIdx, maxIdx) = (maxIdx, minIdx);

        int clampedTarget = Math.Clamp(targetIdx, minIdx, maxIdx);
        if (slots[clampedTarget] is null) return clampedTarget;

        // First search inside [minIdx, maxIdx], expanding outward (forward bias).
        for (int delta = 1; delta < quota; delta++)
        {
            int right = clampedTarget + delta;
            if (right <= maxIdx && slots[right] is null) return right;
            int left = clampedTarget - delta;
            if (left >= minIdx && slots[left] is null) return left;
        }

        // Fall back to any free slot if window is completely occupied.
        for (int delta = 1; delta < quota; delta++)
        {
            int right = clampedTarget + delta;
            if (right < quota && slots[right] is null) return right;
            int left = clampedTarget - delta;
            if (left >= 0 && slots[left] is null) return left;
        }

        return -1;
    }

    private static int FindFirstFreeSlotInWindow(
        CustomerVisit?[] slots,
        int? minSlot,
        int? maxSlot,
        Func<int, bool>? preferPredicate = null)
    {
        int quota = slots.Length;
        int minIdx = minSlot.HasValue ? ResolveSlotIndex(minSlot.Value, quota) : 0;
        int maxIdx = maxSlot.HasValue ? ResolveSlotIndex(maxSlot.Value, quota) : quota - 1;
        if (minIdx > maxIdx) (minIdx, maxIdx) = (maxIdx, minIdx);

        if (preferPredicate is not null)
        {
            for (int i = minIdx; i <= maxIdx; i++)
            {
                if (slots[i] is null && preferPredicate(i)) return i;
            }
        }

        for (int i = minIdx; i <= maxIdx; i++)
        {
            if (slots[i] is null) return i;
        }

        // Window is completely occupied: expand outward symmetrically from [minIdx, maxIdx] (forward bias),
        // preferring slots that match preferPredicate before falling back to any free slot.
        if (preferPredicate is not null)
        {
            for (int delta = 1; delta < quota; delta++)
            {
                int right = maxIdx + delta;
                if (right < quota && slots[right] is null && preferPredicate(right)) return right;
                int left = minIdx - delta;
                if (left >= 0 && slots[left] is null && preferPredicate(left)) return left;
            }
        }

        for (int delta = 1; delta < quota; delta++)
        {
            int right = maxIdx + delta;
            if (right < quota && slots[right] is null) return right;
            int left = minIdx - delta;
            if (left >= 0 && slots[left] is null) return left;
        }

        return -1;
    }

    private static int FindFirstFreeSlot(CustomerVisit?[] slots, Func<int, bool>? predicate = null)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is null && (predicate is null || predicate(i))) return i;
        }
        return -1;
    }

    private static Dictionary<string, int> BuildProjectedStock(
        GameState state,
        GameDataRepository data,
        List<ItemCategory> reservedCategories,
        List<string> reservedItemIds)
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

        foreach (var itemId in reservedItemIds)
        {
            DecrementStock(stock, itemId);
        }

        foreach (var category in reservedCategories)
        {
            var match = stock
                .Where(kv => kv.Value > 0 && data.GetItem(kv.Key)?.Category == category)
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key)
                .FirstOrDefault();

            if (match is not null)
            {
                DecrementStock(stock, match);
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
        HashSet<string> protectedItemIds)
    {
        if (stockedItems.Count > 0 && DeterministicRng.NextDouble(state) < 0.90)
        {
            // Keep quest-protected items and collectibles from being poached by ordinary buyers when other stock exists.
            var normalStock = stockedItems
                .Where(i => i.Category != ItemCategory.Collectible && !protectedItemIds.Contains(i.Id))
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
        List<StoryItemDirectiveDef> boostDirectives,
        HashSet<string> offeredDirectiveItems)
    {
        foreach (var directive in boostDirectives)
        {
            if (offeredDirectiveItems.Contains(directive.ItemId)) continue;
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
