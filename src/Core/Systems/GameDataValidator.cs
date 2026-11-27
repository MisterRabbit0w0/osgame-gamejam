using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public static class GameDataValidator
{
    public static List<string> Validate(GameDataRepository repo)
    {
        var errors = new List<string>();

        // 0. Warehouse grid, customer weights, item sizes, and startingInventory packing
        if (repo.Config.WarehouseWidth < 2 || repo.Config.WarehouseHeight < 2)
        {
            errors.Add(
                $"Config warehouse size {repo.Config.WarehouseWidth}x{repo.Config.WarehouseHeight} must be at least 2x2.");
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

        var extraEntryNodesByDialogue = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var evt in repo.ScheduledVisits)
        {
            foreach (var route in evt.Routes)
            {
                var targetDlg = string.IsNullOrWhiteSpace(route.DialogueId) ? evt.DialogueId : route.DialogueId;
                if (!string.IsNullOrWhiteSpace(targetDlg) && !string.IsNullOrWhiteSpace(route.EntryNodeId))
                {
                    if (!extraEntryNodesByDialogue.TryGetValue(targetDlg, out var set))
                    {
                        set = new HashSet<string>(StringComparer.Ordinal);
                        extraEntryNodesByDialogue[targetDlg] = set;
                    }
                    set.Add(route.EntryNodeId);
                }
            }
        }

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
            ValidateStoryArcRef(comm.StoryArcId, $"Commission '{comm.Id}'", knownArcIds, errors);
            var commLock = comm.GetEffectiveLock();
            var commUnlockKey = string.IsNullOrWhiteSpace(commLock.UnlockKey) ? comm.Id : commLock.UnlockKey;
            if (comm.Time is not null)
            {
                ValidateTimeTrigger(comm.Time, $"Commission '{comm.Id}'", commUnlockKey, commLock.NeedsUnlock, condValidation, errors);
            }
            ValidateLock(commLock, comm.Id, $"Commission '{comm.Id}'", condValidation, errors);
            if (comm.OnCompleteUnlocks.Any(string.IsNullOrWhiteSpace))
            {
                errors.Add($"Commission '{comm.Id}' onCompleteUnlocks contains an empty unlock ID.");
            }
            ValidateActions(repo, $"Commission '{comm.Id}' onComplete", comm.OnCompleteActions, knownEventIds, errors);
        }

        // 2. Mails
        foreach (var mail in repo.Mails.Values)
        {
            var mCtx = $"Mail '{mail.Id}'";
            if (mail.Day < 1)
            {
                errors.Add($"{mCtx} has invalid day {mail.Day} (must be >= 1).");
            }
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
            var mailTime = mail.GetEffectiveTimeTrigger(repo.Config.TotalDays);
            var mailLock = mail.GetEffectiveLock();
            var mailUnlockKey = string.IsNullOrWhiteSpace(mailLock.UnlockKey) ? mail.Id : mailLock.UnlockKey;
            ValidateTimeTrigger(mailTime, mCtx, mailUnlockKey, mailLock.NeedsUnlock, condValidation, errors);
            ValidateLock(mailLock, mail.Id, mCtx, condValidation, errors);
            ValidateTemporalConsistency(mCtx, mailTime, mailLock, repo, visitsById, errors);
            if (mail.OnReadUnlocks.Any(string.IsNullOrWhiteSpace))
            {
                errors.Add($"{mCtx} onReadUnlocks contains an empty unlock ID.");
            }
            ValidateActions(repo, $"{mCtx} onRead", mail.OnReadActions, knownEventIds, errors);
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
        }

        // 4. StoryRules (Arcs, RecurringVisits, ItemDirectives, PerspectiveMilestones)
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
            if (!string.IsNullOrWhiteSpace(evt.RequireInventoryItemId) && !repo.Items.ContainsKey(evt.RequireInventoryItemId))
            {
                errors.Add($"{ctx} references unknown inventory item '{evt.RequireInventoryItemId}'.");
            }
            ValidateStoryArcRef(evt.StoryArcId, ctx, knownArcIds, errors);

            var time = evt.GetEffectiveTimeTrigger();
            var lockDef = evt.GetEffectiveLock();
            var evtUnlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? evt.Id : lockDef.UnlockKey;
            ValidateTimeTrigger(time, ctx, evtUnlockKey, lockDef.NeedsUnlock, condValidation, errors);
            ValidateLock(lockDef, evt.Id, ctx, condValidation, errors);

            // Topic reachability within [minDay, maxDay] (also respecting EvenDaysOnly / OddDaysOnly)
            if (lockDef.RequiredTodayTopics.Count > 0 && repo.Papers.Count > 0)
            {
                int minDay = time.Day ?? time.MinDay ?? 1;
                int maxDay = Math.Min(time.Day ?? time.MaxDay ?? repo.Config.TotalDays, repo.Config.TotalDays);
                bool anyMatchingPaperDay = false;
                for (int d = minDay; d <= maxDay; d++)
                {
                    if (time.EvenDaysOnly && d % 2 != 0) continue;
                    if (time.OddDaysOnly && d % 2 == 0) continue;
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

            foreach (var parentId in evt.InheritFromEvents)
            {
                if (!knownEventIds.Contains(parentId))
                {
                    errors.Add($"{ctx} inheritFromEvents references unknown event '{parentId}'.");
                }
            }
            foreach (var completeFlag in evt.CompleteOnFlags)
            {
                ValidateFlagProduced(completeFlag, $"{ctx} completeOnFlags", producedFlags, errors);
            }

            ValidateTemporalConsistency(ctx, time, lockDef, repo, visitsById, errors);

            for (int rIdx = 0; rIdx < evt.Routes.Count; rIdx++)
            {
                var route = evt.Routes[rIdx];
                var rCtx = $"{ctx} route #{rIdx + 1}";
                var targetDialogueId = string.IsNullOrWhiteSpace(route.DialogueId) ? evt.DialogueId : route.DialogueId;
                if (!repo.Dialogues.TryGetValue(targetDialogueId, out var rGraph))
                {
                    errors.Add($"{rCtx} references unknown dialogue '{targetDialogueId}'.");
                }
                else if (!string.IsNullOrWhiteSpace(route.EntryNodeId) && !rGraph.Nodes.ContainsKey(route.EntryNodeId))
                {
                    errors.Add($"{rCtx} references missing entryNodeId '{route.EntryNodeId}' in dialogue '{targetDialogueId}'.");
                }
                if (!string.IsNullOrWhiteSpace(route.Condition))
                {
                    errors.AddRange(StoryProcessor.ValidateConditionExpression(route.Condition, rCtx, condValidation));
                }
                if (route.Lock is not null)
                {
                    ValidateLock(route.Lock, evt.Id, rCtx, condValidation, errors);
                }
            }

            if (evt.OnComplete is not null)
            {
                if (evt.OnComplete.UnlockIds.Any(string.IsNullOrWhiteSpace))
                {
                    errors.Add($"{ctx} onComplete.unlockIds contains an empty unlock ID.");
                }
                ValidateActions(repo, $"{ctx} onComplete", evt.OnComplete.Actions, knownEventIds, errors);
            }
        }

        // 5b. Dependency cycle checks (mails and scheduled events)
        ValidateMailDependencyCycles(repo, errors);
        ValidateEventDependencyCycles(visitsById, errors);

        // 6. Dialogues
        foreach (var graph in repo.Dialogues.Values)
        {
            ValidateDialogueGraph(graph, repo, knownPortraitKeys, condValidation, extraEntryNodesByDialogue, errors);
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
            if (!string.IsNullOrWhiteSpace(ep.ConditionFlag))
            {
                ValidateFlagProduced(ep.ConditionFlag, eCtx, producedFlags, errors);
            }
            if (ep.Lock is not null)
            {
                ValidateLock(ep.Lock, null, eCtx, condValidation, errors);
            }
            for (int bIdx = 0; bIdx < ep.Branches.Count; bIdx++)
            {
                var branch = ep.Branches[bIdx];
                var bCtx = $"{eCtx} branch #{bIdx + 1}";
                if (string.IsNullOrWhiteSpace(branch.Text))
                {
                    errors.Add($"{bCtx} has empty text.");
                }
                if (!string.IsNullOrWhiteSpace(branch.ConditionFlag))
                {
                    ValidateFlagProduced(branch.ConditionFlag, bCtx, producedFlags, errors);
                }
                if (branch.Lock is not null)
                {
                    ValidateLock(branch.Lock, null, bCtx, condValidation, errors);
                }
            }
        }
        if (repo.NarrativeTexts.SonEveningReflections.Count == 0 ||
            repo.NarrativeTexts.SonEveningReflections.All(r => r.MinPerspective > 0))
        {
            errors.Add("NarrativeTexts.SonEveningReflections must include a baseline reflection with minPerspective <= 0.");
        }

        return errors;
    }

    private static void ValidateTemporalConsistency(
        string ctx,
        StoryTimeTriggerDef time,
        StoryPrerequisiteLockDef lockDef,
        GameDataRepository repo,
        Dictionary<string, ScheduledStoryVisitDef> visitsById,
        List<string> errors)
    {
        int minDay = time.Day ?? time.MinDay ?? 1;
        int maxDay = time.Day ?? time.MaxDay ?? repo.Config.TotalDays;

        var referencedEvents = new HashSet<string>(lockDef.RequiredCompletedEvents, StringComparer.Ordinal);
        foreach (var evtId in time.MinDaysAfterEvent.Keys) referencedEvents.Add(evtId);
        referencedEvents.UnionWith(time.DaysAfterEvent.Keys);

        foreach (var reqEvtId in referencedEvents)
        {
            if (visitsById.TryGetValue(reqEvtId, out var parentEvt))
            {
                var pTime = parentEvt.GetEffectiveTimeTrigger();
                int parentMinDay = pTime.Day ?? pTime.MinDay ?? 1;
                int parentMaxDay = pTime.Day ?? pTime.MaxDay ?? repo.Config.TotalDays;
                bool hasExactDay = time.DaysAfterEvent.TryGetValue(reqEvtId, out var exactDelay);
                int minDelay = Math.Max(exactDelay, time.MinDaysAfterEvent.GetValueOrDefault(reqEvtId));
                if ((long)parentMinDay + minDelay > maxDay ||
                    (hasExactDay && ((long)parentMaxDay + exactDelay < minDay || exactDelay < minDelay)))
                {
                    errors.Add($"{ctx} (Days {minDay}..{maxDay}) requires event '{reqEvtId}' (minDay {parentMinDay}) + delay {minDelay}, which is temporally impossible.");
                }
            }
        }

        var referencedMails = new HashSet<string>(lockDef.RequiredDeliveredMails, StringComparer.Ordinal);
        foreach (var mId in lockDef.RequiredReadMails) referencedMails.Add(mId);
        foreach (var mId in time.MinDaysAfterMailDelivered.Keys) referencedMails.Add(mId);

        foreach (var reqMailId in referencedMails)
        {
            if (repo.Mails.TryGetValue(reqMailId, out var reqMail))
            {
                var mTime = reqMail.GetEffectiveTimeTrigger(repo.Config.TotalDays);
                int mailMinDay = mTime.Day ?? mTime.MinDay ?? reqMail.Day;
                int minDelay = Math.Max(0, time.MinDaysAfterMailDelivered.GetValueOrDefault(reqMailId, 0));
                if (mailMinDay + minDelay > maxDay)
                {
                    errors.Add($"{ctx} (Days {minDay}..{maxDay}) requires mail '{reqMailId}' (minDay {mailMinDay}) + delay {minDelay}, which is temporally impossible.");
                }
            }
        }
    }

    private static void ValidateMailDependencyCycles(GameDataRepository repo, List<string> errors)
    {
        var graph = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var mail in repo.Mails.Values)
        {
            var deps = new HashSet<string>(StringComparer.Ordinal);
            var time = mail.GetEffectiveTimeTrigger(repo.Config.TotalDays);
            var lockDef = mail.GetEffectiveLock();
            foreach (var d in lockDef.RequiredDeliveredMails) deps.Add(d);
            foreach (var d in lockDef.RequiredReadMails) deps.Add(d);
            foreach (var d in time.MinDaysAfterMailDelivered.Keys) deps.Add(d);
            graph[mail.Id] = deps.Where(d => repo.Mails.ContainsKey(d)).ToList();
        }

        DetectDependencyCycles(graph, "Mail", errors);
    }

    private static void ValidateEventDependencyCycles(
        Dictionary<string, ScheduledStoryVisitDef> visitsById,
        List<string> errors)
    {
        var graph = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (id, evt) in visitsById)
        {
            var deps = new HashSet<string>(StringComparer.Ordinal);
            var time = evt.GetEffectiveTimeTrigger();
            var lockDef = evt.GetEffectiveLock();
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

        var seenRecurring = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rec in repo.StoryRules.RecurringVisits)
        {
            var ctx = $"StoryRules.RecurringVisit '{rec.Id}'";
            if (string.IsNullOrWhiteSpace(rec.Id))
            {
                errors.Add("StoryRules.RecurringVisits contains an entry with empty id.");
            }
            else if (!seenRecurring.Add(rec.Id))
            {
                errors.Add($"StoryRules.RecurringVisits contains duplicate id '{rec.Id}'.");
            }

            if (!repo.Customers.ContainsKey(rec.CustomerId))
            {
                errors.Add($"{ctx} references unknown customer '{rec.CustomerId}'.");
            }
            if (!string.IsNullOrWhiteSpace(rec.RequestItemId) && !repo.Items.ContainsKey(rec.RequestItemId))
            {
                errors.Add($"{ctx} references unknown requestItemId '{rec.RequestItemId}'.");
            }
            if (!string.IsNullOrWhiteSpace(rec.OfferItemId) && !repo.Items.ContainsKey(rec.OfferItemId))
            {
                errors.Add($"{ctx} references unknown offerItemId '{rec.OfferItemId}'.");
            }
            ValidateStoryArcRef(rec.StoryArcId, ctx, knownArcIds, errors);
            var recUnlockKey = string.IsNullOrWhiteSpace(rec.Lock?.UnlockKey) ? rec.Id : rec.Lock!.UnlockKey;
            if (rec.Time is not null)
            {
                ValidateTimeTrigger(rec.Time, ctx, recUnlockKey, rec.Lock?.NeedsUnlock ?? false, condValidation, errors);
            }
            if (rec.Lock is not null)
            {
                ValidateLock(rec.Lock, rec.Id, ctx, condValidation, errors);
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
            ValidateStoryArcRef(dir.StoryArcId, ctx, knownArcIds, errors);
            var dirUnlockKey = string.IsNullOrWhiteSpace(dir.Lock?.UnlockKey) ? dir.Id : dir.Lock!.UnlockKey;
            if (dir.Time is not null)
            {
                ValidateTimeTrigger(dir.Time, ctx, dirUnlockKey, dir.Lock?.NeedsUnlock ?? false, condValidation, errors);
            }
            if (dir.Lock is not null)
            {
                ValidateLock(dir.Lock, dir.Id, ctx, condValidation, errors);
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
            if (pm.Lock is not null)
            {
                ValidateLock(pm.Lock, null, pCtx, condValidation, errors);
            }
        }
    }

    private static void ValidateDialogueGraph(
        DialogueGraphDef graph,
        GameDataRepository repo,
        HashSet<string> knownPortraitKeys,
        ConditionValidationContext condValidation,
        Dictionary<string, HashSet<string>> extraEntryNodesByDialogue,
        List<string> errors)
    {
        if (!graph.Nodes.ContainsKey(graph.EntryNodeId))
        {
            errors.Add($"Dialogue '{graph.Id}' entryNodeId '{graph.EntryNodeId}' does not exist.");
        }

        for (int i = 0; i < graph.EntryBranches.Count; i++)
        {
            var eb = graph.EntryBranches[i];
            var ebCtx = $"Dialogue '{graph.Id}' entryBranch #{i + 1}";
            if (string.IsNullOrWhiteSpace(eb.NextNodeId) || !graph.Nodes.ContainsKey(eb.NextNodeId))
            {
                errors.Add($"{ebCtx} references missing node '{eb.NextNodeId}'.");
            }
            ValidateDialogueBranchConditions(eb, ebCtx, condValidation, errors);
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
                ValidateDialogueBranchConditions(br, brCtx, condValidation, errors);
            }

            ValidateActions(repo, $"Dialogue '{graph.Id}' node '{node.Id}'", node.OnEnterActions, condValidation.KnownEventIds, errors);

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
                foreach (var flag in choice.RequiredFlags.Concat(choice.ForbiddenFlags))
                {
                    ValidateFlagProduced(flag, ctx, condValidation.ProducedFlags, errors);
                }
                foreach (var (vk, _) in choice.RequiredVars)
                {
                    if (string.IsNullOrWhiteSpace(vk))
                    {
                        errors.Add($"{ctx} requireVars contains empty key.");
                    }
                }
                foreach (var evtId in choice.RequiredEvents.Concat(choice.ForbiddenEvents))
                {
                    if (!condValidation.KnownEventIds.Contains(evtId) && repo.GetScheduledVisit(evtId) is null)
                    {
                        errors.Add($"{ctx} references unknown event '{evtId}'.");
                    }
                }
                foreach (var unlockId in choice.RequiredUnlocked)
                {
                    var canonical = repo.GetScheduledVisit(unlockId)?.Id ?? repo.GetMail(unlockId)?.Id ?? unlockId;
                    if (string.IsNullOrWhiteSpace(unlockId))
                    {
                        errors.Add($"{ctx} requireUnlocked contains empty target.");
                    }
                    else if (!condValidation.ProducedUnlocks.Contains(unlockId) && !condValidation.ProducedUnlocks.Contains(canonical))
                    {
                        errors.Add($"{ctx} requires unlock '{unlockId}', which is never unlocked by any dialogue, event, mail, or commission.");
                    }
                }
                ValidateActions(repo, ctx, choice.Actions, condValidation.KnownEventIds, errors);

                if (IsChoiceResourceGated(choice))
                {
                    hasResourceGatedChoice = true;
                }
                else if (!IsChoiceVisibilityGated(choice))
                {
                    hasUnconditionalResourceFreeChoice = true;
                }
            }

            // Soft-lock prevention check: if any choice is resource-gated, ensure there is an unconditional
            // (or complementary flag-paired) resource-free fallback choice when no node-level fallback next exists.
            if (hasResourceGatedChoice &&
                !hasUnconditionalResourceFreeChoice &&
                !HasComplementaryFreeChoices(node.Choices) &&
                string.IsNullOrWhiteSpace(node.NextNodeId) &&
                node.Branches.Count == 0)
            {
                errors.Add($"Dialogue '{graph.Id}' node '{node.Id}' has choices but no unconditional/resource-free fallback choice (soft-lock risk).");
            }
        }

        // Reachability & exit-path cycle checks (only when entry exists).
        if (graph.Nodes.ContainsKey(graph.EntryNodeId))
        {
            var entryIds = new HashSet<string>(StringComparer.Ordinal) { graph.EntryNodeId };
            foreach (var eb in graph.EntryBranches)
            {
                if (!string.IsNullOrWhiteSpace(eb.NextNodeId) && graph.Nodes.ContainsKey(eb.NextNodeId))
                {
                    entryIds.Add(eb.NextNodeId);
                }
            }
            if (extraEntryNodesByDialogue.TryGetValue(graph.Id, out var routeEntries))
            {
                foreach (var re in routeEntries)
                {
                    if (graph.Nodes.ContainsKey(re)) entryIds.Add(re);
                }
            }

            var reachable = new HashSet<string>(StringComparer.Ordinal);
            var bfs = new Queue<string>(entryIds);
            foreach (var id in entryIds) reachable.Add(id);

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

    private static void ValidateDialogueBranchConditions(
        DialogueBranchDef branch,
        string ctx,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(branch.Condition))
        {
            errors.AddRange(StoryProcessor.ValidateConditionExpression(branch.Condition, ctx, condValidation));
        }
        foreach (var flag in branch.RequiredFlags.Concat(branch.ForbiddenFlags))
        {
            ValidateFlagProduced(flag, ctx, condValidation.ProducedFlags, errors);
        }
        foreach (var (vk, _) in branch.RequiredVars)
        {
            if (string.IsNullOrWhiteSpace(vk))
            {
                errors.Add($"{ctx} requiredVars contains empty key.");
            }
        }
    }

    private static bool IsChoiceResourceGated(DialogueChoiceDef choice)
    {
        if (!string.IsNullOrWhiteSpace(choice.RequireItemId) ||
            choice.RequireItemCategory.HasValue ||
            (choice.RequireMinCash ?? 0) > 0)
        {
            return true;
        }

        return choice.Actions.Any(a =>
            a.Type is DialogueActionType.TakePlayerItem or DialogueActionType.StartCommission ||
            (a.Type == DialogueActionType.AdjustCash && a.Amount < 0));
    }

    private static bool IsChoiceVisibilityGated(DialogueChoiceDef choice) =>
        choice.RequiredFlags.Count > 0 ||
        choice.ForbiddenFlags.Count > 0 ||
        choice.RequiredVars.Count > 0 ||
        choice.RequiredEvents.Count > 0 ||
        choice.ForbiddenEvents.Count > 0 ||
        choice.RequiredUnlocked.Count > 0;

    private static bool HasComplementaryFreeChoices(List<DialogueChoiceDef> choices)
    {
        var singleRequiredFlagFree = new HashSet<string>(StringComparer.Ordinal);
        var singleForbiddenFlagFree = new HashSet<string>(StringComparer.Ordinal);

        foreach (var ch in choices)
        {
            if (IsChoiceResourceGated(ch)) continue;
            if (ch.RequiredVars.Count > 0 || ch.RequiredEvents.Count > 0 ||
                ch.ForbiddenEvents.Count > 0 || ch.RequiredUnlocked.Count > 0)
            {
                continue;
            }

            if (ch.RequiredFlags.Count == 1 && ch.ForbiddenFlags.Count == 0)
            {
                singleRequiredFlagFree.Add(ch.RequiredFlags[0].Trim());
            }
            else if (ch.ForbiddenFlags.Count == 1 && ch.RequiredFlags.Count == 0)
            {
                singleForbiddenFlagFree.Add(ch.ForbiddenFlags[0].Trim());
            }
        }

        return singleRequiredFlagFree.Overlaps(singleForbiddenFlagFree);
    }

    private static void ValidateTimeTrigger(
        StoryTimeTriggerDef time,
        string ctx,
        string? effectiveUnlockKey,
        bool lockAlreadyChecksUnlock,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        var repo = condValidation.Repo;
        var knownEventIds = condValidation.KnownEventIds;
        var knownMailIds = condValidation.KnownMailIds;
        var producedFlags = condValidation.ProducedFlags;

        int minDay = time.Day ?? time.MinDay ?? 1;
        int maxDay = time.Day ?? time.MaxDay ?? repo.Config.TotalDays;

        if (minDay < 1)
        {
            errors.Add($"{ctx} has invalid minDay {minDay} (must be >= 1).");
        }
        if (maxDay < minDay)
        {
            errors.Add($"{ctx} has maxDay ({maxDay}) < minDay ({minDay}).");
        }
        if (time.EvenDaysOnly && time.OddDaysOnly)
        {
            errors.Add($"{ctx} cannot set both evenDaysOnly and oddDaysOnly.");
        }
        else if (minDay >= 1 && maxDay >= minDay && (time.EvenDaysOnly || time.OddDaysOnly))
        {
            bool anyParityMatch = false;
            for (int d = minDay; d <= maxDay; d++)
            {
                if ((time.EvenDaysOnly && d % 2 == 0) || (time.OddDaysOnly && d % 2 != 0))
                {
                    anyParityMatch = true;
                    break;
                }
            }
            if (!anyParityMatch)
            {
                errors.Add($"{ctx} day window {minDay}..{maxDay} has no day matching {(time.EvenDaysOnly ? "evenDaysOnly" : "oddDaysOnly")}.");
            }
        }
        if ((time.CooldownDays ?? 0) < 0)
        {
            errors.Add($"{ctx} has negative cooldownDays {time.CooldownDays}.");
        }
        if (time.CustomerSlot == 0)
        {
            errors.Add($"{ctx} has customerSlot 0 (use 1-based positive slot or negative from-end index like -1).");
        }
        if (time.MinCustomerSlot == 0 || time.MaxCustomerSlot == 0)
        {
            errors.Add($"{ctx} has 0 in minCustomerSlot/maxCustomerSlot (must be non-zero).");
        }
        if (time.MinCustomerSlot is > 0 && time.MaxCustomerSlot is > 0 && time.MinCustomerSlot > time.MaxCustomerSlot)
        {
            errors.Add($"{ctx} has minCustomerSlot ({time.MinCustomerSlot}) > maxCustomerSlot ({time.MaxCustomerSlot}).");
        }
        if (time.MinDaysAfterUnlock is < 0)
        {
            errors.Add($"{ctx} has negative minDaysAfterUnlock {time.MinDaysAfterUnlock}.");
        }
        else if (time.MinDaysAfterUnlock is > 0 && !lockAlreadyChecksUnlock)
        {
            var key = effectiveUnlockKey?.Trim();
            var canonical = string.IsNullOrWhiteSpace(key)
                ? null
                : (repo.GetScheduledVisit(key)?.Id ?? repo.GetMail(key)?.Id ?? key);
            if (string.IsNullOrWhiteSpace(key))
            {
                errors.Add($"{ctx} sets minDaysAfterUnlock but has no unlockKey.");
            }
            else if (!condValidation.ProducedUnlocks.Contains(key) &&
                     (canonical is null || !condValidation.ProducedUnlocks.Contains(canonical)))
            {
                errors.Add($"{ctx} sets minDaysAfterUnlock for '{key}', which is never unlocked by any dialogue, event, mail, or commission.");
            }
        }
        foreach (var (field, delays) in new[]
                 {
                     ("minDaysAfterEvent", time.MinDaysAfterEvent),
                     ("daysAfterEvent", time.DaysAfterEvent)
                 })
        {
            foreach (var (evtId, delay) in delays)
            {
                if (!knownEventIds.Contains(evtId) && repo.GetScheduledVisit(evtId) is null)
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
                if (flag.Contains('!') || flag.Contains('=') || flag.Contains('<') || flag.Contains('>'))
                {
                    errors.Add($"{ctx} minDaysAfterFlag key '{flag}' must be a plain flag name without comparison/negation operators.");
                }
                else
                {
                    ValidateFlagProduced(flag, $"{ctx} minDaysAfterFlag", producedFlags, errors);
                }
            }
            if (delay < 0)
            {
                errors.Add($"{ctx} minDaysAfterFlag for '{flag}' has negative delay {delay}.");
            }
        }
        foreach (var (mailId, delay) in time.MinDaysAfterMailDelivered)
        {
            if (!knownMailIds.Contains(mailId) && repo.GetMail(mailId) is null)
            {
                errors.Add($"{ctx} minDaysAfterMailDelivered references unknown mail '{mailId}'.");
            }
            if (delay < 0)
            {
                errors.Add($"{ctx} minDaysAfterMailDelivered for '{mailId}' has negative delay {delay}.");
            }
        }
    }

    private static void ValidateLock(
        StoryPrerequisiteLockDef lockDef,
        string? defaultUnlockKey,
        string ctx,
        ConditionValidationContext condValidation,
        List<string> errors)
    {
        var repo = condValidation.Repo;
        if (lockDef.NeedsUnlock)
        {
            var key = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? defaultUnlockKey : lockDef.UnlockKey;
            var canonical = string.IsNullOrWhiteSpace(key)
                ? null
                : (repo.GetScheduledVisit(key)?.Id ?? repo.GetMail(key)?.Id ?? key);
            if (string.IsNullOrWhiteSpace(key))
            {
                errors.Add($"{ctx} requires unlock but has no unlockKey.");
            }
            else if (!condValidation.ProducedUnlocks.Contains(key) &&
                     (canonical is null || !condValidation.ProducedUnlocks.Contains(canonical)))
            {
                errors.Add($"{ctx} requires unlock '{key}', which is never unlocked by any dialogue, event, mail, or commission.");
            }
        }

        if (condValidation.CheckProducedFlags)
        {
            foreach (var flag in lockDef.RequiredFlags.Concat(lockDef.AnyRequiredFlags).Concat(lockDef.ForbiddenFlags))
            {
                ValidateFlagProduced(flag, ctx, condValidation.ProducedFlags, errors);
            }
        }

        foreach (var (vk, _) in lockDef.RequiredVars.Concat(lockDef.ForbiddenVars))
        {
            if (string.IsNullOrWhiteSpace(vk))
            {
                errors.Add($"{ctx} lock contains empty story var key.");
            }
        }

        foreach (var evtId in lockDef.RequiredCompletedEvents
                     .Concat(lockDef.AnyRequiredCompletedEvents)
                     .Concat(lockDef.ForbiddenCompletedEvents))
        {
            if (!condValidation.KnownEventIds.Contains(evtId) && repo.GetScheduledVisit(evtId) is null)
            {
                errors.Add($"{ctx} lock references unknown event '{evtId}'.");
            }
        }

        foreach (var mailId in lockDef.RequiredReadMails.Concat(lockDef.RequiredDeliveredMails))
        {
            if (!condValidation.KnownMailIds.Contains(mailId) && repo.GetMail(mailId) is null)
            {
                errors.Add($"{ctx} lock references unknown mail '{mailId}'.");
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

        foreach (var memId in lockDef.RequiredMemorialIds)
        {
            if (!repo.Items.TryGetValue(memId, out var memItem))
            {
                errors.Add($"{ctx} lock references unknown memorial item '{memId}'.");
            }
            else if (!memItem.IsNonSellableKeepsake)
            {
                errors.Add($"{ctx} lock requiredMemorialIds targets non-memorial item '{memId}'.");
            }
        }

        foreach (var commId in lockDef.ForbiddenActiveCommissions)
        {
            if (!repo.Commissions.ContainsKey(commId))
            {
                errors.Add($"{ctx} lock references unknown commission '{commId}'.");
            }
        }

        if (!string.IsNullOrWhiteSpace(lockDef.Condition))
        {
            errors.AddRange(StoryProcessor.ValidateConditionExpression(lockDef.Condition, $"{ctx} lock", condValidation));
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
            CollectFromActions(comm.OnCompleteActions);
        }

        foreach (var mail in repo.Mails.Values)
        {
            CollectFromActions(mail.OnReadActions);
        }

        foreach (var evt in repo.ScheduledVisits)
        {
            if (evt.OnComplete is not null)
            {
                CollectFromActions(evt.OnComplete.Actions);
            }
        }

        foreach (var ms in repo.NarrativeTexts.CollectorMilestones)
        {
            if (!string.IsNullOrWhiteSpace(ms.Flag)) flags.Add(ms.Flag);
            foreach (var extra in ms.ExtraFlags)
            {
                if (!string.IsNullOrWhiteSpace(extra)) flags.Add(extra);
            }
        }

        foreach (var rec in repo.StoryRules.RecurringVisits)
        {
            if (!string.IsNullOrWhiteSpace(rec.SalesCounterFlag))
            {
                flags.Add(rec.SalesCounterFlag);
            }
        }

        // Baseline built-in counter flag for SQ4 collector even if recurringVisits was customized.
        flags.Add("collector_sales_count");

        return flags;
    }

    private static HashSet<string> CollectProducedUnlocks(GameDataRepository repo)
    {
        var unlocks = new HashSet<string>(StringComparer.Ordinal);

        void AddUnlock(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            unlocks.Add(id);
            var canonical = repo.GetScheduledVisit(id)?.Id ?? repo.GetMail(id)?.Id;
            if (!string.IsNullOrWhiteSpace(canonical))
            {
                unlocks.Add(canonical);
            }
        }

        void CollectFromActions(IEnumerable<DialogueActionDef> actions)
        {
            foreach (var act in actions)
            {
                if (act.Type is DialogueActionType.UnlockStory or DialogueActionType.UnlockCommission)
                {
                    AddUnlock(act.Target);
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

        foreach (var evt in repo.ScheduledVisits)
        {
            if (evt.OnComplete is not null)
            {
                foreach (var id in evt.OnComplete.UnlockIds)
                {
                    AddUnlock(id);
                }
                CollectFromActions(evt.OnComplete.Actions);
            }
        }

        foreach (var mail in repo.Mails.Values)
        {
            foreach (var id in mail.OnReadUnlocks)
            {
                AddUnlock(id);
            }
            CollectFromActions(mail.OnReadActions);
        }

        foreach (var comm in repo.Commissions.Values)
        {
            if (comm.UnlockedByDefault)
            {
                AddUnlock(comm.Id);
            }
            foreach (var id in comm.OnCompleteUnlocks)
            {
                AddUnlock(id);
            }
            CollectFromActions(comm.OnCompleteActions);
        }

        return unlocks;
    }

    private static void ValidateFlagProduced(string flagExpr, string ctx, HashSet<string> producedFlags, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(flagExpr)) return;

        var raw = flagExpr.Trim();
        if (raw.StartsWith('!'))
        {
            raw = raw[1..].Trim();
        }
        string baseName = StoryState.TrySplitComparison(raw, out var parsedName, out _, out _) ? parsedName : raw;
        if (!string.IsNullOrWhiteSpace(baseName) && !producedFlags.Contains(baseName))
        {
            errors.Add($"{ctx} references flag '{baseName}' which is never produced by any dialogue, commission, mail, or milestone.");
        }
    }

    private static void ValidateActions(
        GameDataRepository repo,
        string context,
        List<DialogueActionDef> actions,
        HashSet<string> knownEventIds,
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
                case DialogueActionType.CompleteEvent:
                    if (string.IsNullOrWhiteSpace(act.Target) || !knownEventIds.Contains(act.Target))
                    {
                        errors.Add($"{context} action CompleteEvent references unknown event '{act.Target}'.");
                    }
                    break;
                case DialogueActionType.SetStoryVar:
                    if (string.IsNullOrWhiteSpace(act.Target))
                    {
                        errors.Add($"{context} action SetStoryVar has empty target key.");
                    }
                    break;
                case DialogueActionType.SetFlag:
                case DialogueActionType.ClearFlag:
                case DialogueActionType.AddFlagCounter:
                case DialogueActionType.AdvanceQuest:
                case DialogueActionType.UnlockStory:
                case DialogueActionType.ClearStoryVar:
                    if (string.IsNullOrWhiteSpace(act.Target))
                    {
                        errors.Add($"{context} action {act.Type} has empty target.");
                    }
                    break;
            }
        }
    }
}
