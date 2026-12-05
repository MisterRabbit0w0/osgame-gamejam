using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public static class GameDataValidator
{
    private static readonly HashSet<string> DisabledLegacyPostHorizonMailIds = new(StringComparer.Ordinal)
    {
        "mail_sq2_du_note_day16",
        "mail_yy_painting_day17",
        "mail_father_day19"
    };

    public static List<string> Validate(GameDataRepository repo)
    {
        var errors = new List<string>();

        // 0. Warehouse grid, customer weights, item sizes, and startingInventory packing
        if (repo.Config.WarehouseWidth < 2 || repo.Config.WarehouseHeight < 2)
        {
            errors.Add(
                $"Config warehouse size {repo.Config.WarehouseWidth}x{repo.Config.WarehouseHeight} must be at least 2x2.");
        }
        if (repo.Config.DailyCommissionLimit <= 0)
        {
            errors.Add($"Config dailyCommissionLimit {repo.Config.DailyCommissionLimit} must be positive.");
        }
        if (repo.Config.DailyCommissionPerRecipeLimit <= 0)
        {
            errors.Add($"Config dailyCommissionPerRecipeLimit {repo.Config.DailyCommissionPerRecipeLimit} must be positive.");
        }
        if (repo.Config.NormalNpcBuyProbability is < 0.0 or > 1.0)
        {
            errors.Add($"Config normalNpcBuyProbability {repo.Config.NormalNpcBuyProbability} must be in [0, 1].");
        }
        if (repo.Config.NormalNpcInStockBuyWeight <= 0.0)
        {
            errors.Add($"Config normalNpcInStockBuyWeight {repo.Config.NormalNpcInStockBuyWeight} must be positive.");
        }
        if (repo.Config.NormalNpcOutOfStockBuyWeight < 0.0)
        {
            errors.Add($"Config normalNpcOutOfStockBuyWeight {repo.Config.NormalNpcOutOfStockBuyWeight} must be non-negative.");
        }
        if (repo.Config.NormalNpcPreferredItemMultiplier <= 0.0)
        {
            errors.Add($"Config normalNpcPreferredItemMultiplier {repo.Config.NormalNpcPreferredItemMultiplier} must be positive.");
        }
        if (repo.Config.EncounterDirector is { } dirCfg)
        {
            if (dirCfg.BuySellBagSize < 2)
            {
                errors.Add($"Config encounterDirector.buySellBagSize {dirCfg.BuySellBagSize} must be >= 2.");
            }
            if (dirCfg.LowCashDeadbandMultiplier <= 0.0)
            {
                errors.Add($"Config encounterDirector.lowCashDeadbandMultiplier {dirCfg.LowCashDeadbandMultiplier} must be positive.");
            }
            if (dirCfg.HighOccupancyDeadband is <= 0.0 or >= 1.0)
            {
                errors.Add($"Config encounterDirector.highOccupancyDeadband {dirCfg.HighOccupancyDeadband} must be in (0, 1).");
            }
            if (dirCfg.MaxBuyBiasDelta is < 0.0 or > 0.5)
            {
                errors.Add($"Config encounterDirector.maxBuyBiasDelta {dirCfg.MaxBuyBiasDelta} must be in [0, 0.5].");
            }
            if (dirCfg.LowStockDeadbandUnits < 1)
            {
                errors.Add($"Config encounterDirector.lowStockDeadbandUnits {dirCfg.LowStockDeadbandUnits} must be >= 1.");
            }
            if (dirCfg.EmptyStockSellerBiasDelta is < -0.45 or > 0.0)
            {
                errors.Add($"Config encounterDirector.emptyStockSellerBiasDelta {dirCfg.EmptyStockSellerBiasDelta} must be in [-0.45, 0].");
            }
            if (dirCfg.MinAdaptationFactor <= 0.0 || dirCfg.MaxAdaptationFactor < dirCfg.MinAdaptationFactor)
            {
                errors.Add($"Config encounterDirector adaptation range [{dirCfg.MinAdaptationFactor}, {dirCfg.MaxAdaptationFactor}] is invalid.");
            }
            if (dirCfg.BuyerContextSplitProbability is < 0.0 or > 1.0)
            {
                errors.Add($"Config encounterDirector.buyerContextSplitProbability {dirCfg.BuyerContextSplitProbability} must be in [0, 1].");
            }
            if (dirCfg.SellerContextSplitProbability is < 0.0 or > 1.0)
            {
                errors.Add($"Config encounterDirector.sellerContextSplitProbability {dirCfg.SellerContextSplitProbability} must be in [0, 1].");
            }
            if (dirCfg.MaxSingleItemUtilityMultiplier < 1.0)
            {
                errors.Add($"Config encounterDirector.maxSingleItemUtilityMultiplier {dirCfg.MaxSingleItemUtilityMultiplier} must be >= 1.");
            }
            if (dirCfg.StockoutSoftPityThreshold <= 0 || dirCfg.StockoutHardPityThreshold < dirCfg.StockoutSoftPityThreshold)
            {
                errors.Add($"Config encounterDirector stockout pity thresholds ({dirCfg.StockoutSoftPityThreshold}/{dirCfg.StockoutHardPityThreshold}) are invalid.");
            }
            if (dirCfg.DirectiveSoftPitySellerVisits <= 0 || dirCfg.DirectiveHardPitySellerVisits < dirCfg.DirectiveSoftPitySellerVisits)
            {
                errors.Add($"Config encounterDirector directive pity thresholds ({dirCfg.DirectiveSoftPitySellerVisits}/{dirCfg.DirectiveHardPitySellerVisits}) are invalid.");
            }
            if (dirCfg.CommissionInputSoftPitySellerVisits <= 0 || dirCfg.CommissionInputHardPitySellerVisits < dirCfg.CommissionInputSoftPitySellerVisits)
            {
                errors.Add($"Config encounterDirector commission input pity thresholds ({dirCfg.CommissionInputSoftPitySellerVisits}/{dirCfg.CommissionInputHardPitySellerVisits}) are invalid.");
            }
        }

        foreach (var item in repo.Items.Values)
        {
            if (!ItemDef.IsAllowedGridSize(item.GridWidth, item.GridHeight))
            {
                errors.Add(
                    $"Item '{item.Id}' has invalid grid size {item.GridWidth}x{item.GridHeight}. Allowed: 1x1, 1x2, 2x1, 2x2.");
            }
        }

        // Verify startingInventory references valid items and tradable items pack cleanly into the warehouse grid.
        // Non-sellable keepsake/memorial items route directly to the separate memorial vault (0 warehouse cells).
        var startingExpand = new List<ItemDef>();
        foreach (var (itemId, qty) in repo.Config.StartingInventory)
        {
            if (qty <= 0)
            {
                errors.Add($"Config startingInventory item '{itemId}' has non-positive quantity {qty}.");
                continue;
            }
            if (!repo.Items.TryGetValue(itemId, out var def))
            {
                errors.Add($"Config startingInventory references unknown item '{itemId}'.");
                continue;
            }
            if (def.IsNonSellableKeepsake)
            {
                continue;
            }
            for (int i = 0; i < qty; i++)
            {
                startingExpand.Add(def);
            }
        }

        if (repo.Config.WarehouseWidth >= 2 && repo.Config.WarehouseHeight >= 2 && startingExpand.Count > 0)
        {
            var simState = new GameState
            {
                WarehouseWidth = repo.Config.WarehouseWidth,
                WarehouseHeight = repo.Config.WarehouseHeight
            };
            var simEconomy = new EconomySystem();
            foreach (var def in startingExpand
                         .OrderByDescending(i => i.CellArea)
                         .ThenBy(i => i.Id, StringComparer.Ordinal))
            {
                if (!simEconomy.TryAddItemToWarehouse(simState, repo, def.Id, out _).Success)
                {
                    errors.Add(
                        $"Config startingInventory does not fit into {repo.Config.WarehouseWidth}x{repo.Config.WarehouseHeight} warehouse (failed placing '{def.Id}' {def.GridWidth}x{def.GridHeight}).");
                    break;
                }
            }
        }

        var knownEventIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var evt in repo.ScheduledVisits)
        {
            if (string.IsNullOrWhiteSpace(evt.Id))
            {
                errors.Add("Scheduled visit has empty id.");
                continue;
            }
            if (!knownEventIds.Add(evt.Id))
            {
                errors.Add($"Duplicate scheduled visit id '{evt.Id}'.");
            }
        }

        var knownMailIds = new HashSet<string>(repo.Mails.Keys, StringComparer.Ordinal);
        var knownArcIds = new HashSet<string>(
            repo.StoryRules.Arcs.Where(a => !string.IsNullOrWhiteSpace(a.Id)).Select(a => a.Id),
            StringComparer.Ordinal);

        var producedFlags = CollectProducedFlags(repo);
        var producedUnlocks = CollectProducedUnlocks(repo);
        var knownPaperTopics = new HashSet<string>(
            repo.Papers.Values.SelectMany(p => p.TopicTags).Where(t => !string.IsNullOrWhiteSpace(t)),
            StringComparer.Ordinal);
        var condValidation = new ConditionValidationContext
        {
            Repo = repo,
            KnownEventIds = knownEventIds,
            KnownMailIds = knownMailIds,
            ProducedFlags = producedFlags,
            ProducedUnlocks = producedUnlocks,
            KnownPaperTopics = knownPaperTopics,
            CheckProducedFlags = true
        };

        var visitsById = repo.ScheduledVisits
            .Where(e => !string.IsNullOrWhiteSpace(e.Id))
            .GroupBy(e => e.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        // 1. Commissions
        foreach (var comm in repo.Commissions.Values)
        {
            if (comm.LeadDays <= 0)
            {
                errors.Add($"Commission '{comm.Id}' has non-positive leadDays {comm.LeadDays}.");
            }
            if (comm.Fee < 0)
            {
                errors.Add($"Commission '{comm.Id}' has negative fee {comm.Fee}.");
            }
            if (comm.OutputQuantity <= 0)
            {
                errors.Add($"Commission '{comm.Id}' has non-positive outputQuantity {comm.OutputQuantity}.");
            }
            foreach (var input in comm.Inputs)
            {
                if (!repo.Items.ContainsKey(input.ItemId))
                {
                    errors.Add($"Commission '{comm.Id}' references unknown input item '{input.ItemId}'.");
                }
                if (input.Quantity <= 0)
                {
                    errors.Add($"Commission '{comm.Id}' has non-positive quantity {input.Quantity} for '{input.ItemId}'.");
                }
            }
            if (!repo.Items.ContainsKey(comm.OutputItemId))
            {
                errors.Add($"Commission '{comm.Id}' references unknown output item '{comm.OutputItemId}'.");
            }
            if (!comm.UnlockedByDefault && !producedUnlocks.Contains(comm.Id))
            {
                errors.Add($"Commission '{comm.Id}' requires unlock '{comm.Id}', which is never unlocked by any dialogue.");
            }
            ValidateStoryArcRef(comm.StoryArcId, $"Commission '{comm.Id}'", knownArcIds, errors);
            if (comm.Time is not null)
            {
                ValidateTimeTrigger(comm.Time, $"Commission '{comm.Id}'", condValidation, errors);
            }
            if (comm.Lock is not null)
            {
                ValidateLock(comm.Lock, $"Commission '{comm.Id}'", condValidation, errors);
            }
        }

        // 2. Mails
        foreach (var mail in repo.Mails.Values)
        {
            var mCtx = $"Mail '{mail.Id}'";
            if (!string.IsNullOrWhiteSpace(mail.AttachedItemId))
            {
                if (!repo.Items.ContainsKey(mail.AttachedItemId))
                {
                    errors.Add($"{mCtx} references unknown attached item '{mail.AttachedItemId}'.");
                }
                if (mail.AttachedQuantity <= 0)
                {
                    errors.Add($"{mCtx} has non-positive attachedQuantity {mail.AttachedQuantity}.");
                }
            }
            ValidateStoryArcRef(mail.StoryArcId, mCtx, knownArcIds, errors);
            bool allowLegacyPostHorizonOverflow =
                DisabledLegacyPostHorizonMailIds.Contains(mail.Id) &&
                !mail.Time.MaxDay.HasValue &&
                (mail.Time.MinDay ?? 1) > repo.Config.TotalDays;
            ValidateTimeTrigger(mail.Time, mCtx, condValidation, errors, allowLegacyPostHorizonOverflow);
            ValidateLock(mail.Lock, mCtx, condValidation, errors);
            ValidateTemporalConsistency(mCtx, mail.Time, mail.Lock, repo, visitsById, errors);
        }

        // 3. Customers
        var knownPortraitKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var customer in repo.Customers.Values)
        {
            if (string.IsNullOrWhiteSpace(customer.PortraitKey) || !DialoguePortraitRules.IsValidKeyFormat(customer.PortraitKey))
            {
                errors.Add($"Customer '{customer.Id}' has invalid portraitKey '{customer.PortraitKey}'.");
            }
            else
            {
                knownPortraitKeys.Add(customer.PortraitKey.Trim());
            }

            foreach (var itemId in customer.SellPoolItemIds)
            {
                if (!repo.Items.ContainsKey(itemId))
                {
                    errors.Add($"Customer '{customer.Id}' sellPool references unknown item '{itemId}'.");
                }
            }
            foreach (var itemId in customer.BuyPoolItemIds)
            {
                if (!repo.Items.ContainsKey(itemId))
                {
                    errors.Add($"Customer '{customer.Id}' buyPool references unknown item '{itemId}'.");
                }
            }

            ValidateLineSequencePool(customer.SellAcceptedLines, $"Customer '{customer.Id}' sellAcceptedLines", requireNonEmpty: false, errors);
            ValidateLineSequencePool(customer.BuyAcceptedLines, $"Customer '{customer.Id}' buyAcceptedLines", requireNonEmpty: false, errors);
            ValidateLineSequencePool(customer.SellDeclinedLines, $"Customer '{customer.Id}' sellDeclinedLines", requireNonEmpty: false, errors);
            ValidateLineSequencePool(customer.BuyDeclinedLines, $"Customer '{customer.Id}' buyDeclinedLines", requireNonEmpty: false, errors);
        }

        // 4. StoryRules (Arcs, ItemDirectives, PerspectiveMilestones)
        ValidateStoryRules(repo, knownArcIds, condValidation, errors);

        // 5. Scheduled Story Visits
        foreach (var evt in repo.ScheduledVisits)
        {
            var ctx = $"Schedule '{evt.Id}'";
            if (!repo.Customers.ContainsKey(evt.CustomerId))
            {
                errors.Add($"{ctx} references unknown customer '{evt.CustomerId}'.");
            }
            if (!repo.Dialogues.ContainsKey(evt.DialogueId))
            {
                errors.Add($"{ctx} references unknown dialogue '{evt.DialogueId}'.");
            }
            ValidateStoryArcRef(evt.StoryArcId, ctx, knownArcIds, errors);

            if (evt.Timing is not null)
            {
                if (!evt.Timing.Period.HasValue)
                {
                    errors.Add($"{ctx} timing must specify a valid period.");
                }
                else if (!Enum.IsDefined(evt.Timing.Period.Value))
                {
                    errors.Add($"{ctx} timing has invalid period '{evt.Timing.Period.Value}'.");
                }
                if (evt.Timing.Moment.HasValue && !Enum.IsDefined(evt.Timing.Moment.Value))
                {
                    errors.Add($"{ctx} timing has invalid moment '{evt.Timing.Moment.Value}'.");
                }
            }

            var time = evt.Time;
            var lockDef = evt.Lock;
            ValidateTimeTrigger(time, ctx, condValidation, errors);
            ValidateLock(lockDef, ctx, condValidation, errors);

            // Topic reachability within [minDay, maxDay] (also respecting EvenDaysOnly)
            if (lockDef.RequiredTodayTopics.Count > 0 && repo.Papers.Count > 0)
            {
                int minDay = time.MinDay ?? 1;
                int maxDay = Math.Min(time.MaxDay ?? repo.Config.TotalDays, repo.Config.TotalDays);
                bool anyMatchingPaperDay = false;
                for (int d = minDay; d <= maxDay; d++)
                {
                    if (time.EvenDaysOnly && d % 2 != 0) continue;
                    if (repo.Papers.TryGetValue(d, out var paper) &&
                        lockDef.RequiredTodayTopics.All(t => paper.TopicTags.Contains(t, StringComparer.Ordinal)))
                    {
                        anyMatchingPaperDay = true;
                        break;
                    }
                }
                if (!anyMatchingPaperDay)
                {
                    errors.Add($"{ctx} requires todayTopics [{string.Join(", ", lockDef.RequiredTodayTopics)}] that never co-occur in papers.json within Days {minDay}..{maxDay}.");
                }
            }

            foreach (var completeFlag in evt.CompleteOnFlags)
            {
                ValidateFlagProduced(completeFlag, $"{ctx} completeOnFlags", producedFlags, errors);
            }

            ValidateTemporalConsistency(ctx, time, lockDef, repo, visitsById, errors);
        }

        // 5b. Dependency cycle checks (scheduled events)
        ValidateEventDependencyCycles(visitsById, errors);

        // 6. Dialogues
        foreach (var graph in repo.Dialogues.Values)
        {
            ValidateDialogueGraph(graph, repo, knownPortraitKeys, condValidation, errors);
        }

        // 7. Endings & NarrativeTexts
        if (string.IsNullOrWhiteSpace(repo.Endings.Bankruptcy.Title) ||
            string.IsNullOrWhiteSpace(repo.Endings.Bankruptcy.LeadParagraph))
        {
            errors.Add("Endings.Bankruptcy is missing title or leadParagraph.");
        }
        if (string.IsNullOrWhiteSpace(repo.Endings.GoodEnding.Title) ||
            string.IsNullOrWhiteSpace(repo.Endings.GoodEnding.LeadParagraph))
        {
            errors.Add("Endings.GoodEnding is missing title or leadParagraph.");
        }
        foreach (var ep in repo.Endings.GoodEnding.Epilogues)
        {
            var eCtx = $"Ending epilogue '{ep.Id}'";
            if (ep.Lock is not null)
            {
                ValidateLock(ep.Lock, eCtx, condValidation, errors);
            }
            for (int bIdx = 0; bIdx < ep.Branches.Count; bIdx++)
            {
                var branch = ep.Branches[bIdx];
                var bCtx = $"{eCtx} branch #{bIdx + 1}";
                if (string.IsNullOrWhiteSpace(branch.Text))
                {
                    errors.Add($"{bCtx} has empty text.");
                }
                if (branch.Lock is not null)
                {
                    ValidateLock(branch.Lock, bCtx, condValidation, errors);
                }
            }
        }
        if (repo.NarrativeTexts.SonEveningReflections.Count == 0 ||
            repo.NarrativeTexts.SonEveningReflections.All(r => r.MinPerspective > 0))
        {
            errors.Add("NarrativeTexts.SonEveningReflections must include a baseline reflection with minPerspective <= 0.");
        }
        ValidateLineSequencePool(repo.NarrativeTexts.DefaultSellAcceptedLines, "NarrativeTexts.DefaultSellAcceptedLines", requireNonEmpty: false, errors);
        ValidateLineSequencePool(repo.NarrativeTexts.DefaultBuyAcceptedLines, "NarrativeTexts.DefaultBuyAcceptedLines", requireNonEmpty: false, errors);
        ValidateLineSequencePool(repo.NarrativeTexts.DefaultSellDeclinedLines, "NarrativeTexts.DefaultSellDeclinedLines", requireNonEmpty: false, errors);
        ValidateLineSequencePool(repo.NarrativeTexts.DefaultBuyDeclinedLines, "NarrativeTexts.DefaultBuyDeclinedLines", requireNonEmpty: false, errors);

        return errors;
    }

    private static void ValidateLineSequencePool(
        List<List<string>>? pool,
        string ctx,
        bool requireNonEmpty,
        List<string> errors)
    {
        if (pool is null || pool.Count == 0)
        {
            if (requireNonEmpty)
            {
                errors.Add($"{ctx} must contain at least one dialogue sequence.");
            }
            return;
        }

        for (int i = 0; i < pool.Count; i++)
        {
            var seq = pool[i];
            if (seq is null || seq.Count == 0)
            {
                errors.Add($"{ctx} entry #{i + 1} is empty.");
                continue;
            }
            for (int j = 0; j < seq.Count; j++)
            {
                if (string.IsNullOrWhiteSpace(seq[j]))
                {
                    errors.Add($"{ctx} entry #{i + 1} line #{j + 1} is blank.");
                }
            }
        }
    }

    private static void ValidateTemporalConsistency(
        string ctx,
        StoryTimeTriggerDef time,
        StoryPrerequisiteLockDef lockDef,
        GameDataRepository repo,
        Dictionary<string, ScheduledStoryVisitDef> visitsById,
        List<string> errors)
    {
        int minDay = time.MinDay ?? 1;
        int maxDay = time.MaxDay ?? repo.Config.TotalDays;

        var referencedEvents = new HashSet<string>(lockDef.RequiredCompletedEvents, StringComparer.Ordinal);
        foreach (var evtId in time.MinDaysAfterEvent.Keys) referencedEvents.Add(evtId);
        referencedEvents.UnionWith(time.DaysAfterEvent.Keys);

        foreach (var reqEvtId in referencedEvents)
        {
            if (visitsById.TryGetValue(reqEvtId, out var parentEvt))
            {
                var pTime = parentEvt.Time;
                int parentMinDay = pTime.MinDay ?? 1;
                int parentMaxDay = pTime.MaxDay ?? repo.Config.TotalDays;
                bool hasExactDay = time.DaysAfterEvent.TryGetValue(reqEvtId, out var exactDelay);
                int minDelay = Math.Max(exactDelay, time.MinDaysAfterEvent.GetValueOrDefault(reqEvtId));
                if ((long)parentMinDay + minDelay > maxDay ||
                    (hasExactDay && ((long)parentMaxDay + exactDelay < minDay || exactDelay < minDelay)))
                {
                    errors.Add($"{ctx} (Days {minDay}..{maxDay}) requires event '{reqEvtId}' (minDay {parentMinDay}) + delay {minDelay}, which is temporally impossible.");
                }
            }
        }
    }

    private static void ValidateEventDependencyCycles(
        Dictionary<string, ScheduledStoryVisitDef> visitsById,
        List<string> errors)
    {
        var graph = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (id, evt) in visitsById)
        {
            var deps = new HashSet<string>(StringComparer.Ordinal);
            var time = evt.Time;
            var lockDef = evt.Lock;
            foreach (var d in lockDef.RequiredCompletedEvents) deps.Add(d);
            foreach (var d in time.MinDaysAfterEvent.Keys) deps.Add(d);
            deps.UnionWith(time.DaysAfterEvent.Keys);
            graph[id] = deps.Where(visitsById.ContainsKey).ToList();
        }

        DetectDependencyCycles(graph, "Schedule", errors);
    }

    private static void DetectDependencyCycles(
        Dictionary<string, List<string>> graph,
        string kindLabel,
        List<string> errors)
    {
        // 0 = unvisited, 1 = visiting, 2 = visited
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);

        void Dfs(string node, Stack<string> path)
        {
            state[node] = 1;
            path.Push(node);
            if (graph.TryGetValue(node, out var neighbors))
            {
                foreach (var next in neighbors)
                {
                    var nextState = state.GetValueOrDefault(next, 0);
                    if (nextState == 1)
                    {
                        if (reported.Add(next))
                        {
                            errors.Add($"{kindLabel} '{next}' is part of a circular prerequisite dependency cycle.");
                        }
                    }
                    else if (nextState == 0)
                    {
                        Dfs(next, path);
                    }
                }
            }
            path.Pop();
            state[node] = 2;
        }

        foreach (var id in graph.Keys)
        {
            if (state.GetValueOrDefault(id, 0) == 0)
            {
                Dfs(id, new Stack<string>());
            }
        }
    }

    private static void ValidateStoryRules(
        GameDataRepository repo,
        HashSet<string> knownArcIds,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        var seenArcIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var arc in repo.StoryRules.Arcs)
        {
            if (string.IsNullOrWhiteSpace(arc.Id))
            {
                errors.Add("StoryRules.Arcs contains an entry with empty id.");
            }
            else if (!seenArcIds.Add(arc.Id))
            {
                errors.Add($"StoryRules.Arcs contains duplicate arc id '{arc.Id}'.");
            }
        }

        var seenDirectives = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in repo.StoryRules.ItemDirectives)
        {
            var ctx = $"StoryRules.ItemDirective '{dir.Id}'";
            if (string.IsNullOrWhiteSpace(dir.Id))
            {
                errors.Add("StoryRules.ItemDirectives contains an entry with empty id.");
            }
            else if (!seenDirectives.Add(dir.Id))
            {
                errors.Add($"StoryRules.ItemDirectives contains duplicate id '{dir.Id}'.");
            }

            if (!repo.Items.ContainsKey(dir.ItemId))
            {
                errors.Add($"{ctx} references unknown item '{dir.ItemId}'.");
            }
            if (dir.BoostChance < 0 || dir.BoostChance > 1)
            {
                errors.Add($"{ctx} has invalid boostChance {dir.BoostChance} (must be 0..1).");
            }
            if (dir.BoostMinDay.HasValue && dir.BoostMaxDay.HasValue && dir.BoostMinDay.Value > dir.BoostMaxDay.Value)
            {
                errors.Add($"{ctx} has boostMinDay ({dir.BoostMinDay}) > boostMaxDay ({dir.BoostMaxDay}).");
            }
            foreach (var pityDay in dir.PityDays)
            {
                if (pityDay < 1 || pityDay > repo.Config.TotalDays)
                {
                    errors.Add($"{ctx} has invalid pityDay {pityDay} (must be within 1..{repo.Config.TotalDays}).");
                }
            }
            if (dir.SoftPityVisits.HasValue && dir.SoftPityVisits.Value <= 0)
            {
                errors.Add($"{ctx} has non-positive softPityVisits {dir.SoftPityVisits}.");
            }
            if (dir.HardPityVisits.HasValue && dir.HardPityVisits.Value <= 0)
            {
                errors.Add($"{ctx} has non-positive hardPityVisits {dir.HardPityVisits}.");
            }
            if (dir.SoftPityVisits.HasValue && dir.HardPityVisits.HasValue && dir.SoftPityVisits.Value > dir.HardPityVisits.Value)
            {
                errors.Add($"{ctx} has softPityVisits ({dir.SoftPityVisits}) > hardPityVisits ({dir.HardPityVisits}).");
            }
            ValidateStoryArcRef(dir.StoryArcId, ctx, knownArcIds, errors);
            if (dir.Time is not null)
            {
                ValidateTimeTrigger(dir.Time, ctx, condValidation, errors);
            }
            if (dir.Lock is not null)
            {
                ValidateLock(dir.Lock, ctx, condValidation, errors);
            }
        }

        for (int i = 0; i < repo.StoryRules.FlagCounterMilestones.Count; i++)
        {
            var ms = repo.StoryRules.FlagCounterMilestones[i];
            var mCtx = $"StoryRules.FlagCounterMilestone #{i + 1}";
            if (string.IsNullOrWhiteSpace(ms.CounterFlag))
            {
                errors.Add($"{mCtx} has empty counterFlag.");
            }
            else
            {
                ValidateFlagProduced(ms.CounterFlag, mCtx, condValidation.ProducedFlags, errors);
            }
            if (ms.Threshold <= 0)
            {
                errors.Add($"{mCtx} has non-positive threshold {ms.Threshold}.");
            }
            if (string.IsNullOrWhiteSpace(ms.GrantFlag))
            {
                errors.Add($"{mCtx} has empty grantFlag.");
            }
            else if (ms.GrantFlag.Contains('!') || ms.GrantFlag.Contains('=') || ms.GrantFlag.Contains('<') || ms.GrantFlag.Contains('>'))
            {
                errors.Add($"{mCtx} grantFlag '{ms.GrantFlag}' must be a plain flag name without comparison/negation operators.");
            }
            if (ms.NeighborHelpBonus < 0)
            {
                errors.Add($"{mCtx} has negative neighborHelpBonus {ms.NeighborHelpBonus}.");
            }
        }

        for (int i = 0; i < repo.StoryRules.PerspectiveMilestones.Count; i++)
        {
            var pm = repo.StoryRules.PerspectiveMilestones[i];
            var pCtx = $"StoryRules.PerspectiveMilestone #{i + 1}";
            if (pm.TargetPerspective < 0)
            {
                errors.Add($"{pCtx} has negative targetPerspective {pm.TargetPerspective}.");
            }
            if (string.IsNullOrWhiteSpace(pm.Condition))
            {
                errors.Add($"{pCtx} is missing a condition expression.");
            }
            else
            {
                errors.AddRange(StoryProcessor.ValidateConditionExpression(pm.Condition, pCtx, condValidation));
            }
        }
    }

    private static void ValidateDialogueGraph(
        DialogueGraphDef graph,
        GameDataRepository repo,
        HashSet<string> knownPortraitKeys,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        if (!graph.Nodes.ContainsKey(graph.EntryNodeId))
        {
            errors.Add($"Dialogue '{graph.Id}' entryNodeId '{graph.EntryNodeId}' does not exist.");
        }

        foreach (var (nodeKey, node) in graph.Nodes)
        {
            if (!string.Equals(nodeKey, node.Id, StringComparison.Ordinal))
            {
                errors.Add($"Dialogue '{graph.Id}' node key '{nodeKey}' mismatches node.Id '{node.Id}'.");
            }
            if (!string.IsNullOrWhiteSpace(node.PortraitKey) &&
                !DialoguePortraitRules.IsKnownPortraitKey(node.PortraitKey, knownPortraitKeys))
            {
                errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' references unknown or invalid portraitKey '{node.PortraitKey}'.");
            }
            if (!DialoguePortraitRules.IsAllowedExpression(node.Expression))
            {
                var allowed = string.Join(", ", DialoguePortraitRules.CanonicalExpressions);
                errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' has unknown expression '{node.Expression}'. Allowed: {allowed}.");
            }
            if (!string.IsNullOrWhiteSpace(node.NextNodeId) && !graph.Nodes.ContainsKey(node.NextNodeId))
            {
                errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' references missing nextNodeId '{node.NextNodeId}'.");
            }

            for (int bIdx = 0; bIdx < node.Branches.Count; bIdx++)
            {
                var br = node.Branches[bIdx];
                var brCtx = $"Dialogue '{graph.Id}' node '{node.Id}' branch #{bIdx + 1}";
                if (string.IsNullOrWhiteSpace(br.NextNodeId) || !graph.Nodes.ContainsKey(br.NextNodeId))
                {
                    errors.Add($"{brCtx} references missing nextNodeId '{br.NextNodeId}'.");
                }
                if (!string.IsNullOrWhiteSpace(br.Condition))
                {
                    errors.AddRange(StoryProcessor.ValidateConditionExpression(br.Condition, brCtx, condValidation));
                }
            }

            ValidateActions(repo, $"Dialogue '{graph.Id}' node '{node.Id}'", node.OnEnterActions, errors);

            bool hasResourceGatedChoice = false;
            bool hasUnconditionalResourceFreeChoice = false;
            for (int i = 0; i < node.Choices.Count; i++)
            {
                var choice = node.Choices[i];
                var ctx = $"Dialogue '{graph.Id}' node '{node.Id}' choice #{i + 1}";
                if (string.IsNullOrWhiteSpace(choice.Text))
                {
                    errors.Add($"{ctx} has empty text.");
                }
                if (!string.IsNullOrWhiteSpace(choice.NextNodeId) && !graph.Nodes.ContainsKey(choice.NextNodeId))
                {
                    errors.Add($"{ctx} references missing nextNodeId '{choice.NextNodeId}'.");
                }
                if (!string.IsNullOrWhiteSpace(choice.RequireItemId) && !repo.Items.ContainsKey(choice.RequireItemId))
                {
                    errors.Add($"{ctx} references unknown requireItemId '{choice.RequireItemId}'.");
                }
                ValidateActions(repo, ctx, choice.Actions, errors);

                if (IsChoiceResourceGated(choice))
                {
                    hasResourceGatedChoice = true;
                }
                else
                {
                    hasUnconditionalResourceFreeChoice = true;
                }
            }

            // Soft-lock prevention check: if any choice is resource-gated, ensure there is an unconditional
            // resource-free fallback choice when no node-level fallback next exists.
            if (hasResourceGatedChoice &&
                !hasUnconditionalResourceFreeChoice &&
                string.IsNullOrWhiteSpace(node.NextNodeId) &&
                node.Branches.Count == 0)
            {
                errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' has choices but no unconditional/resource-free fallback choice (soft-lock risk).");
            }
        }

        // Reachability & exit-path cycle checks (only when entry exists).
        if (graph.Nodes.ContainsKey(graph.EntryNodeId))
        {
            var reachable = new HashSet<string>(StringComparer.Ordinal) { graph.EntryNodeId };
            var bfs = new Queue<string>();
            bfs.Enqueue(graph.EntryNodeId);

            while (bfs.Count > 0)
            {
                var cur = graph.Nodes[bfs.Dequeue()];
                foreach (var target in GetOutgoingTargets(cur))
                {
                    if (graph.Nodes.ContainsKey(target) && reachable.Add(target))
                    {
                        bfs.Enqueue(target);
                    }
                }
            }

            foreach (var nid in graph.Nodes.Keys)
            {
                if (!reachable.Contains(nid))
                {
                    errors.Add($"Dialogue '{graph.Id}' node '{nid}' is unreachable from entry '{graph.EntryNodeId}'.");
                }
            }

            // Reverse reachability from nodes that can terminate the dialogue (detect pure cycles with no exit).
            var canExit = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (nid, node) in graph.Nodes)
            {
                bool terminalLinear = node.Choices.Count == 0 && string.IsNullOrWhiteSpace(node.NextNodeId);
                bool terminalChoice = node.Choices.Any(c => string.IsNullOrWhiteSpace(c.NextNodeId));
                if (terminalLinear || terminalChoice)
                {
                    canExit.Add(nid);
                }
            }

            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var nid in reachable)
                {
                    if (canExit.Contains(nid)) continue;
                    var node = graph.Nodes[nid];
                    if (GetOutgoingTargets(node).Any(t => canExit.Contains(t)))
                    {
                        canExit.Add(nid);
                        changed = true;
                    }
                }
            }

            foreach (var nid in reachable)
            {
                if (!canExit.Contains(nid))
                {
                    errors.Add($"Dialogue '{graph.Id}' node '{nid}' has no path to exit (infinite dialogue cycle).");
                }
            }
        }
    }

    private static IEnumerable<string> GetOutgoingTargets(DialogueNodeDef node)
    {
        if (!string.IsNullOrWhiteSpace(node.NextNodeId))
        {
            yield return node.NextNodeId;
        }
        foreach (var br in node.Branches)
        {
            if (!string.IsNullOrWhiteSpace(br.NextNodeId))
            {
                yield return br.NextNodeId;
            }
        }
        foreach (var ch in node.Choices)
        {
            if (!string.IsNullOrWhiteSpace(ch.NextNodeId))
            {
                yield return ch.NextNodeId;
            }
        }
    }

    private static bool IsChoiceResourceGated(DialogueChoiceDef choice)
    {
        if (!string.IsNullOrWhiteSpace(choice.RequireItemId) ||
            (choice.RequireMinCash ?? 0) > 0)
        {
            return true;
        }

        return choice.Actions.Any(a =>
            a.Type is DialogueActionType.TakePlayerItem or DialogueActionType.StartCommission ||
            (a.Type == DialogueActionType.AdjustCash && a.Amount < 0));
    }

    private static void ValidateTimeTrigger(
        StoryTimeTriggerDef time,
        string ctx,
        ConditionValidationContext condValidation,
        List<string> errors,
        bool allowImplicitMaxDayOverflow = false)
    {
        var repo = condValidation.Repo;
        var knownEventIds = condValidation.KnownEventIds;
        var producedFlags = condValidation.ProducedFlags;

        int minDay = time.MinDay ?? 1;
        int maxDay = time.MaxDay ?? repo.Config.TotalDays;

        if (minDay < 1)
        {
            errors.Add($"{ctx} has invalid minDay {minDay} (must be >= 1).");
        }
        if (!allowImplicitMaxDayOverflow && maxDay < minDay)
        {
            errors.Add($"{ctx} has maxDay ({maxDay}) < minDay ({minDay}).");
        }
        if (minDay >= 1 && maxDay >= minDay && time.EvenDaysOnly)
        {
            bool anyEvenDay = false;
            for (int d = minDay; d <= maxDay; d++)
            {
                if (d % 2 == 0)
                {
                    anyEvenDay = true;
                    break;
                }
            }
            if (!anyEvenDay)
            {
                errors.Add($"{ctx} day window {minDay}..{maxDay} has no day matching evenDaysOnly.");
            }
        }
        if (time.CooldownDays < 0)
        {
            errors.Add($"{ctx} has negative cooldownDays {time.CooldownDays}.");
        }
        if (time.CustomerSlot == 0)
        {
            errors.Add($"{ctx} has customerSlot 0 (use 1-based positive slot or negative from-end index like -1).");
        }
        foreach (var (field, delays) in new[]
                 {
                     ("minDaysAfterEvent", time.MinDaysAfterEvent),
                     ("daysAfterEvent", time.DaysAfterEvent)
                 })
        {
            foreach (var (evtId, delay) in delays)
            {
                if (!knownEventIds.Contains(evtId))
                {
                    errors.Add($"{ctx} {field} references unknown event '{evtId}'.");
                }
                if (delay < 0)
                {
                    errors.Add($"{ctx} {field} for '{evtId}' has negative delay {delay}.");
                }
            }
        }
        foreach (var (flag, delay) in time.MinDaysAfterFlag)
        {
            if (string.IsNullOrWhiteSpace(flag))
            {
                errors.Add($"{ctx} minDaysAfterFlag contains empty flag name.");
            }
            else
            {
                ValidateFlagProduced(flag, $"{ctx} minDaysAfterFlag", producedFlags, errors);
            }
            if (delay < 0)
            {
                errors.Add($"{ctx} minDaysAfterFlag for '{flag}' has negative delay {delay}.");
            }
        }
    }

    private static void ValidateLock(
        StoryPrerequisiteLockDef lockDef,
        string ctx,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        var repo = condValidation.Repo;

        if (condValidation.CheckProducedFlags)
        {
            foreach (var flag in lockDef.RequiredFlags.Concat(lockDef.ForbiddenFlags))
            {
                ValidateFlagProduced(flag, ctx, condValidation.ProducedFlags, errors);
            }
        }

        foreach (var evtId in lockDef.RequiredCompletedEvents)
        {
            if (!condValidation.KnownEventIds.Contains(evtId))
            {
                errors.Add($"{ctx} lock references unknown event '{evtId}'.");
            }
        }

        foreach (var stack in lockDef.RequireInventoryItems.Concat(lockDef.ForbidInventoryItems))
        {
            if (!repo.Items.ContainsKey(stack.ItemId))
            {
                errors.Add($"{ctx} lock references unknown item '{stack.ItemId}'.");
            }
            if (stack.Quantity <= 0)
            {
                errors.Add($"{ctx} lock has non-positive item quantity {stack.Quantity} for '{stack.ItemId}'.");
            }
        }

        foreach (var commId in lockDef.ForbiddenActiveCommissions)
        {
            if (!repo.Commissions.ContainsKey(commId))
            {
                errors.Add($"{ctx} lock references unknown commission '{commId}'.");
            }
        }
    }

    private static void ValidateStoryArcRef(string? arcId, string ctx, HashSet<string> knownArcIds, List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(arcId) && knownArcIds.Count > 0 && !knownArcIds.Contains(arcId))
        {
            errors.Add($"{ctx} references unknown storyArcId '{arcId}'.");
        }
    }

    private static HashSet<string> CollectProducedFlags(GameDataRepository repo)
    {
        var flags = new HashSet<string>(StringComparer.Ordinal);

        void CollectFromActions(IEnumerable<DialogueActionDef> actions)
        {
            foreach (var act in actions)
            {
                if (act.Type is DialogueActionType.SetFlag or DialogueActionType.AddFlagCounter &&
                    !string.IsNullOrWhiteSpace(act.Target))
                {
                    flags.Add(act.Target);
                }
            }
        }

        foreach (var graph in repo.Dialogues.Values)
        {
            foreach (var node in graph.Nodes.Values)
            {
                CollectFromActions(node.OnEnterActions);
                foreach (var ch in node.Choices)
                {
                    CollectFromActions(ch.Actions);
                }
            }
        }

        foreach (var comm in repo.Commissions.Values)
        {
            foreach (var f in comm.SetFlagsOnComplete)
            {
                if (!string.IsNullOrWhiteSpace(f)) flags.Add(f);
            }
        }

        foreach (var ms in repo.StoryRules.FlagCounterMilestones)
        {
            if (!string.IsNullOrWhiteSpace(ms.GrantFlag)) flags.Add(ms.GrantFlag);
        }

        return flags;
    }

    private static HashSet<string> CollectProducedUnlocks(GameDataRepository repo)
    {
        var unlocks = new HashSet<string>(StringComparer.Ordinal);

        void CollectFromActions(IEnumerable<DialogueActionDef> actions)
        {
            foreach (var act in actions)
            {
                if (act.Type == DialogueActionType.UnlockCommission && !string.IsNullOrWhiteSpace(act.Target))
                {
                    unlocks.Add(act.Target);
                }
            }
        }

        foreach (var graph in repo.Dialogues.Values)
        {
            foreach (var node in graph.Nodes.Values)
            {
                CollectFromActions(node.OnEnterActions);
                foreach (var ch in node.Choices)
                {
                    CollectFromActions(ch.Actions);
                }
            }
        }

        foreach (var comm in repo.Commissions.Values)
        {
            if (comm.UnlockedByDefault && !string.IsNullOrWhiteSpace(comm.Id))
            {
                unlocks.Add(comm.Id);
            }
        }

        return unlocks;
    }

    private static void ValidateFlagProduced(string flag, string ctx, HashSet<string> producedFlags, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(flag)) return;

        var name = flag.Trim();
        if (name.Contains('!') || name.Contains('=') || name.Contains('<') || name.Contains('>'))
        {
            errors.Add($"{ctx} flag '{name}' must be a plain flag name without comparison/negation operators.");
            return;
        }
        if (!producedFlags.Contains(name))
        {
            errors.Add($"{ctx} references flag '{name}' which is never produced by any dialogue, commission, mail, or milestone.");
        }
    }

    private static void ValidateActions(
        GameDataRepository repo,
        string context,
        List<DialogueActionDef> actions,
        List<string> errors)
    {
        foreach (var act in actions)
        {
            switch (act.Type)
            {
                case DialogueActionType.GivePlayerItem:
                case DialogueActionType.TakePlayerItem:
                    if (!repo.Items.ContainsKey(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} references unknown item '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.GiveMemorial:
                    if (!repo.Items.TryGetValue(act.Target, out var memItem))
                    {
                        errors.Add($"{context} action GiveMemorial references unknown item '{act.Target}'.");
                    }
                    else if (!memItem.IsNonSellableKeepsake)
                    {
                        errors.Add($"{context} action GiveMemorial targets non-memorial item '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.UnlockCommission:
                case DialogueActionType.StartCommission:
                    if (!repo.Commissions.ContainsKey(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} references unknown commission '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.SetFlag:
                case DialogueActionType.ClearFlag:
                case DialogueActionType.AddFlagCounter:
                    if (string.IsNullOrWhiteSpace(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} has empty target.");
                    }
                    break;
            }
        }
    }
}
