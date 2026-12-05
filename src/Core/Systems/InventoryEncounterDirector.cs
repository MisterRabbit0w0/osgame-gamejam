using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed record ItemStockProfile(
    string ItemId,
    int LiveQuantity,
    int InFlightCommissionQuantity,
    int OldestAgeDays,
    bool AllAcquiredTodayByPurchase,
    bool HasCraftedCopy,
    int FootprintArea)
{
    public int EffectiveQuantity => LiveQuantity + InFlightCommissionQuantity;
}

public sealed record ShopDirectorSnapshot(
    int Day,
    int Cash,
    int DailyUtilityCost,
    int CashDeficitToUtility,
    double CashToUtilityRatio,
    int RemainingOrdinarySlotsToday,
    int TotalDailyQuota,
    IReadOnlyDictionary<string, int> LiveTradableStock,
    IReadOnlyDictionary<string, int> InFlightCommissionOutputs,
    IReadOnlyDictionary<string, int> EffectiveStock,
    IReadOnlyDictionary<string, ItemStockProfile> StockProfiles,
    StorageCapacitySnapshot Space,
    IReadOnlyDictionary<string, int> CommissionInputDeficits,
    IReadOnlySet<string> PartialRecipeAffinityItemIds,
    IReadOnlyList<StoryItemDirectiveDef> ActiveDirectives,
    IReadOnlySet<string> ProtectedItemIds)
{
    public int LiveTradableUnitCount => LiveTradableStock.Values.Sum();
    public int InFlightCommissionUnitCount => InFlightCommissionOutputs.Values.Sum();
}

public sealed record CandidateWeightTrace(
    string ItemId,
    double BaseWeight,
    double PreferredMultiplier,
    double AgingMultiplier,
    double CraftedMultiplier,
    double SpaceMultiplier,
    double CommissionDeficitMultiplier,
    double EarlyDayMultiplier,
    double DuplicatePenaltyMultiplier,
    double CooldownMultiplier,
    double RepeatDecayMultiplier,
    double PityBonusMultiplier,
    double FinalWeight,
    bool Selected);

public sealed record SnapshotSummaryTrace(
    int Cash,
    int CashDeficitToUtility,
    double CabinetOccupancy,
    bool HasOverflow,
    bool CanReceive1x1,
    bool CanReceive2x1,
    bool CanReceive2x2,
    int LiveTradableUnits,
    int InFlightCommissionUnits);

public sealed record EncounterDecisionTrace(
    int Day,
    int QueueSlot,
    string VisitId,
    string CustomerId,
    VisitKind Kind,
    string SelectedItemId,
    string IntentReason,
    double BaseBuyProbability,
    bool? BagToken,
    double CashRiskSignal,
    double SpacePressureSignal,
    double AdaptationFactor,
    double ClampedBuyDelta,
    string PoolChannel,
    double ContextSplitProbability,
    int ProtectedFilteredOutCount,
    int SpatialFilteredOutCount,
    string? PityTriggered,
    SnapshotSummaryTrace Snapshot,
    IReadOnlyList<CandidateWeightTrace> CandidateWeights);

/// <summary>
/// Inventory-Aware Encounter Director:
/// - Builds a read-only unified shop snapshot (warehouse + counter + pending + in-flight commissions + StorageLayout capacity).
/// - Uses a persisted buy/sell Shuffle Bag with deadband-gated, response-curved, bias-capped DDA + bounded Adaptation Factor.
/// - Runs a two-stage selection pipeline: hard feasibility/protection filtering + Smart Drop context/exploration split,
///   multi-factor utility scoring, Dynamic Resupply for unlocked commission inputs, and stateful soft/hard pity.
/// - Emits structured decision attribution traces without persisting debug state in v5 saves.
/// </summary>
public sealed class InventoryEncounterDirector
{
    private const int MaxTraceHistory = 128;

    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;
    private readonly CommissionSystem _commissions;
    private readonly List<EncounterDecisionTrace> _recentTraces = new();

    public EncounterDecisionTrace? LastDecisionTrace { get; private set; }
    public IReadOnlyList<EncounterDecisionTrace> RecentDecisionTraces => _recentTraces;

    public InventoryEncounterDirector(
        EconomySystem economy,
        StoryProcessor story,
        CommissionSystem? commissions = null)
    {
        _economy = economy;
        _story = story;
        _commissions = commissions ?? story.Commissions;
    }

    public void ClearTraceHistory()
    {
        LastDecisionTrace = null;
        _recentTraces.Clear();
    }

    public ShopDirectorSnapshot BuildSnapshot(
        GameState state,
        GameDataRepository data,
        int remainingOrdinarySlotsToday = 1)
    {
        var liveStock = new Dictionary<string, int>(StringComparer.Ordinal);
        var oldestAgeByItem = new Dictionary<string, int>(StringComparer.Ordinal);
        var hasNonTodayPurchaseCopy = new HashSet<string>(StringComparer.Ordinal);
        var hasTodayPurchaseCopy = new HashSet<string>(StringComparer.Ordinal);
        var hasCraftedCopy = new HashSet<string>(StringComparer.Ordinal);

        void ObserveOwnedInstance(string itemId, int acquiredDay, bool fromCommission, bool fromOrdinaryPurchase)
        {
            var def = data.GetItem(itemId);
            if (def is null || def.StoryTradeOnly || def.IsNonSellableKeepsake || def.SellPrice <= 0)
            {
                return;
            }

            liveStock[itemId] = liveStock.GetValueOrDefault(itemId) + 1;

            int age = acquiredDay > 0 ? Math.Max(0, state.Day - acquiredDay) : 0;
            if (!oldestAgeByItem.TryGetValue(itemId, out int existingAge) || age > existingAge)
            {
                oldestAgeByItem[itemId] = age;
            }

            bool isTodayPurchase = fromOrdinaryPurchase && acquiredDay == state.Day && state.Day > 1;
            if (isTodayPurchase)
            {
                hasTodayPurchaseCopy.Add(itemId);
            }
            else
            {
                hasNonTodayPurchaseCopy.Add(itemId);
            }

            if (fromCommission || def.Tags.Contains("crafted", StringComparer.OrdinalIgnoreCase))
            {
                hasCraftedCopy.Add(itemId);
            }
        }

        foreach (var w in state.WarehouseItems)
        {
            if (w is null || string.IsNullOrWhiteSpace(w.ItemId)) continue;
            ObserveOwnedInstance(w.ItemId, w.AcquiredDay, w.AcquiredFromCommission, w.AcquiredFromOrdinaryPurchase);
        }

        if (state.CounterItem is { ItemId.Length: > 0 } counter)
        {
            ObserveOwnedInstance(counter.ItemId, counter.AcquiredDay, counter.AcquiredFromCommission, counter.AcquiredFromOrdinaryPurchase);
        }

        foreach (var pendingId in state.PendingDeliveryItemIds)
        {
            if (string.IsNullOrWhiteSpace(pendingId)) continue;
            // Pending items do not track purchase timestamp separately; treat conservatively as age 0 non-cooldown.
            ObserveOwnedInstance(pendingId, acquiredDay: 0, fromCommission: false, fromOrdinaryPurchase: false);
        }

        var inFlightOutputs = new Dictionary<string, int>(StringComparer.Ordinal);
        var activeRecipeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var comm in state.ActiveCommissions)
        {
            if (comm is null || comm.Claimed) continue;
            activeRecipeIds.Add(comm.RecipeId);
            var recipe = data.GetCommission(comm.RecipeId);
            if (recipe is null || string.IsNullOrWhiteSpace(recipe.OutputItemId)) continue;
            var outDef = data.GetItem(recipe.OutputItemId);
            if (outDef is null || outDef.IsNonSellableKeepsake) continue;
            int outQty = Math.Max(1, recipe.OutputQuantity);
            inFlightOutputs[recipe.OutputItemId] = inFlightOutputs.GetValueOrDefault(recipe.OutputItemId) + outQty;
        }

        var effectiveStock = new Dictionary<string, int>(liveStock, StringComparer.Ordinal);
        foreach (var (itemId, qty) in inFlightOutputs)
        {
            effectiveStock[itemId] = effectiveStock.GetValueOrDefault(itemId) + qty;
        }

        var profiles = new Dictionary<string, ItemStockProfile>(StringComparer.Ordinal);
        foreach (var itemId in effectiveStock.Keys)
        {
            var def = data.GetItem(itemId);
            int area = def?.CellArea ?? 1;
            int liveQty = liveStock.GetValueOrDefault(itemId);
            int inFlightQty = inFlightOutputs.GetValueOrDefault(itemId);
            bool allTodayPurchase = liveQty > 0 &&
                                    hasTodayPurchaseCopy.Contains(itemId) &&
                                    !hasNonTodayPurchaseCopy.Contains(itemId);
            profiles[itemId] = new ItemStockProfile(
                ItemId: itemId,
                LiveQuantity: liveQty,
                InFlightCommissionQuantity: inFlightQty,
                OldestAgeDays: oldestAgeByItem.GetValueOrDefault(itemId),
                AllAcquiredTodayByPurchase: allTodayPurchase,
                HasCraftedCopy: hasCraftedCopy.Contains(itemId),
                FootprintArea: area);
        }

        var space = StorageLayout.AnalyzeCapacity(state, data.GetItem);

        // Unlocked commission input deficits (Dynamic Resupply accounting for live + in-flight stock).
        var commissionDeficits = new Dictionary<string, int>(StringComparer.Ordinal);
        var partialRecipeAffinity = new HashSet<string>(StringComparer.Ordinal);
        int perRecipeLimit = _commissions.GetPerRecipeDailyLimit(data);

        foreach (var recipe in _commissions.GetAvailableRecipes(state, data))
        {
            if (recipe.Inputs.Count == 0) continue;
            if (activeRecipeIds.Contains(recipe.Id)) continue;
            if (_commissions.GetTodayRecipeDispatchedCount(state, recipe.Id) >= perRecipeLimit) continue;

            // If we already hold (or have in-flight) the crafted output, skip feeding more raw inputs.
            if (effectiveStock.GetValueOrDefault(recipe.OutputItemId) > 0) continue;

            // Skip one-shot milestone crafts once completed (e.g. comm_fix_radio -> crafted_working_radio).
            if (recipe.SetFlagsOnComplete.Count > 0 &&
                recipe.SetFlagsOnComplete.All(f => state.Story.HasFlag(f)))
            {
                continue;
            }

            bool ownsAnyInput = recipe.Inputs.Any(inp => effectiveStock.GetValueOrDefault(inp.ItemId) > 0);
            foreach (var inp in recipe.Inputs)
            {
                var inpDef = data.GetItem(inp.ItemId);
                if (inpDef is null || inpDef.StoryTradeOnly || inpDef.IsNonSellableKeepsake || inpDef.BuyPrice <= 0)
                {
                    continue;
                }

                int deficit = Math.Max(0, inp.Quantity - effectiveStock.GetValueOrDefault(inp.ItemId));
                if (deficit > 0)
                {
                    if (!commissionDeficits.TryGetValue(inp.ItemId, out int cur) || deficit > cur)
                    {
                        commissionDeficits[inp.ItemId] = deficit;
                    }
                    if (ownsAnyInput && recipe.Inputs.Count > 1)
                    {
                        partialRecipeAffinity.Add(inp.ItemId);
                    }
                }
            }
        }

        var activeDirectives = _story.GetActiveItemDirectives(state, data);
        var protectedItemIds = activeDirectives
            .Where(d => d.ProtectFromOrdinaryBuyers)
            .Select(d => d.ItemId)
            .ToHashSet(StringComparer.Ordinal);

        int utility = Math.Max(1, data.Config.DailyUtilityCost);
        int quota = state.DayQuota > 0 ? state.DayQuota : data.Config.GetQuotaForDay(state.Day);

        return new ShopDirectorSnapshot(
            Day: state.Day,
            Cash: state.Cash,
            DailyUtilityCost: utility,
            CashDeficitToUtility: Math.Max(0, utility - state.Cash),
            CashToUtilityRatio: (double)state.Cash / utility,
            RemainingOrdinarySlotsToday: Math.Max(1, remainingOrdinarySlotsToday),
            TotalDailyQuota: quota,
            LiveTradableStock: liveStock,
            InFlightCommissionOutputs: inFlightOutputs,
            EffectiveStock: effectiveStock,
            StockProfiles: profiles,
            Space: space,
            CommissionInputDeficits: commissionDeficits,
            PartialRecipeAffinityItemIds: partialRecipeAffinity,
            ActiveDirectives: activeDirectives,
            ProtectedItemIds: protectedItemIds);
    }

    public CustomerVisit? SelectOrdinaryVisit(
        GameState state,
        GameDataRepository data,
        int nextSlot,
        bool isLastOrdinarySlot,
        int remainingOrdinarySlotsToday,
        HashSet<string> reservedCustomerIds)
    {
        var cfg = data.Config.EncounterDirector ?? new EncounterDirectorConfig();
        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);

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

        var snapshot = BuildSnapshot(state, data, remainingOrdinarySlotsToday);
        var snapshotSummary = new SnapshotSummaryTrace(
            Cash: snapshot.Cash,
            CashDeficitToUtility: snapshot.CashDeficitToUtility,
            CabinetOccupancy: snapshot.Space.CabinetOccupancy,
            HasOverflow: snapshot.Space.HasOverflow,
            CanReceive1x1: snapshot.Space.CanReceive1x1,
            CanReceive2x1: snapshot.Space.CanReceive2x1,
            CanReceive2x2: snapshot.Space.CanReceive2x2,
            LiveTradableUnits: snapshot.LiveTradableUnitCount,
            InFlightCommissionUnits: snapshot.InFlightCommissionUnitCount);

        var supplyDirectives = snapshot.ActiveDirectives
            .Where(IsSupplyDirective)
            .ToList();
        var calendarPityDirectives = supplyDirectives
            .Where(d => d.PityDays.Contains(state.Day) &&
                        !state.TodayOfferedItemIds.Contains(d.ItemId) &&
                        data.Items.TryGetValue(d.ItemId, out var def) &&
                        snapshot.Space.CanReceiveFootprint(def.GridWidth, def.GridHeight) &&
                        state.Cash >= def.BuyPrice)
            .OrderByDescending(IsSideQuestDirective)
            .ToList();
        var statefulHardPityDirectives = supplyDirectives
            .Where(d => IsInBoostWindow(d, state.Day) &&
                        !state.TodayOfferedItemIds.Contains(d.ItemId) &&
                        data.Items.TryGetValue(d.ItemId, out var def) &&
                        state.Director.DirectiveDroughtVisits.GetValueOrDefault(d.Id) >= (d.HardPityVisits ?? cfg.DirectiveHardPitySellerVisits) &&
                        snapshot.Space.CanReceiveFootprint(def.GridWidth, def.GridHeight) &&
                        state.Cash >= def.BuyPrice)
            .OrderByDescending(IsSideQuestDirective)
            .ToList();

        int nonProtectedUnitCount = snapshot.LiveTradableStock
            .Where(kv => kv.Value > 0 && !snapshot.ProtectedItemIds.Contains(kv.Key))
            .Sum(kv => kv.Value);
        bool hasNonProtectedStock = nonProtectedUnitCount > 0;
        bool hasAffordableFeasibleOffer = allTradeItems.Any(i =>
            i.BuyPrice <= snapshot.Cash &&
            snapshot.Space.CanReceiveFootprint(i.GridWidth, i.GridHeight) &&
            ordinaryPool.Any(c => c.SellPoolItemIds.Contains(i.Id)));

        // --- Stage A: Buy vs. Sell Intent (Storylet Salience > FTUE > Shuffle Bag + DDA Response Curve) ---
        double baseBuyProb = Math.Clamp(data.Config.NormalNpcBuyProbability, 0.0, 1.0);
        bool isDay1FirstOrdinary = state.Day == 1 &&
                                   state.TodayVisitedOrdinaryCustomerIds.Count == 0 &&
                                   state.TodayOrdinarySellerCount == 0 &&
                                   hasNonProtectedStock;

        bool wantToBuyFromShop;
        bool? bagToken = null;
        double cashRiskSignal = 0.0;
        double spacePressureSignal = 0.0;
        double clampedBuyDelta = 0.0;
        string intentReason;

        if (isDay1FirstOrdinary)
        {
            wantToBuyFromShop = true;
            intentReason = "Day1FtueBuyerGuarantee";
        }
        else if (isLastOrdinarySlot &&
                 state.TodayOrdinarySellerCount == 0 &&
                 calendarPityDirectives.Count > 0)
        {
            wantToBuyFromShop = false;
            intentReason = "StoryPityDayLastSlotOverride";
        }
        else if (baseBuyProb <= 0.0)
        {
            wantToBuyFromShop = false;
            intentReason = "ConfigZeroBuyProb";
        }
        else if (baseBuyProb >= 1.0)
        {
            wantToBuyFromShop = true;
            intentReason = "ConfigFullBuyProb";
        }
        else
        {
            bool token = DrawFromBuySellBag(state, baseBuyProb, Math.Max(2, cfg.BuySellBagSize));
            bagToken = token;
            wantToBuyFromShop = token;
            intentReason = "ShuffleBag";

            // Smooth deadband-gated DDA response curves
            double lowCashDeadband = snapshot.DailyUtilityCost * Math.Max(0.5, cfg.LowCashDeadbandMultiplier);
            if (snapshot.Cash < lowCashDeadband && hasNonProtectedStock)
            {
                double t = Math.Clamp((lowCashDeadband - snapshot.Cash) / Math.Max(1.0, lowCashDeadband), 0.0, 1.0);
                cashRiskSignal = SmoothStep(t);
            }

            double occDeadband = Math.Clamp(cfg.HighOccupancyDeadband, 0.25, 0.95);
            if ((snapshot.Space.CabinetOccupancy > occDeadband || snapshot.Space.HasOverflow) && hasNonProtectedStock)
            {
                double t = Math.Clamp((snapshot.Space.CabinetOccupancy - occDeadband) / Math.Max(0.05, 1.0 - occDeadband), 0.0, 1.0);
                spacePressureSignal = snapshot.Space.HasOverflow ? Math.Max(0.85, SmoothStep(t)) : SmoothStep(t);
            }

            int lowStockDeadbandUnits = Math.Max(1, cfg.LowStockDeadbandUnits);
            double lowStockSignal = 0.0;
            if (hasAffordableFeasibleOffer)
            {
                if (!hasNonProtectedStock)
                {
                    // Completely empty sellable shelf: always prioritize restock sellers as long as the player
                    // can afford at least one spatially feasible ordinary offer (even if Cash < DailyUtilityCost).
                    lowStockSignal = 1.0;
                }
                else if (nonProtectedUnitCount < lowStockDeadbandUnits && cashRiskSignal <= 0.0)
                {
                    // Smooth proactive restock curve when only 1..2 sellable items remain and cash is healthy
                    // (low-cash liquidation takes priority when cashRiskSignal > 0).
                    double t = (double)(lowStockDeadbandUnits - nonProtectedUnitCount) / lowStockDeadbandUnits;
                    lowStockSignal = SmoothStep(t) * 0.78;
                }
            }

            double positivePressure = Math.Max(cashRiskSignal, spacePressureSignal * 0.85) +
                                      0.20 * Math.Min(cashRiskSignal, spacePressureSignal);
            double adaptation = state.Director.AdaptationFactor;
            double maxDelta = Math.Max(0.0, cfg.MaxBuyBiasDelta);
            double maxSellerRestockDelta = Math.Clamp(-cfg.EmptyStockSellerBiasDelta, 0.0, 0.45);

            double positiveBias = Math.Clamp(positivePressure * maxDelta * adaptation, 0.0, maxDelta);
            double negativeBias = Math.Clamp(lowStockSignal * maxSellerRestockDelta, 0.0, maxSellerRestockDelta);
            clampedBuyDelta = positiveBias - negativeBias;

            if (clampedBuyDelta > 1e-6 && !wantToBuyFromShop)
            {
                double flipProb = Math.Clamp(clampedBuyDelta / Math.Max(0.05, 1.0 - baseBuyProb), 0.0, 0.75);
                if (DeterministicRng.NextDouble(state) < flipProb)
                {
                    wantToBuyFromShop = true;
                    intentReason = cashRiskSignal >= spacePressureSignal
                        ? "DdaLowCashBuyerBias"
                        : "DdaHighOccupancyClearanceBias";
                }
            }
            else if (clampedBuyDelta < -1e-6 && wantToBuyFromShop)
            {
                double flipProb = Math.Clamp((-clampedBuyDelta) / Math.Max(0.05, baseBuyProb), 0.0, 0.85);
                if (DeterministicRng.NextDouble(state) < flipProb)
                {
                    wantToBuyFromShop = false;
                    intentReason = !hasNonProtectedStock
                        ? "DdaEmptyShelfSellerBias"
                        : "DdaLowStockRestockBias";
                }
            }

            // Last-slot hard story pity still overrides bag/DDA when no seller has appeared today.
            if (wantToBuyFromShop &&
                isLastOrdinarySlot &&
                state.TodayOrdinarySellerCount == 0 &&
                (calendarPityDirectives.Count > 0 || statefulHardPityDirectives.Count > 0))
            {
                wantToBuyFromShop = false;
                intentReason = calendarPityDirectives.Count > 0
                    ? "StoryPityDayLastSlotOverride"
                    : "StoryStatefulHardPityLastSlotOverride";
            }
        }

        string visitId = $"d{state.Day}_v{nextSlot}";
        CustomerVisit visit;
        EncounterDecisionTrace trace;

        if (wantToBuyFromShop)
        {
            (visit, trace) = SelectBuyerVisit(
                state,
                data,
                cfg,
                snapshot,
                snapshotSummary,
                ordinaryPool,
                allTradeItems,
                reservedCustomerIds,
                nextSlot,
                visitId,
                isDay1FirstOrdinary,
                intentReason,
                baseBuyProb,
                bagToken,
                cashRiskSignal,
                spacePressureSignal,
                clampedBuyDelta);
        }
        else
        {
            (visit, trace) = SelectSellerVisit(
                state,
                data,
                cfg,
                snapshot,
                snapshotSummary,
                ordinaryPool,
                allTradeItems,
                supplyDirectives,
                calendarPityDirectives,
                statefulHardPityDirectives,
                reservedCustomerIds,
                nextSlot,
                visitId,
                intentReason,
                baseBuyProb,
                bagToken,
                cashRiskSignal,
                spacePressureSignal,
                clampedBuyDelta);
        }

        RecordTrace(trace);
        visit.Hydrate(data, state.Day);
        return visit;
    }

    private (CustomerVisit Visit, EncounterDecisionTrace Trace) SelectBuyerVisit(
        GameState state,
        GameDataRepository data,
        EncounterDirectorConfig cfg,
        ShopDirectorSnapshot snapshot,
        SnapshotSummaryTrace snapshotSummary,
        List<CustomerDef> ordinaryPool,
        List<ItemDef> allTradeItems,
        HashSet<string> reservedCustomerIds,
        int nextSlot,
        string visitId,
        bool isDay1FirstOrdinary,
        string intentReason,
        double baseBuyProb,
        bool? bagToken,
        double cashRiskSignal,
        double spacePressureSignal,
        double clampedBuyDelta)
    {
        var stockedItems = allTradeItems
            .Where(i => snapshot.LiveTradableStock.GetValueOrDefault(i.Id) > 0)
            .ToList();
        var nonProtectedStockedItems = stockedItems
            .Where(i => !snapshot.ProtectedItemIds.Contains(i.Id))
            .ToList();
        bool hasNonProtectedStock = nonProtectedStockedItems.Count > 0;
        int protectedFilteredOut = hasNonProtectedStock ? (stockedItems.Count - nonProtectedStockedItems.Count) : 0;

        // Compute Smart Drop Context Split probability (responsive to NormalNpcInStockBuyWeight/OutOfStockWeight & shelf diversity).
        double inStockW = data.Config.NormalNpcInStockBuyWeight > 0 ? data.Config.NormalNpcInStockBuyWeight : 12.0;
        double outOfStockW = data.Config.NormalNpcOutOfStockBuyWeight >= 0 ? data.Config.NormalNpcOutOfStockBuyWeight : 1.0;

        double contextSplitProb;
        string? pityTriggered = null;
        string poolChannel;
        bool useContextPool;

        if (!hasNonProtectedStock)
        {
            contextSplitProb = 0.0;
            useContextPool = false;
            poolChannel = "NaturalExploration";
        }
        else if (isDay1FirstOrdinary)
        {
            contextSplitProb = 1.0;
            useContextPool = true;
            poolChannel = "Day1Ftue";
        }
        else if (outOfStockW <= 0.0)
        {
            contextSplitProb = 1.0;
            useContextPool = true;
            poolChannel = "ContextSmartDrop";
        }
        else if (state.Director.ConsecutiveStockoutCount >= Math.Max(1, cfg.StockoutHardPityThreshold))
        {
            contextSplitProb = 1.0;
            useContextPool = true;
            poolChannel = "ContextSmartDrop";
            pityTriggered = $"StockoutHardPity:{state.Director.ConsecutiveStockoutCount}";
        }
        else
        {
            // Shelf diversity factor: a varied store (4+ SKUs) gets full context split;
            // a single-SKU hoarder gets lower hit rate so holding 1 high-margin item cannot farm guaranteed buyers.
            int distinctSkus = nonProtectedStockedItems.Count;
            double diversityFactor = Math.Clamp(0.62 + 0.10 * Math.Min(4, distinctSkus), 0.72, 1.0);

            // Preserve responsiveness to config in-stock/out-of-stock ratio (e.g. parameter sweep tests).
            double configRatio = (inStockW / Math.Max(0.05, outOfStockW)) / 12.0;
            double ratioAdjust = Math.Clamp(Math.Pow(configRatio, 0.25), 0.72, 1.15);

            double split = Math.Clamp(cfg.BuyerContextSplitProbability * diversityFactor * ratioAdjust, 0.25, 0.94);

            // Early-day tapering onboarding affinity (Days 1..EarlyDayAffinityMaxDay).
            if (state.Day <= cfg.EarlyDayAffinityMaxDay)
            {
                double earlyTaper = (cfg.EarlyDayAffinityMaxDay - state.Day + 1) / (double)Math.Max(1, cfg.EarlyDayAffinityMaxDay);
                split += earlyTaper * 0.06;
            }

            // Soft pity after consecutive stockouts.
            if (state.Director.ConsecutiveStockoutCount >= Math.Max(1, cfg.StockoutSoftPityThreshold))
            {
                int over = state.Director.ConsecutiveStockoutCount - cfg.StockoutSoftPityThreshold + 1;
                split += over * 0.10;
                pityTriggered = $"StockoutSoftPity:{state.Director.ConsecutiveStockoutCount}";
            }

            // Smooth low-cash stockout guard (soft, never 100% deterministic exploit).
            if (cashRiskSignal > 0.0)
            {
                split += cashRiskSignal * 0.12 * state.Director.AdaptationFactor;
            }

            contextSplitProb = Math.Clamp(split, 0.0, 0.95);
            useContextPool = DeterministicRng.NextDouble(state) < contextSplitProb;
            poolChannel = useContextPool ? "ContextSmartDrop" : "NaturalExploration";
        }

        // Select ordinary customer (preferring pool overlap when in context mode).
        var customer = PickOrdinaryCustomer(
            state,
            ordinaryPool,
            reservedCustomerIds,
            useContextPool && hasNonProtectedStock
                ? c => nonProtectedStockedItems.Any(i => c.BuyPoolItemIds.Contains(i.Id))
                : null,
            requireFilterMatch: false);

        var candidatePool = useContextPool && hasNonProtectedStock ? nonProtectedStockedItems : allTradeItems;
        double preferredMulCfg = data.Config.NormalNpcPreferredItemMultiplier > 0
            ? data.Config.NormalNpcPreferredItemMultiplier
            : 1.5;

        var candidateTraces = new List<CandidateWeightTrace>(candidatePool.Count);
        var weights = new double[candidatePool.Count];
        double totalWeight = 0.0;

        for (int i = 0; i < candidatePool.Count; i++)
        {
            var item = candidatePool[i];
            bool inStock = snapshot.LiveTradableStock.GetValueOrDefault(item.Id) > 0;
            bool isProtectedBlocked = hasNonProtectedStock && snapshot.ProtectedItemIds.Contains(item.Id);

            double baseW;
            double prefMul = customer.BuyPoolItemIds.Contains(item.Id) ? preferredMulCfg : 1.0;
            double agingMul = 1.0;
            double craftedMul = 1.0;
            double spaceMul = 1.0;
            double earlyMul = 1.0;
            double cooldownMul = 1.0;
            double repeatMul = state.TodayRequestedItemIds.Contains(item.Id)
                ? Math.Clamp(cfg.RepeatRequestDecayMultiplier, 0.05, 1.0)
                : 1.0;
            double pityMul = 1.0;

            if (isProtectedBlocked)
            {
                baseW = 0.0;
            }
            else if (useContextPool)
            {
                baseW = 1.0;
                if (snapshot.StockProfiles.TryGetValue(item.Id, out var profile))
                {
                    // Same-day ordinary-purchase anti-script cooldown (skipped if only 1 sellable item during cash crunch).
                    if (profile.AllAcquiredTodayByPurchase &&
                        (nonProtectedStockedItems.Count > 1 || cashRiskSignal < 0.5))
                    {
                        cooldownMul = Math.Clamp(cfg.SameDayPurchaseCooldownMultiplier, 0.1, 1.0);
                    }

                    // Dead-stock aging response curve (age days + unsold buyer drought visits).
                    int age = profile.OldestAgeDays;
                    int unsoldDrought = state.Director.UnsoldItemDroughtVisits.GetValueOrDefault(item.Id);
                    if (age >= cfg.StagnantAgeStartDays || unsoldDrought >= 3)
                    {
                        double ageT = Math.Clamp((age - cfg.StagnantAgeStartDays + 1) / (double)Math.Max(1, cfg.StagnantItemHardPityDays - cfg.StagnantAgeStartDays + 1), 0.0, 1.0);
                        double droughtT = Math.Clamp((unsoldDrought - 2) / 5.0, 0.0, 1.0);
                        double combinedT = Math.Max(ageT, droughtT * 0.85);
                        agingMul = 1.0 + SmoothStep(combinedT) * Math.Max(0.0, cfg.MaxAgingWeightMultiplier - 1.0);
                    }

                    // Stateful stagnant-item soft/hard pity.
                    if (age >= cfg.StagnantItemHardPityDays)
                    {
                        pityMul = 1.55;
                    }
                    else if (age >= cfg.StagnantItemSoftPityDays)
                    {
                        pityMul = 1.25;
                    }

                    // Crafted commission output turnover boost.
                    if (profile.HasCraftedCopy)
                    {
                        craftedMul = Math.Max(1.0, cfg.CraftedOutputWeightMultiplier);
                    }

                    // High-occupancy large-item clearance utility.
                    if (spacePressureSignal > 0.0 && profile.FootprintArea >= 2)
                    {
                        double sizeScale = profile.FootprintArea >= 4 ? 1.0 : 0.6;
                        spaceMul = 1.0 + spacePressureSignal * sizeScale * Math.Max(0.0, cfg.HighOccupancyLargeItemMultiplier - 1.0);
                    }
                }
            }
            else
            {
                // Natural exploration pool: unbiased town demand (no 12x in-stock domination).
                baseW = 1.0;
            }

            double positiveBoost = prefMul * agingMul * craftedMul * spaceMul * earlyMul * pityMul;
            double cappedPositive = Math.Min(positiveBoost, Math.Max(1.0, cfg.MaxSingleItemUtilityMultiplier));
            double finalW = baseW * cappedPositive * cooldownMul * repeatMul;

            weights[i] = finalW;
            totalWeight += finalW;
            candidateTraces.Add(new CandidateWeightTrace(
                ItemId: item.Id,
                BaseWeight: baseW,
                PreferredMultiplier: prefMul,
                AgingMultiplier: agingMul,
                CraftedMultiplier: craftedMul,
                SpaceMultiplier: spaceMul,
                CommissionDeficitMultiplier: 1.0,
                EarlyDayMultiplier: earlyMul,
                DuplicatePenaltyMultiplier: 1.0,
                CooldownMultiplier: cooldownMul,
                RepeatDecayMultiplier: repeatMul,
                PityBonusMultiplier: pityMul,
                FinalWeight: finalW,
                Selected: false));
        }

        int pickedIndex = SampleWeightedIndex(state, weights, totalWeight);
        var target = candidatePool[pickedIndex];
        if (pityTriggered is null &&
            useContextPool &&
            snapshot.StockProfiles.TryGetValue(target.Id, out var selectedProfile))
        {
            if (selectedProfile.OldestAgeDays >= cfg.StagnantItemHardPityDays)
            {
                pityTriggered = $"StagnantHardPity:{target.Id}(d{selectedProfile.OldestAgeDays})";
            }
            else if (selectedProfile.OldestAgeDays >= cfg.StagnantItemSoftPityDays)
            {
                pityTriggered = $"StagnantSoftPity:{target.Id}(d{selectedProfile.OldestAgeDays})";
            }
        }

        // Mark selected item in attribution trace (keep top 8 + selected for compact inspection).
        candidateTraces[pickedIndex] = candidateTraces[pickedIndex] with { Selected = true };
        var compactTraces = candidateTraces
            .Where(t => t.Selected || t.FinalWeight > 0.0)
            .OrderByDescending(t => t.Selected ? 1 : 0)
            .ThenByDescending(t => t.FinalWeight)
            .Take(8)
            .ToList();

        // Update stateful buyer pity & unsold aging counters.
        bool targetInStock = snapshot.LiveTradableStock.GetValueOrDefault(target.Id) > 0;
        if (targetInStock)
        {
            state.Director.ConsecutiveStockoutCount = 0;
            state.Director.UnsoldItemDroughtVisits.Remove(target.Id);
        }
        else if (hasNonProtectedStock)
        {
            state.Director.ConsecutiveStockoutCount++;
        }

        foreach (var stocked in nonProtectedStockedItems)
        {
            if (string.Equals(stocked.Id, target.Id, StringComparison.Ordinal)) continue;
            if (snapshot.StockProfiles.TryGetValue(stocked.Id, out var p) && p.AllAcquiredTodayByPurchase) continue;
            state.Director.UnsoldItemDroughtVisits[stocked.Id] =
                state.Director.UnsoldItemDroughtVisits.GetValueOrDefault(stocked.Id) + 1;
        }

        state.TodayRequestedItemIds.Add(target.Id);
        MarkOrdinaryCustomerUsed(state, customer.Id, ordinaryPool.Count);

        var visit = new CustomerVisit
        {
            VisitId = visitId,
            QueueSlot = nextSlot,
            CustomerId = customer.Id,
            Kind = VisitKind.TradeBuyFromShop,
            RequestItemId = target.Id
        };

        var trace = new EncounterDecisionTrace(
            Day: state.Day,
            QueueSlot: nextSlot,
            VisitId: visitId,
            CustomerId: customer.Id,
            Kind: VisitKind.TradeBuyFromShop,
            SelectedItemId: target.Id,
            IntentReason: intentReason,
            BaseBuyProbability: baseBuyProb,
            BagToken: bagToken,
            CashRiskSignal: cashRiskSignal,
            SpacePressureSignal: spacePressureSignal,
            AdaptationFactor: state.Director.AdaptationFactor,
            ClampedBuyDelta: clampedBuyDelta,
            PoolChannel: poolChannel,
            ContextSplitProbability: contextSplitProb,
            ProtectedFilteredOutCount: protectedFilteredOut,
            SpatialFilteredOutCount: 0,
            PityTriggered: pityTriggered,
            Snapshot: snapshotSummary,
            CandidateWeights: compactTraces);

        return (visit, trace);
    }

    private (CustomerVisit Visit, EncounterDecisionTrace Trace) SelectSellerVisit(
        GameState state,
        GameDataRepository data,
        EncounterDirectorConfig cfg,
        ShopDirectorSnapshot snapshot,
        SnapshotSummaryTrace snapshotSummary,
        List<CustomerDef> ordinaryPool,
        List<ItemDef> allTradeItems,
        List<StoryItemDirectiveDef> supplyDirectives,
        List<StoryItemDirectiveDef> calendarPityDirectives,
        List<StoryItemDirectiveDef> statefulHardPityDirectives,
        HashSet<string> reservedCustomerIds,
        int nextSlot,
        string visitId,
        string intentReason,
        double baseBuyProb,
        bool? bagToken,
        double cashRiskSignal,
        double spacePressureSignal,
        double clampedBuyDelta)
    {
        CustomerDef customer;
        ItemDef offer;
        string poolChannel;
        string? pityTriggered = null;
        double contextSplitProb = cfg.SellerContextSplitProbability;
        int spatialFilteredOut = 0;
        var compactTraces = new List<CandidateWeightTrace>();

        // --- Tier 1: Story Item Directive Hard Pity (Calendar deadline or Stateful drought cap) ---
        // Prefer feasible side-quest directives (StoryArcId != "main") over optional main-arc craft directives.
        var forcedDirective =
            calendarPityDirectives.FirstOrDefault(IsSideQuestDirective) ??
            statefulHardPityDirectives.FirstOrDefault(IsSideQuestDirective) ??
            calendarPityDirectives.FirstOrDefault() ??
            statefulHardPityDirectives.FirstOrDefault();
        if (forcedDirective is not null && data.Items.TryGetValue(forcedDirective.ItemId, out var forcedItem))
        {
            bool isCalendar = calendarPityDirectives.Contains(forcedDirective);
            customer = PickOrdinaryCustomer(
                state,
                ordinaryPool,
                reservedCustomerIds,
                c => c.SellPoolItemIds.Contains(forcedItem.Id),
                requireFilterMatch: true);
            offer = forcedItem;
            poolChannel = "StoryDirectiveHardPity";
            pityTriggered = isCalendar
                ? $"DirectiveCalendarPity:{forcedDirective.Id}"
                : $"DirectiveStatefulHardPity:{forcedDirective.Id}(v{state.Director.DirectiveDroughtVisits.GetValueOrDefault(forcedDirective.Id)})";
            compactTraces.Add(new CandidateWeightTrace(
                ItemId: offer.Id,
                BaseWeight: 1.0,
                PreferredMultiplier: 1.0,
                AgingMultiplier: 1.0,
                CraftedMultiplier: 1.0,
                SpaceMultiplier: 1.0,
                CommissionDeficitMultiplier: 1.0,
                EarlyDayMultiplier: 1.0,
                DuplicatePenaltyMultiplier: 1.0,
                CooldownMultiplier: 1.0,
                RepeatDecayMultiplier: 1.0,
                PityBonusMultiplier: 100.0,
                FinalWeight: 100.0,
                Selected: true));
        }
        else
        {
            // --- Tier 2: Hard Spatial Feasibility Filter (StorageLayout.CanReceive) ---
            var feasibleItems = allTradeItems
                .Where(i => snapshot.Space.CanReceiveFootprint(i.GridWidth, i.GridHeight))
                .ToList();
            spatialFilteredOut = allTradeItems.Count - feasibleItems.Count;
            var workingItems = feasibleItems.Count > 0 ? feasibleItems : allTradeItems;

            // Check if any eligible boost directive (with soft pity) or hard-pity commission input prefers a matching seller.
            var activeBoostDirectives = supplyDirectives
                .Where(d => d.BoostChance > 0 &&
                            IsInBoostWindow(d, state.Day) &&
                            !state.TodayOfferedItemIds.Contains(d.ItemId) &&
                            workingItems.Any(i => string.Equals(i.Id, d.ItemId, StringComparison.Ordinal)) &&
                            data.Items.TryGetValue(d.ItemId, out var def) &&
                            state.Cash >= def.BuyPrice)
                .ToList();

            string? hardPityCommissionItemId = snapshot.CommissionInputDeficits.Keys
                .OrderBy(id => id, StringComparer.Ordinal)
                .FirstOrDefault(id =>
                    !state.TodayOfferedItemIds.Contains(id) &&
                    state.Director.CommissionInputDroughtVisits.GetValueOrDefault(id) >= Math.Max(1, cfg.CommissionInputHardPitySellerVisits) &&
                    workingItems.Any(i => string.Equals(i.Id, id, StringComparison.Ordinal)) &&
                    data.Items.TryGetValue(id, out var def) &&
                    state.Cash >= def.BuyPrice &&
                    ordinaryPool.Any(c => c.SellPoolItemIds.Contains(id)));

            // Prefer a customer carrying a soft-pity directive or hard-pity commission material when overdue.
            Func<CustomerDef, bool>? preferredSellerFilter = null;
            var softPityDirective = activeBoostDirectives.FirstOrDefault(d =>
                state.Director.DirectiveDroughtVisits.GetValueOrDefault(d.Id) >= (d.SoftPityVisits ?? cfg.DirectiveSoftPitySellerVisits));
            if (softPityDirective is not null)
            {
                preferredSellerFilter = c => c.SellPoolItemIds.Contains(softPityDirective.ItemId);
            }
            else if (hardPityCommissionItemId is not null)
            {
                preferredSellerFilter = c => c.SellPoolItemIds.Contains(hardPityCommissionItemId);
            }

            customer = PickOrdinaryCustomer(
                state,
                ordinaryPool,
                reservedCustomerIds,
                preferredSellerFilter,
                requireFilterMatch: false);

            // --- Tier 3: Story Directive Boost + Soft Pity ---
            ItemDef? boostedOffer = null;
            foreach (var directive in activeBoostDirectives)
            {
                if (!customer.SellPoolItemIds.Contains(directive.ItemId)) continue;
                var boostedItem = data.Items[directive.ItemId];
                int drought = state.Director.DirectiveDroughtVisits.GetValueOrDefault(directive.Id);
                int softStart = directive.SoftPityVisits ?? cfg.DirectiveSoftPitySellerVisits;
                double effectiveChance = directive.BoostChance;
                if (drought >= softStart)
                {
                    int over = drought - softStart + 1;
                    effectiveChance = Math.Min(0.92, effectiveChance + over * 0.12);
                }

                if (DeterministicRng.NextDouble(state) < effectiveChance)
                {
                    boostedOffer = boostedItem;
                    if (drought >= softStart)
                    {
                        pityTriggered = $"DirectiveSoftPity:{directive.Id}(v{drought})";
                    }
                    break;
                }
            }

            if (boostedOffer is not null)
            {
                offer = boostedOffer;
                poolChannel = "StoryDirectiveBoost";
                compactTraces.Add(new CandidateWeightTrace(
                    ItemId: offer.Id,
                    BaseWeight: 1.0,
                    PreferredMultiplier: 1.0,
                    AgingMultiplier: 1.0,
                    CraftedMultiplier: 1.0,
                    SpaceMultiplier: 1.0,
                    CommissionDeficitMultiplier: 1.0,
                    EarlyDayMultiplier: 1.0,
                    DuplicatePenaltyMultiplier: 1.0,
                    CooldownMultiplier: 1.0,
                    RepeatDecayMultiplier: 1.0,
                    PityBonusMultiplier: 10.0,
                    FinalWeight: 10.0,
                    Selected: true));
            }
            else if (hardPityCommissionItemId is not null && customer.SellPoolItemIds.Contains(hardPityCommissionItemId))
            {
                offer = data.Items[hardPityCommissionItemId];
                poolChannel = "CommissionHardPity";
                pityTriggered = $"CommissionHardPity:{hardPityCommissionItemId}(v{state.Director.CommissionInputDroughtVisits.GetValueOrDefault(hardPityCommissionItemId)})";
                compactTraces.Add(new CandidateWeightTrace(
                    ItemId: offer.Id,
                    BaseWeight: 1.0,
                    PreferredMultiplier: 1.0,
                    AgingMultiplier: 1.0,
                    CraftedMultiplier: 1.0,
                    SpaceMultiplier: 1.0,
                    CommissionDeficitMultiplier: cfg.CommissionDeficitWeightMultiplier,
                    EarlyDayMultiplier: 1.0,
                    DuplicatePenaltyMultiplier: 1.0,
                    CooldownMultiplier: 1.0,
                    RepeatDecayMultiplier: 1.0,
                    PityBonusMultiplier: 10.0,
                    FinalWeight: 10.0,
                    Selected: true));
            }
            else
            {
                // --- Tier 4: Smart Drop Split (80% Context / 20% Natural) + Dynamic Resupply + Affinity ---
                contextSplitProb = Math.Clamp(cfg.SellerContextSplitProbability, 0.0, 0.95);
                bool useContextPool = DeterministicRng.NextDouble(state) < contextSplitProb;
                poolChannel = useContextPool ? "ContextSmartDrop" : "NaturalExploration";

                var pool = workingItems.Where(i => customer.SellPoolItemIds.Contains(i.Id)).ToList();
                if (pool.Count == 0) pool = workingItems;

                var freshPool = pool.Where(i => !state.TodayOfferedItemIds.Contains(i.Id)).ToList();
                if (freshPool.Count > 0) pool = freshPool;

                if (useContextPool)
                {
                    var affordable = pool.Where(i => i.BuyPrice <= state.Cash).ToList();
                    if (affordable.Count > 0)
                    {
                        pool = affordable;
                    }
                }

                var traces = new List<CandidateWeightTrace>(pool.Count);
                var weights = new double[pool.Count];
                double totalWeight = 0.0;

                double earlyTaper = state.Day <= cfg.EarlyDayAffinityMaxDay
                    ? (cfg.EarlyDayAffinityMaxDay - state.Day + 1) / (double)Math.Max(1, cfg.EarlyDayAffinityMaxDay)
                    : 0.0;

                for (int i = 0; i < pool.Count; i++)
                {
                    var item = pool[i];
                    double baseW = 1.0;
                    double commDeficitMul = 1.0;
                    double earlyMul = 1.0;
                    double dupPenaltyMul = 1.0;
                    double spaceMul = 1.0;
                    double pityMul = 1.0;

                    if (useContextPool)
                    {
                        int effectiveQty = snapshot.EffectiveStock.GetValueOrDefault(item.Id);

                        // Dynamic Resupply: unlocked commission raw-material deficit + partial-recipe synergy.
                        if (snapshot.CommissionInputDeficits.GetValueOrDefault(item.Id) > 0)
                        {
                            commDeficitMul = Math.Max(1.0, cfg.CommissionDeficitWeightMultiplier);
                            if (snapshot.PartialRecipeAffinityItemIds.Contains(item.Id))
                            {
                                commDeficitMul *= Math.Max(1.0, cfg.PartialRecipeSynergyMultiplier);
                            }

                            int commDrought = state.Director.CommissionInputDroughtVisits.GetValueOrDefault(item.Id);
                            if (commDrought >= Math.Max(1, cfg.CommissionInputSoftPitySellerVisits))
                            {
                                int over = commDrought - cfg.CommissionInputSoftPitySellerVisits + 1;
                                pityMul = 1.0 + over * 0.35;
                            }
                        }
                        else if (effectiveQty == 0)
                        {
                            // Mild zero-stock variety restock preference.
                            commDeficitMul = Math.Max(1.0, cfg.ZeroStockRestockMultiplier);
                        }

                        // Early-day tapering onboarding affinity for manageable everyday / material stock.
                        if (earlyTaper > 0.0 && item.CellArea <= 2 && item.BuyPrice <= 20)
                        {
                            earlyMul = 1.0 + earlyTaper * Math.Max(0.0, cfg.EarlyDayAffinityBonus);
                        }

                        // Dampen overstocked non-quest duplicates (counting live + in-flight!).
                        if (effectiveQty >= 2 && !snapshot.ProtectedItemIds.Contains(item.Id))
                        {
                            dupPenaltyMul = Math.Clamp(cfg.OverstockedDuplicatePenaltyMultiplier, 0.1, 1.0);
                        }

                        // Tight-space penalty for 2x2 items when cabinet is getting crowded.
                        if (snapshot.Space.CabinetOccupancy > 0.65 && item.CellArea >= 4)
                        {
                            spaceMul = Math.Clamp(cfg.LargeItemTightSpacePenaltyMultiplier, 0.1, 1.0);
                        }
                    }

                    double positiveBoost = commDeficitMul * earlyMul * pityMul;
                    double cappedPositive = Math.Min(positiveBoost, Math.Max(1.0, cfg.MaxSingleItemUtilityMultiplier));
                    double finalW = baseW * cappedPositive * dupPenaltyMul * spaceMul;

                    weights[i] = finalW;
                    totalWeight += finalW;
                    traces.Add(new CandidateWeightTrace(
                        ItemId: item.Id,
                        BaseWeight: baseW,
                        PreferredMultiplier: 1.0,
                        AgingMultiplier: 1.0,
                        CraftedMultiplier: 1.0,
                        SpaceMultiplier: spaceMul,
                        CommissionDeficitMultiplier: commDeficitMul,
                        EarlyDayMultiplier: earlyMul,
                        DuplicatePenaltyMultiplier: dupPenaltyMul,
                        CooldownMultiplier: 1.0,
                        RepeatDecayMultiplier: 1.0,
                        PityBonusMultiplier: pityMul,
                        FinalWeight: finalW,
                        Selected: false));
                }

                int pickedIdx = SampleWeightedIndex(state, weights, totalWeight);
                offer = pool[pickedIdx];
                if (pityTriggered is null &&
                    useContextPool &&
                    snapshot.CommissionInputDeficits.GetValueOrDefault(offer.Id) > 0)
                {
                    int pickedCommDrought = state.Director.CommissionInputDroughtVisits.GetValueOrDefault(offer.Id);
                    if (pickedCommDrought >= Math.Max(1, cfg.CommissionInputSoftPitySellerVisits))
                    {
                        pityTriggered = $"CommissionSoftPity:{offer.Id}(v{pickedCommDrought})";
                    }
                }
                traces[pickedIdx] = traces[pickedIdx] with { Selected = true };
                compactTraces = traces
                    .OrderByDescending(t => t.Selected ? 1 : 0)
                    .ThenByDescending(t => t.FinalWeight)
                    .Take(8)
                    .ToList();
            }
        }

        // Update stateful seller drought counters for active supply directives and commission deficits.
        foreach (var dir in supplyDirectives)
        {
            if (!IsInBoostWindow(dir, state.Day) && !dir.PityDays.Contains(state.Day)) continue;
            if (string.Equals(dir.ItemId, offer.Id, StringComparison.Ordinal))
            {
                state.Director.DirectiveDroughtVisits.Remove(dir.Id);
            }
            else
            {
                state.Director.DirectiveDroughtVisits[dir.Id] =
                    state.Director.DirectiveDroughtVisits.GetValueOrDefault(dir.Id) + 1;
            }
        }

        foreach (var deficitItemId in snapshot.CommissionInputDeficits.Keys)
        {
            if (string.Equals(deficitItemId, offer.Id, StringComparison.Ordinal))
            {
                state.Director.CommissionInputDroughtVisits.Remove(deficitItemId);
            }
            else
            {
                state.Director.CommissionInputDroughtVisits[deficitItemId] =
                    state.Director.CommissionInputDroughtVisits.GetValueOrDefault(deficitItemId) + 1;
            }
        }

        state.TodayOrdinarySellerCount++;
        state.TodayOfferedItemIds.Add(offer.Id);
        MarkOrdinaryCustomerUsed(state, customer.Id, ordinaryPool.Count);

        var visit = new CustomerVisit
        {
            VisitId = visitId,
            QueueSlot = nextSlot,
            CustomerId = customer.Id,
            Kind = VisitKind.TradeSellToShop,
            OfferItemId = offer.Id
        };

        var trace = new EncounterDecisionTrace(
            Day: state.Day,
            QueueSlot: nextSlot,
            VisitId: visitId,
            CustomerId: customer.Id,
            Kind: VisitKind.TradeSellToShop,
            SelectedItemId: offer.Id,
            IntentReason: intentReason,
            BaseBuyProbability: baseBuyProb,
            BagToken: bagToken,
            CashRiskSignal: cashRiskSignal,
            SpacePressureSignal: spacePressureSignal,
            AdaptationFactor: state.Director.AdaptationFactor,
            ClampedBuyDelta: clampedBuyDelta,
            PoolChannel: poolChannel,
            ContextSplitProbability: contextSplitProb,
            ProtectedFilteredOutCount: 0,
            SpatialFilteredOutCount: spatialFilteredOut,
            PityTriggered: pityTriggered,
            Snapshot: snapshotSummary,
            CandidateWeights: compactTraces);

        return (visit, trace);
    }

    // --- Feedback hooks for bounded AdaptationFactor & state pruning ---

    public void OnOrdinaryTradeAccepted(GameState state, GameDataRepository data)
    {
        var cfg = data.Config.EncounterDirector;
        if (cfg is null || !cfg.Enabled) return;

        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);

        if (state.Cash >= data.Config.DailyUtilityCost * 2.5)
        {
            AdjustAdaptation(state, cfg, -cfg.AdaptationDecayOnHealthyTrade);
        }
    }

    public void OnOrdinaryTradeDeclined(GameState state, GameDataRepository data, CustomerVisit visit)
    {
        var cfg = data.Config.EncounterDirector;
        if (cfg is null || !cfg.Enabled) return;

        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);

        // Only genuine buyer stockout declines raise AdaptationFactor (prevents manual decline farming).
        if (visit.Kind == VisitKind.TradeBuyFromShop &&
            !string.IsNullOrWhiteSpace(visit.RequestItemId) &&
            _economy.GetItemCount(state, visit.RequestItemId) == 0)
        {
            AdjustAdaptation(state, cfg, cfg.AdaptationStepOnStockout);
        }
    }

    public void OnOverflowStress(GameState state, GameDataRepository data)
    {
        var cfg = data.Config.EncounterDirector;
        if (cfg is null || !cfg.Enabled) return;

        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);
        AdjustAdaptation(state, cfg, cfg.AdaptationStepOnOverflowStress);
    }

    public void OnDayClosed(GameState state, GameDataRepository data)
    {
        var cfg = data.Config.EncounterDirector;
        if (cfg is null || !cfg.Enabled) return;

        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);

        int util = Math.Max(1, data.Config.DailyUtilityCost);
        if (state.Cash < util)
        {
            AdjustAdaptation(state, cfg, cfg.AdaptationStepOnLowCashClosing);
        }
        else if (state.Cash >= util * 3)
        {
            AdjustAdaptation(state, cfg, -cfg.AdaptationDailyHealthyDecay);
        }
    }

    public void PruneDailyTracking(GameState state, GameDataRepository data)
    {
        var cfg = data.Config.EncounterDirector ?? new EncounterDirectorConfig();
        state.Director ??= new EncounterDirectorState();
        state.Director.EnsureNormalized(cfg.MinAdaptationFactor, cfg.MaxAdaptationFactor);

        // Remove unsold-drought entries for items no longer in stock so save state stays compact.
        var liveStock = _economy.GetStockCountsByItemId(state, includeCounter: true, includePending: true);
        var staleUnsold = state.Director.UnsoldItemDroughtVisits.Keys
            .Where(id => liveStock.GetValueOrDefault(id) <= 0)
            .ToList();
        foreach (var id in staleUnsold)
        {
            state.Director.UnsoldItemDroughtVisits.Remove(id);
        }

        // Remove directive drought entries for directives that are no longer active.
        var activeDirIds = _story.GetActiveItemDirectives(state, data)
            .Where(IsSupplyDirective)
            .Select(d => d.Id)
            .ToHashSet(StringComparer.Ordinal);
        var staleDirs = state.Director.DirectiveDroughtVisits.Keys
            .Where(id => !activeDirIds.Contains(id))
            .ToList();
        foreach (var id in staleDirs)
        {
            state.Director.DirectiveDroughtVisits.Remove(id);
        }
    }

    private static void AdjustAdaptation(GameState state, EncounterDirectorConfig cfg, double delta)
    {
        double min = Math.Max(0.1, cfg.MinAdaptationFactor);
        double max = Math.Max(min, cfg.MaxAdaptationFactor);
        state.Director.AdaptationFactor = Math.Clamp(state.Director.AdaptationFactor + delta, min, max);
    }

    private static bool DrawFromBuySellBag(GameState state, double baseBuyProbability, int bagSize)
    {
        var bag = state.Director.BuySellBag;
        if (bag.Count == 0)
        {
            int size = Math.Max(2, bagSize);
            double exactBuys = size * baseBuyProbability;
            int buySlots = (int)Math.Floor(exactBuys);
            double frac = exactBuys - buySlots;
            if (frac > 1e-9 && DeterministicRng.NextDouble(state) < frac)
            {
                buySlots++;
            }
            buySlots = Math.Clamp(buySlots, 0, size);

            for (int i = 0; i < buySlots; i++) bag.Add(true);
            for (int i = buySlots; i < size; i++) bag.Add(false);

            // Fisher-Yates shuffle via DeterministicRng
            for (int i = bag.Count - 1; i > 0; i--)
            {
                int j = DeterministicRng.NextInt(state, i + 1);
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }
        }

        int lastIdx = bag.Count - 1;
        bool token = bag[lastIdx];
        bag.RemoveAt(lastIdx);
        return token;
    }

    private static int SampleWeightedIndex(GameState state, double[] weights, double totalWeight)
    {
        if (weights.Length == 0) return 0;
        if (totalWeight <= 0.0)
        {
            return DeterministicRng.NextInt(state, weights.Length);
        }

        double roll = DeterministicRng.NextDouble(state) * totalWeight;
        double cumulative = 0.0;
        for (int i = 0; i < weights.Length; i++)
        {
            cumulative += weights[i];
            if (roll < cumulative)
            {
                return i;
            }
        }

        return weights.Length - 1;
    }

    private static bool IsSupplyDirective(StoryItemDirectiveDef directive) =>
        directive.BoostChance > 0.0 ||
        directive.PityDays.Count > 0 ||
        directive.SoftPityVisits.HasValue ||
        directive.HardPityVisits.HasValue;

    private static bool IsSideQuestDirective(StoryItemDirectiveDef directive) =>
        !string.IsNullOrWhiteSpace(directive.StoryArcId) &&
        !string.Equals(directive.StoryArcId, "main", StringComparison.OrdinalIgnoreCase);

    private static bool IsInBoostWindow(StoryItemDirectiveDef directive, int day) =>
        (!directive.BoostMinDay.HasValue || day >= directive.BoostMinDay.Value) &&
        (!directive.BoostMaxDay.HasValue || day <= directive.BoostMaxDay.Value);

    private static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private void RecordTrace(EncounterDecisionTrace trace)
    {
        LastDecisionTrace = trace;
        _recentTraces.Add(trace);
        if (_recentTraces.Count > MaxTraceHistory)
        {
            _recentTraces.RemoveAt(0);
        }
    }

    internal static CustomerDef PickOrdinaryCustomer(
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

    internal static void MarkOrdinaryCustomerUsed(GameState state, string customerId, int poolCount)
    {
        state.TodayVisitedCustomerIds.Add(customerId);
        state.TodayVisitedOrdinaryCustomerIds.Add(customerId);
        if (state.TodayVisitedOrdinaryCustomerIds.Count >= poolCount)
        {
            state.TodayVisitedOrdinaryCustomerIds.Clear();
        }
        state.LastOrdinaryCustomerId = customerId;
    }
}
