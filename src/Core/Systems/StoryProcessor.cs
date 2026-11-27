using System.Text.RegularExpressions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class PlannedStoryVisit
{
    public ScheduledStoryVisitDef Event { get; init; } = new();
    public CustomerDef Customer { get; init; } = new();
    public string DialogueId { get; init; } = "";
    public string? EntryNodeId { get; init; }
    public int? CustomerSlot { get; init; }
    public int? MinCustomerSlot { get; init; }
    public int? MaxCustomerSlot { get; init; }
    public bool IsUrgent { get; init; }
    public bool IsLastChance { get; init; }
    public Dictionary<string, string> InheritedVars { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Centralized story processor unifying Trigger 1 (Time Trigger) + Trigger 2 (Prerequisite Lock),
/// explicit unlocks, cross-day state inheritance, customer slot targeting, dialogue actions,
/// mail delivery, commission hooks, milestones, endings, and legacy save hydration.
/// </summary>
public sealed class StoryProcessor
{
    private readonly EconomySystem _economy;
    private readonly StoryConditionEvaluator _conditionEvaluator;
    internal CommissionSystem Commissions { get; }

    public StoryProcessor(EconomySystem economy)
    {
        _economy = economy;
        _conditionEvaluator = new StoryConditionEvaluator(economy, GetMailDeliveredDayIfAvailable);
        Commissions = new CommissionSystem(economy, this);
    }

    public void OnMorningStarted(GameState state, GameDataRepository data, List<string> notifications)
    {
        state.EnsureNormalized();
        SyncDeliveredMails(state, data);
        EvaluateMilestones(state, data, notifications);
    }

    public void OnClosingSettlement(GameState state, GameDataRepository data, List<string> notifications)
    {
        state.EnsureNormalized();
        EvaluateMilestones(state, data, notifications);
    }

    public void OnRecurringTradeCompleted(
        CustomerVisit visit,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        var counterFlag = visit.SalesCounterFlag;
        if (string.IsNullOrWhiteSpace(counterFlag) &&
            visit.Kind == VisitKind.TradeBuyCategoryFromShop &&
            string.Equals(visit.CustomerId, "customer_collector", StringComparison.Ordinal))
        {
            counterFlag = "collector_sales_count";
        }

        if (!string.IsNullOrWhiteSpace(counterFlag))
        {
            state.Story.AddFlag(counterFlag, 1, state.Day);
        }

        EvaluateMilestones(state, data, notifications);
        SyncDeliveredMails(state, data);
    }

    public StoryVisitSnapshot? CaptureVisitSnapshot(CustomerVisit? visit, GameState state)
    {
        if (visit is null || string.IsNullOrWhiteSpace(visit.ScheduledEventId))
        {
            return null;
        }

        return new StoryVisitSnapshot
        {
            EventId = visit.ScheduledEventId,
            FlagsBefore = new Dictionary<string, int>(state.Story.Flags, StringComparer.Ordinal),
            VarsBefore = new Dictionary<string, string>(state.Story.StoryVars, StringComparer.Ordinal)
        };
    }

    public void CompleteStoryVisit(
        CustomerVisit visit,
        StoryVisitSnapshot? snapshot,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        if (string.IsNullOrWhiteSpace(visit.ScheduledEventId))
        {
            EvaluateMilestones(state, data, notifications);
            return;
        }

        var eventId = visit.ScheduledEventId;
        var evt = data.GetScheduledVisit(eventId);
        var canonicalId = evt?.Id ?? eventId;

        bool completionSatisfied = evt is null ||
            evt.CompleteOnFlags.Count == 0 ||
            evt.CompleteOnFlags.All(f => state.Story.HasFlag(f));

        if (!state.Story.EventRecords.TryGetValue(canonicalId, out var record))
        {
            record = new StoryEventRecord
            {
                EventId = canonicalId,
                StoryArcId = evt?.StoryArcId ?? visit.StoryArcId,
                IsCompleted = false,
                TriggerCount = 0
            };
            state.Story.EventRecords[canonicalId] = record;
        }

        record.StoryArcId ??= evt?.StoryArcId ?? visit.StoryArcId;
        record.LastTriggeredDay = state.Day;
        record.CustomerSlot = visit.QueueSlot > 0 ? visit.QueueSlot : state.CurrentCustomerIndex + 1;
        record.DialogueId = visit.DialogueId;
        record.TriggerCount++;

        if (completionSatisfied)
        {
            record.IsCompleted = true;
            record.CompletedDay = state.Day;
            state.Story.CompletedVisitDay[canonicalId] = state.Day;

            if (evt?.OnComplete is not null)
            {
                foreach (var unlockId in evt.OnComplete.UnlockIds)
                {
                    UnlockStoryId(unlockId, state, data, notifications);
                }
                ExecuteActions(evt.OnComplete.Actions, state, data, notifications);
            }
        }
        else if (!record.IsCompleted)
        {
            // Keep IsCompleted = false so CompleteOnFlags-guarded one-shot events are not permanently burned.
            record.IsCompleted = false;
        }

        // Record mutated flags & vars (including evt.OnComplete.Actions) so downstream events inherit them cleanly.
        if (snapshot is not null && string.Equals(snapshot.EventId, eventId, StringComparison.Ordinal))
        {
            foreach (var (k, v) in state.Story.Flags)
            {
                if (!snapshot.FlagsBefore.TryGetValue(k, out var oldVal) || oldVal != v)
                {
                    record.RecordedFlags[k] = v;
                }
            }
            foreach (var (k, v) in state.Story.StoryVars)
            {
                if (!snapshot.VarsBefore.TryGetValue(k, out var oldVal) || !string.Equals(oldVal, v, StringComparison.Ordinal))
                {
                    record.RecordedVars[k] = v;
                }
            }
        }

        SyncDeliveredMails(state, data);
        EvaluateMilestones(state, data, notifications);
    }

    public Dictionary<string, string> BuildInheritedContext(
        ScheduledStoryVisitDef evt,
        GameState state,
        GameDataRepository data)
    {
        var context = new Dictionary<string, string>(StringComparer.Ordinal);

        // 1. Inherit arc-level recorded vars/flags from prior events in the same arc (oldest -> newest).
        if (!string.IsNullOrWhiteSpace(evt.StoryArcId))
        {
            var arcRecords = state.Story.EventRecords.Values
                .Where(r => string.Equals(r.StoryArcId, evt.StoryArcId, StringComparison.Ordinal))
                .OrderBy(r => r.CompletedDay > 0 ? r.CompletedDay : r.LastTriggeredDay)
                .ThenBy(r => r.EventId, StringComparer.Ordinal);
            foreach (var rec in arcRecords)
            {
                MergeRecordIntoContext(rec, context);
            }

            var arcDef = data.StoryRules.Arcs.FirstOrDefault(a =>
                string.Equals(a.Id, evt.StoryArcId, StringComparison.Ordinal));
            if (arcDef is not null)
            {
                foreach (var key in arcDef.InheritedStateKeys)
                {
                    if (state.Story.StoryVars.TryGetValue(key, out var sv))
                    {
                        context[key] = sv;
                    }
                    else if (state.Story.Flags.TryGetValue(key, out var fv))
                    {
                        context[key] = fv.ToString();
                    }
                }
            }
        }

        // 2. Inherit explicitly listed parent events (in declared order).
        foreach (var parentId in evt.InheritFromEvents)
        {
            var resolvedParentId = data.GetScheduledVisit(parentId)?.Id ?? parentId;
            if (state.Story.EventRecords.TryGetValue(resolvedParentId, out var rec))
            {
                MergeRecordIntoContext(rec, context);
                if (rec.CompletedDay > 0)
                {
                    context[$"event.{resolvedParentId}.day"] = rec.CompletedDay.ToString();
                }
            }
            else if (state.Story.CompletedVisitDay.TryGetValue(resolvedParentId, out var day))
            {
                context[$"event.{resolvedParentId}.day"] = day.ToString();
            }
        }

        // 3. Current global story variables take highest precedence.
        foreach (var (k, v) in state.Story.StoryVars)
        {
            context[k] = v;
        }

        return context;
    }

    private static void MergeRecordIntoContext(StoryEventRecord rec, Dictionary<string, string> target)
    {
        foreach (var (k, v) in rec.RecordedFlags)
        {
            target[k] = v.ToString();
        }
        foreach (var (k, v) in rec.RecordedVars)
        {
            target[k] = v;
        }
    }

    public bool IsEventEligible(
        ScheduledStoryVisitDef evt,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        var time = evt.GetEffectiveTimeTrigger();
        var lockDef = evt.GetEffectiveLock();
        var unlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? evt.Id : lockDef.UnlockKey;

        if (!EvaluateTimeTrigger(time, evt.Id, unlockKey, state, data))
        {
            return false;
        }

        var ctx = inheritedVars ?? BuildInheritedContext(evt, state, data);
        return EvaluateLock(lockDef, evt.Id, state, data, ctx);
    }

    public List<PlannedStoryVisit> PlanDailyStoryVisits(GameState state, GameDataRepository data, int quota) =>
        PlanStoryVisitsInternal(
            state,
            data,
            quota,
            existingStoryCount: 0,
            excludedEventIds: null,
            initialUsedCustomerIds: null,
            maxAdditionalVisits: null,
            existingRecurringCount: null);

    public PlannedStoryVisit? PlanClosingVisit(GameState state, GameDataRepository data) =>
        PlanStoryVisitsInternal(state, data, 1, 0, null, null, 1, 0, atClosing: true).FirstOrDefault();

    public List<PlannedStoryVisit> PlanAdditionalStoryVisits(
        GameState state,
        GameDataRepository data,
        int quota,
        int existingStoryCount,
        IReadOnlySet<string> excludedEventIds,
        IReadOnlySet<string> usedCustomerIds,
        int? maxAdditionalVisits = null,
        int? existingRecurringCount = null) =>
        PlanStoryVisitsInternal(
            state,
            data,
            quota,
            existingStoryCount,
            excludedEventIds,
            usedCustomerIds,
            maxAdditionalVisits,
            existingRecurringCount);

    private List<PlannedStoryVisit> PlanStoryVisitsInternal(
        GameState state,
        GameDataRepository data,
        int quota,
        int existingStoryCount,
        IReadOnlySet<string>? excludedEventIds,
        IReadOnlySet<string>? initialUsedCustomerIds,
        int? maxAdditionalVisits,
        int? existingRecurringCount,
        bool atClosing = false)
    {
        if (quota <= 0 || (maxAdditionalVisits.HasValue && maxAdditionalVisits.Value <= 0))
        {
            return new List<PlannedStoryVisit>();
        }

        var maxStoryPerDay = quota <= 5 ? 2 : Math.Min(3, Math.Max(2, quota - 4));
        int activeRecurringCount = existingRecurringCount.HasValue
            ? Math.Max(0, existingRecurringCount.Value)
            : GetActiveRecurringVisits(state, data).Count;
        int reservedForTrade = quota >= 4 ? Math.Min(Math.Max(0, quota - 2), activeRecurringCount + 1) : 0;
        var maxUrgentNonPinned = Math.Max(2, quota - reservedForTrade);

        var eligible = new List<PlannedStoryVisit>();
        foreach (var evt in data.ScheduledVisits)
        {
            if (evt.AtClosing != atClosing) continue;
            if (excludedEventIds is not null && excludedEventIds.Contains(evt.Id)) continue;

            var customer = data.GetCustomer(evt.CustomerId);
            if (customer is null) continue;

            var inherited = BuildInheritedContext(evt, state, data);
            if (!IsEventEligible(evt, state, data, inherited)) continue;

            var (dialogueId, entryNodeId) = ResolveVisitDialogue(evt, state, data, inherited);
            if (string.IsNullOrWhiteSpace(dialogueId) || !data.Dialogues.ContainsKey(dialogueId)) continue;

            var time = evt.GetEffectiveTimeTrigger();
            var lockDef = evt.GetEffectiveLock();
            bool isLastChance = IsLastChanceToday(time, lockDef, state.Day, data);
            bool isUrgent = IsEventUrgent(evt, time, lockDef, state.Day, data);

            eligible.Add(new PlannedStoryVisit
            {
                Event = evt,
                Customer = customer,
                DialogueId = dialogueId,
                EntryNodeId = entryNodeId,
                CustomerSlot = time.CustomerSlot,
                MinCustomerSlot = time.MinCustomerSlot,
                MaxCustomerSlot = time.MaxCustomerSlot,
                IsUrgent = isUrgent,
                IsLastChance = isLastChance,
                InheritedVars = inherited
            });
        }

        var ordered = eligible
            .OrderByDescending(p => p.CustomerSlot.HasValue ? 1 : 0)
            .ThenByDescending(p => p.IsLastChance ? 1 : 0)
            .ThenByDescending(p => p.IsUrgent ? 1 : 0)
            .ThenByDescending(p => p.Event.Priority)
            .ThenBy(p => p.Event.Id, StringComparer.Ordinal)
            .ToList();

        var selected = new List<PlannedStoryVisit>();
        var usedCustomerIds = initialUsedCustomerIds is not null
            ? new HashSet<string>(initialUsedCustomerIds, StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        int storyCount = Math.Max(0, existingStoryCount);

        foreach (var plan in ordered)
        {
            if (storyCount >= quota) break;
            if (maxAdditionalVisits.HasValue && selected.Count >= maxAdditionalVisits.Value) break;

            bool isPinned = plan.CustomerSlot.HasValue;
            if (!plan.IsUrgent && storyCount >= maxStoryPerDay) continue;
            if (plan.IsUrgent && !isPinned && storyCount >= maxUrgentNonPinned) continue;

            if (!plan.Event.AllowSameCustomerMultipleVisits && usedCustomerIds.Contains(plan.Customer.Id))
            {
                continue;
            }

            selected.Add(plan);
            usedCustomerIds.Add(plan.Customer.Id);
            storyCount++;
        }

        return selected;
    }

    public (string DialogueId, string? EntryNodeId) ResolveVisitDialogue(
        ScheduledStoryVisitDef evt,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        var ctx = inheritedVars ?? BuildInheritedContext(evt, state, data);
        foreach (var route in evt.Routes)
        {
            bool condOk = string.IsNullOrWhiteSpace(route.Condition) ||
                          EvaluateConditionExpression(route.Condition, state, data, ctx);
            bool lockOk = route.Lock is null ||
                          EvaluateLock(route.Lock, evt.Id, state, data, ctx);

            var targetDialogueId = string.IsNullOrWhiteSpace(route.DialogueId) ? evt.DialogueId : route.DialogueId;
            if (condOk && lockOk && !string.IsNullOrWhiteSpace(targetDialogueId) && data.Dialogues.ContainsKey(targetDialogueId))
            {
                return (targetDialogueId, route.EntryNodeId);
            }
        }

        return (evt.DialogueId, null);
    }

    public bool IsEventUrgent(
        ScheduledStoryVisitDef evt,
        StoryTimeTriggerDef time,
        StoryPrerequisiteLockDef lockDef,
        int currentDay,
        GameDataRepository data)
    {
        if (evt.Urgent || evt.Priority >= 95 || time.CustomerSlot.HasValue)
        {
            return true;
        }

        return IsLastChanceToday(time, lockDef, currentDay, data);
    }

    public static bool IsLastChanceToday(
        StoryTimeTriggerDef time,
        StoryPrerequisiteLockDef lockDef,
        int currentDay,
        GameDataRepository data)
    {
        if (time.DaysAfterEvent.Count > 0)
        {
            return true;
        }

        int maxDay = Math.Min(time.Day ?? time.MaxDay ?? data.Config.TotalDays, data.Config.TotalDays);
        if (maxDay <= currentDay)
        {
            return true;
        }

        for (int futureDay = currentDay + 1; futureDay <= maxDay; futureDay++)
        {
            if (time.EvenDaysOnly && futureDay % 2 != 0) continue;
            if (time.OddDaysOnly && futureDay % 2 == 0) continue;

            if (lockDef.RequiredTodayTopics.Count > 0)
            {
                if (!data.Papers.TryGetValue(futureDay, out var paper) ||
                    !lockDef.RequiredTodayTopics.All(t => paper.TopicTags.Contains(t, StringComparer.Ordinal)))
                {
                    continue;
                }
            }

            return false;
        }

        return true;
    }

    public static bool IsLastChanceForTodayTopics(
        IReadOnlyList<string> requiredTodayTopics,
        int currentDay,
        int maxDay,
        GameDataRepository data)
    {
        if (requiredTodayTopics.Count == 0) return false;

        int upperBound = Math.Min(maxDay, data.Config.TotalDays);
        for (int futureDay = currentDay + 1; futureDay <= upperBound; futureDay++)
        {
            if (data.Papers.TryGetValue(futureDay, out var paper) &&
                requiredTodayTopics.All(t => paper.TopicTags.Contains(t, StringComparer.Ordinal)))
            {
                return false;
            }
        }
        return true;
    }

    public List<RecurringTradeVisitDef> GetActiveRecurringVisits(GameState state, GameDataRepository data)
    {
        var active = new List<RecurringTradeVisitDef>();
        foreach (var rule in data.StoryRules.RecurringVisits
                     .OrderByDescending(r => r.Priority)
                     .ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(rule.CustomerId) || !data.Customers.ContainsKey(rule.CustomerId))
            {
                continue;
            }
            var unlockKey = string.IsNullOrWhiteSpace(rule.Lock?.UnlockKey) ? rule.Id : rule.Lock!.UnlockKey;
            if (rule.Time is not null && !EvaluateTimeTrigger(rule.Time, null, unlockKey, state, data))
            {
                continue;
            }
            if (rule.Lock is not null && !EvaluateLock(rule.Lock, rule.Id, state, data))
            {
                continue;
            }
            active.Add(rule);
        }
        return active;
    }

    public List<StoryItemDirectiveDef> GetActiveItemDirectives(GameState state, GameDataRepository data)
    {
        var active = new List<StoryItemDirectiveDef>();
        foreach (var dir in data.StoryRules.ItemDirectives)
        {
            if (string.IsNullOrWhiteSpace(dir.ItemId) || !data.Items.ContainsKey(dir.ItemId))
            {
                continue;
            }
            var unlockKey = string.IsNullOrWhiteSpace(dir.Lock?.UnlockKey) ? dir.Id : dir.Lock!.UnlockKey;
            if (dir.Time is not null && !EvaluateTimeTrigger(dir.Time, null, unlockKey, state, data))
            {
                continue;
            }
            if (dir.Lock is not null && !EvaluateLock(dir.Lock, dir.Id, state, data))
            {
                continue;
            }
            active.Add(dir);
        }
        return active;
    }

    public void SyncDeliveredMails(GameState state, GameDataRepository data) =>
        SyncDeliveredMails(state, data, preferCurrentDayForDynamicLocks: true);

    internal void SyncDeliveredMails(GameState state, GameDataRepository data, bool preferCurrentDayForDynamicLocks)
    {
        foreach (var mail in data.Mails.Values)
        {
            if (state.Story.DeliveredMailDays.ContainsKey(mail.Id))
            {
                continue;
            }

            var visiting = new HashSet<string>(StringComparer.Ordinal);
            if (EvaluateMailEligibility(mail, state, data, visiting))
            {
                state.Story.DeliveredMailDays[mail.Id] = ResolveInitialMailDeliveryDay(
                    mail,
                    state,
                    data,
                    visiting,
                    preferCurrentDayForDynamicLocks);
            }
        }
    }

    public bool IsMailAvailable(MailDef mail, GameState state, GameDataRepository data)
    {
        if (state.Story.DeliveredMailDays.TryGetValue(mail.Id, out var deliveredDay) && deliveredDay <= state.Day)
        {
            return true;
        }
        return EvaluateMailEligibility(mail, state, data, new HashSet<string>(StringComparer.Ordinal));
    }

    public List<MailDef> GetAvailableMails(GameState state, GameDataRepository data)
    {
        SyncDeliveredMails(state, data);
        return data.Mails.Values
            .Where(m => IsMailAvailable(m, state, data))
            .OrderByDescending(m => GetMailDisplayDay(m, state))
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
    }

    public int GetMailDisplayDay(MailDef mail, GameState state)
    {
        if (state.Story.DeliveredMailDays.TryGetValue(mail.Id, out var deliveredDay) && deliveredDay > 0)
        {
            return deliveredDay;
        }
        return mail.Time?.Day ?? mail.Time?.MinDay ?? mail.Day;
    }

    public void OnMailRead(MailDef mail, GameState state, GameDataRepository data, List<string> notifications)
    {
        bool firstRead = state.Story.ReadMailIds.Add(mail.Id);
        if (!state.Story.DeliveredMailDays.ContainsKey(mail.Id))
        {
            state.Story.DeliveredMailDays[mail.Id] = ResolveInitialMailDeliveryDay(
                mail,
                state,
                data,
                new HashSet<string>(StringComparer.Ordinal),
                preferCurrentDayForDynamicLocks: true);
        }

        if (firstRead)
        {
            foreach (var unlockId in mail.OnReadUnlocks)
            {
                UnlockStoryId(unlockId, state, data, notifications);
            }
            if (mail.OnReadActions.Count > 0)
            {
                ExecuteActions(mail.OnReadActions, state, data, notifications);
            }
            SyncDeliveredMails(state, data);
            EvaluateMilestones(state, data, notifications);
        }
    }

    public bool IsCommissionUnlocked(CommissionRecipeDef recipe, GameState state, GameDataRepository data)
    {
        var lockDef = recipe.GetEffectiveLock();
        var unlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? recipe.Id : lockDef.UnlockKey;
        if (recipe.Time is not null && !EvaluateTimeTrigger(recipe.Time, null, unlockKey, state, data))
        {
            return false;
        }

        return EvaluateLock(lockDef, recipe.Id, state, data);
    }

    public void OnCommissionCompleted(
        CommissionRecipeDef recipe,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        foreach (var flag in recipe.SetFlagsOnComplete)
        {
            if (!string.IsNullOrWhiteSpace(flag))
            {
                state.Story.SetFlag(flag, 1, state.Day);
            }
        }
        foreach (var unlockId in recipe.OnCompleteUnlocks)
        {
            UnlockStoryId(unlockId, state, data, notifications);
        }
        if (recipe.OnCompleteActions.Count > 0)
        {
            ExecuteActions(recipe.OnCompleteActions, state, data, notifications);
        }
        SyncDeliveredMails(state, data);
        EvaluateMilestones(state, data, notifications);
    }

    public bool EvaluateDialogueBranch(
        DialogueBranchDef branch,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        if (!string.IsNullOrWhiteSpace(branch.Condition) &&
            !EvaluateConditionExpression(branch.Condition, state, data, inheritedVars))
        {
            return false;
        }
        if (branch.RequiredFlags.Any(f => !state.Story.HasFlag(f)))
        {
            return false;
        }
        if (branch.ForbiddenFlags.Any(f => state.Story.HasFlag(f)))
        {
            return false;
        }
        foreach (var (k, expected) in branch.RequiredVars)
        {
            if (!string.Equals(StoryConditionEvaluator.ResolveVar(k, state, inheritedVars), expected, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }

    public bool EvaluateChoiceVisibility(
        DialogueChoiceDef choice,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null)
    {
        if (choice.RequiredFlags.Any(f => !state.Story.HasFlag(f))) return false;
        if (choice.ForbiddenFlags.Any(f => state.Story.HasFlag(f))) return false;

        foreach (var (k, expected) in choice.RequiredVars)
        {
            if (!string.Equals(StoryConditionEvaluator.ResolveVar(k, state, inheritedVars), expected, StringComparison.Ordinal))
            {
                return false;
            }
        }
        foreach (var evtId in choice.RequiredEvents)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            if (!state.Story.HasCompletedEvent(canonical)) return false;
        }
        foreach (var evtId in choice.ForbiddenEvents)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            if (state.Story.HasCompletedEvent(canonical)) return false;
        }
        foreach (var unlockId in choice.RequiredUnlocked)
        {
            if (!StoryConditionEvaluator.IsUnlocked(unlockId, state, data)) return false;
        }

        return true;
    }

    public void ExecuteActions(
        IEnumerable<DialogueActionDef> actions,
        GameState state,
        GameDataRepository data,
        List<string> notifications)
    {
        foreach (var act in actions)
        {
            switch (act.Type)
            {
                case DialogueActionType.SetFlag:
                    state.Story.SetFlag(act.Target, act.Amount == 0 ? 1 : act.Amount, state.Day);
                    break;
                case DialogueActionType.ClearFlag:
                    state.Story.ClearFlag(act.Target);
                    break;
                case DialogueActionType.AddFlagCounter:
                    state.Story.AddFlag(act.Target, act.Amount, state.Day);
                    break;
                case DialogueActionType.GivePlayerItem:
                {
                    int qty = Math.Max(1, act.Amount);
                    int toCounter = 0;
                    int toPending = 0;
                    int toMemorial = 0;
                    for (int k = 0; k < qty; k++)
                    {
                        var loc = _economy.AddItemWithFallback(state, data, act.Target, allowPendingOverflow: true);
                        if (loc == ItemPlacementLocation.Counter) toCounter++;
                        else if (loc == ItemPlacementLocation.PendingDelivery) toPending++;
                        else if (loc == ItemPlacementLocation.MemorialVault) toMemorial++;
                    }
                    var itemName = data.GetItem(act.Target)?.Name ?? act.Target;
                    if (toMemorial > 0)
                    {
                        notifications.Add($"已收入留念库「{itemName}」");
                    }
                    else if (toPending > 0)
                    {
                        notifications.Add($"获得物品「{itemName}」（仓库已满，暂存待收）");
                    }
                    else if (toCounter > 0)
                    {
                        notifications.Add($"获得物品「{itemName}」（已置于柜台）");
                    }
                    else
                    {
                        notifications.Add($"获得物品「{itemName}」");
                    }
                    break;
                }
                case DialogueActionType.TakePlayerItem:
                    if (_economy.RemoveItem(state, act.Target, Math.Max(1, act.Amount)))
                    {
                        notifications.Add($"交付物品「{data.GetItem(act.Target)?.Name ?? act.Target}」");
                        var drained = _economy.DrainPendingDeliveries(state, data);
                        foreach (var arrived in drained)
                        {
                            notifications.Add($"暂存物品「{data.GetItem(arrived.ItemId)?.Name ?? arrived.ItemId}」已入库");
                        }
                    }
                    break;
                case DialogueActionType.GiveMemorial:
                    _economy.AddMemorial(state, act.Target);
                    notifications.Add($"已将留念物「{data.GetItem(act.Target)?.Name ?? act.Target}」收入留念库");
                    break;
                case DialogueActionType.AdjustCash:
                    _economy.AdjustCash(state, act.Amount);
                    notifications.Add(act.Amount >= 0 ? $"现金 +¥{act.Amount}" : $"现金 -¥{-act.Amount}");
                    break;
                case DialogueActionType.UnlockCommission:
                    bool addedComm = state.UnlockedCommissions.Add(act.Target);
                    bool newlyUnlockedComm = state.Story.Unlock(act.Target, state.Day);
                    if (addedComm || newlyUnlockedComm)
                    {
                        notifications.Add($"解锁新委托「{data.GetCommission(act.Target)?.Title ?? act.Target}」");
                    }
                    break;
                case DialogueActionType.UnlockStory:
                    UnlockStoryId(act.Target, state, data, notifications);
                    break;
                case DialogueActionType.StartCommission:
                {
                    var result = Commissions.StartCommission(state, data, act.Target);
                    if (!string.IsNullOrWhiteSpace(result.Message))
                    {
                        notifications.Add(result.Message);
                    }
                    if (result.Success)
                    {
                        _economy.DrainPendingDeliveries(state, data);
                    }
                    break;
                }
                case DialogueActionType.SetStoryVar:
                    if (!string.IsNullOrWhiteSpace(act.Target))
                    {
                        state.Story.SetVar(act.Target, act.Value ?? act.Amount.ToString());
                    }
                    break;
                case DialogueActionType.ClearStoryVar:
                    state.Story.ClearVar(act.Target);
                    break;
                case DialogueActionType.CompleteEvent:
                    if (!string.IsNullOrWhiteSpace(act.Target))
                    {
                        var evtDef = data.GetScheduledVisit(act.Target);
                        var canonical = evtDef?.Id ?? act.Target;
                        state.Story.CompletedVisitDay[canonical] = state.Day;
                        if (!state.Story.EventRecords.TryGetValue(canonical, out var rec))
                        {
                            rec = new StoryEventRecord
                            {
                                EventId = canonical,
                                StoryArcId = evtDef?.StoryArcId,
                                DialogueId = evtDef?.DialogueId
                            };
                            state.Story.EventRecords[canonical] = rec;
                        }
                        rec.StoryArcId ??= evtDef?.StoryArcId;
                        rec.IsCompleted = true;
                        rec.CompletedDay = state.Day;
                        rec.LastTriggeredDay = state.Day;
                        rec.TriggerCount = Math.Max(1, rec.TriggerCount);
                    }
                    break;
                case DialogueActionType.AdvanceQuest:
                    state.Story.QuestStages[act.Target] = Math.Max(
                        state.Story.QuestStages.GetValueOrDefault(act.Target),
                        act.Amount);
                    break;
                case DialogueActionType.SetSonPerspective:
                    state.Story.SonPerspective = Math.Max(state.Story.SonPerspective, act.Amount);
                    break;
                case DialogueActionType.RecordNeighborHelp:
                    state.Story.NeighborHelpCount += Math.Max(1, act.Amount);
                    break;
            }
        }
    }

    public void UnlockStoryId(string id, GameState state, GameDataRepository data, List<string>? notifications = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return;

        var canonicalMail = data.GetMail(id)?.Id;
        var canonicalEvt = data.GetScheduledVisit(id)?.Id;
        var resolvedId = canonicalEvt ?? canonicalMail ?? id;

        bool newlyUnlocked = state.Story.Unlock(resolvedId, state.Day);
        if (data.Commissions.TryGetValue(resolvedId, out var comm))
        {
            if (state.UnlockedCommissions.Add(resolvedId) && newlyUnlocked)
            {
                notifications?.Add($"解锁新委托「{comm.Title}」");
            }
        }
    }

    public void EvaluateMilestones(GameState state, GameDataRepository data, List<string> notifications)
    {
        // 1. Collector / flag milestones
        var salesCount = state.Story.GetFlag("collector_sales_count");
        foreach (var ms in data.NarrativeTexts.CollectorMilestones.OrderBy(m => m.RequiredSales))
        {
            if (salesCount < ms.RequiredSales || string.IsNullOrWhiteSpace(ms.Flag) || state.Story.HasFlag(ms.Flag))
            {
                continue;
            }

            state.Story.SetFlag(ms.Flag, 1, state.Day);
            foreach (var extra in ms.ExtraFlags)
            {
                if (!string.IsNullOrWhiteSpace(extra))
                {
                    state.Story.SetFlag(extra, 1, state.Day);
                }
            }
            if (!string.IsNullOrWhiteSpace(ms.QuestId) && ms.QuestStage > 0)
            {
                state.Story.QuestStages[ms.QuestId] = Math.Max(
                    state.Story.QuestStages.GetValueOrDefault(ms.QuestId),
                    ms.QuestStage);
            }
            if (ms.NeighborHelpBonus > 0)
            {
                state.Story.NeighborHelpCount += ms.NeighborHelpBonus;
            }
            if (!string.IsNullOrWhiteSpace(ms.Notification))
            {
                notifications.Add(FormatStoryTemplate(ms.Notification, state));
            }
        }

        // 2. Protagonist perspective milestones (data-driven via StoryRules)
        foreach (var pm in data.StoryRules.PerspectiveMilestones.OrderBy(p => p.TargetPerspective))
        {
            bool dayMet = pm.MinDay.HasValue && state.Day >= pm.MinDay.Value;
            bool helpMet = pm.MinNeighborHelp.HasValue && state.Story.NeighborHelpCount >= pm.MinNeighborHelp.Value;
            bool lockMet = pm.Lock is not null && !pm.Lock.IsEmpty && EvaluateLock(pm.Lock, null, state, data);

            if (dayMet || helpMet || lockMet)
            {
                state.Story.SonPerspective = Math.Max(state.Story.SonPerspective, pm.TargetPerspective);
            }
        }
    }

    public EndingPresentation BuildEndingPresentation(GameState state, GameDataRepository data)
    {
        if (state.Phase == GamePhase.Bankruptcy)
        {
            var b = data.Endings.Bankruptcy;
            var notes = b.Notes
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => FormatStoryTemplate(n, state))
                .ToList();
            return new EndingPresentation(
                FormatStoryTemplate(b.Title, state),
                FormatStoryTemplate(b.LeadParagraph, state),
                notes);
        }

        var g = data.Endings.GoodEnding;
        var epilogueLines = new List<string>();
        foreach (var ep in g.Epilogues)
        {
            string? selectedText = ResolveEpilogueText(ep, state, data);
            if (!string.IsNullOrWhiteSpace(selectedText))
            {
                epilogueLines.Add(FormatStoryTemplate(selectedText, state));
            }
        }

        return new EndingPresentation(
            FormatStoryTemplate(g.Title, state),
            FormatStoryTemplate(g.LeadParagraph, state),
            epilogueLines);
    }

    private string? ResolveEpilogueText(EndingEpilogueDef ep, GameState state, GameDataRepository data)
    {
        if (ep.Branches.Count > 0)
        {
            foreach (var branch in ep.Branches)
            {
                bool flagOk = string.IsNullOrWhiteSpace(branch.ConditionFlag) || state.Story.HasFlag(branch.ConditionFlag);
                bool lockOk = branch.Lock is null || EvaluateLock(branch.Lock, null, state, data);
                if (flagOk && lockOk)
                {
                    return branch.Text;
                }
            }
            return ep.FallbackText;
        }

        bool condFlagOk = string.IsNullOrWhiteSpace(ep.ConditionFlag) || state.Story.HasFlag(ep.ConditionFlag);
        bool condLockOk = ep.Lock is null || EvaluateLock(ep.Lock, null, state, data);
        return (condFlagOk && condLockOk) ? ep.Text : ep.FallbackText;
    }

    public static string FormatStoryTemplate(string template, GameState state)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;

        return Regex.Replace(template, @"\{([a-zA-Z0-9_:.]+)\}", m =>
        {
            var key = m.Groups[1].Value;
            if (key.StartsWith("var:", StringComparison.Ordinal))
            {
                var varName = key[4..];
                return state.Story.GetVar(varName) ?? "";
            }
            return key switch
            {
                "day" => state.Day.ToString(),
                "cash" => state.Cash < 0 ? $"-¥{-state.Cash}" : $"¥{state.Cash}",
                "total_trades" => state.LedgerHistory.Sum(l => l.TradesCompleted).ToString(),
                "memorial_count" => state.MemorialItems.Count.ToString(),
                "neighbor_help_count" => state.Story.NeighborHelpCount.ToString(),
                "son_perspective" => state.Story.SonPerspective.ToString(),
                _ => state.Story.GetFlag(key).ToString()
            };
        });
    }

    /// <summary>
    /// Upgrades & hydrates Version 1/2 saves cleanly into the centralized StoryProcessor state
    /// without losing any progress, read mails, unlocked branches, or cross-day continuity.
    /// </summary>
    public void HydrateLegacySave(GameState state, GameDataRepository data) =>
        SaveStateMigrator.HydrateLegacySave(state, data, this);

    public bool EvaluateTimeTrigger(
        StoryTimeTriggerDef time,
        string? ownerEventId,
        string? unlockKey,
        GameState state,
        GameDataRepository data) =>
        EvaluateTimeTriggerInternal(time, ownerEventId, unlockKey, state, data, visitingMails: null);

    private bool EvaluateTimeTriggerInternal(
        StoryTimeTriggerDef time,
        string? ownerEventId,
        string? unlockKey,
        GameState state,
        GameDataRepository data,
        HashSet<string>? visitingMails)
    {
        int minDay = time.Day ?? time.MinDay ?? 1;
        int maxDay = time.Day ?? time.MaxDay ?? int.MaxValue;

        if (state.Day < minDay || state.Day > maxDay) return false;
        if (time.EvenDaysOnly && state.Day % 2 != 0) return false;
        if (time.OddDaysOnly && state.Day % 2 == 0) return false;

        if (!string.IsNullOrWhiteSpace(ownerEventId))
        {
            bool repeatable = time.Repeatable ?? false;
            int cooldown = Math.Max(0, time.CooldownDays ?? 0);

            if (state.Story.HasCompletedEvent(ownerEventId))
            {
                if (!repeatable)
                {
                    return false;
                }
                var lastDay = state.Story.GetEventLastTriggeredDay(ownerEventId);
                if (lastDay.HasValue && state.Day - lastDay.Value < cooldown)
                {
                    return false;
                }
            }
            else if (state.Story.EventRecords.TryGetValue(ownerEventId, out var rec) && !rec.IsCompleted)
            {
                int retryCooldown = Math.Max(1, cooldown);
                if (rec.LastTriggeredDay > 0 && state.Day - rec.LastTriggeredDay < retryCooldown)
                {
                    return false;
                }
            }
        }

        var effectiveUnlockKey = string.IsNullOrWhiteSpace(unlockKey) ? ownerEventId : unlockKey;
        if (time.MinDaysAfterUnlock is > 0 && !string.IsNullOrWhiteSpace(effectiveUnlockKey))
        {
            if (!StoryConditionEvaluator.IsUnlocked(effectiveUnlockKey, state, data))
            {
                return false;
            }
            if (TryGetUnlockedDay(effectiveUnlockKey, state, data, out var unlockedDay) &&
                unlockedDay > 0 &&
                state.Day - unlockedDay < time.MinDaysAfterUnlock.Value)
            {
                return false;
            }
        }

        foreach (var (evtId, days) in time.DaysAfterEvent)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            var completedDay = state.Story.GetEventCompletedDay(canonical);
            if (!completedDay.HasValue || state.Day - completedDay.Value != days)
            {
                return false;
            }
        }

        foreach (var (evtId, minDays) in time.MinDaysAfterEvent)
        {
            if (minDays <= 0) continue;
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            if (!state.Story.HasCompletedEvent(canonical))
            {
                return false;
            }
            var completedDay = state.Story.GetEventCompletedDay(canonical);
            if (completedDay.HasValue && state.Day - completedDay.Value < minDays)
            {
                return false;
            }
        }

        foreach (var (flag, minDays) in time.MinDaysAfterFlag)
        {
            if (minDays <= 0) continue;
            if (!state.Story.HasFlag(flag))
            {
                return false;
            }
            var baseFlag = ExtractBaseFlagName(flag) ?? flag;
            if (state.Story.FlagSetDay.TryGetValue(baseFlag, out var setDay) &&
                setDay > 0 &&
                state.Day - setDay < minDays)
            {
                return false;
            }
        }

        foreach (var (mailId, minDays) in time.MinDaysAfterMailDelivered)
        {
            if (minDays <= 0) continue;
            var deliveredDay = GetMailDeliveredDayIfAvailable(mailId, state, data, visitingMails);
            if (!deliveredDay.HasValue || state.Day - deliveredDay.Value < minDays)
            {
                return false;
            }
        }

        return true;
    }

    public bool EvaluateLock(
        StoryPrerequisiteLockDef lockDef,
        string? defaultUnlockKey,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null) =>
        EvaluateLockInternal(lockDef, defaultUnlockKey, state, data, inheritedVars, visitingMails: null);

    private bool EvaluateLockInternal(
        StoryPrerequisiteLockDef lockDef,
        string? defaultUnlockKey,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars,
        HashSet<string>? visitingMails)
    {
        if (lockDef.NeedsUnlock)
        {
            var unlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? defaultUnlockKey : lockDef.UnlockKey;
            if (string.IsNullOrWhiteSpace(unlockKey) || !StoryConditionEvaluator.IsUnlocked(unlockKey, state, data))
            {
                return false;
            }
        }

        foreach (var flag in lockDef.RequiredFlags)
        {
            if (!state.Story.HasFlag(flag)) return false;
        }
        if (lockDef.AnyRequiredFlags.Count > 0 && !lockDef.AnyRequiredFlags.Any(f => state.Story.HasFlag(f)))
        {
            return false;
        }
        foreach (var flag in lockDef.ForbiddenFlags)
        {
            if (state.Story.HasFlag(flag)) return false;
        }

        foreach (var (key, expected) in lockDef.RequiredVars)
        {
            if (!string.Equals(StoryConditionEvaluator.ResolveVar(key, state, inheritedVars), expected, StringComparison.Ordinal))
            {
                return false;
            }
        }
        foreach (var (key, forbidden) in lockDef.ForbiddenVars)
        {
            if (string.Equals(StoryConditionEvaluator.ResolveVar(key, state, inheritedVars), forbidden, StringComparison.Ordinal))
            {
                return false;
            }
        }

        foreach (var evtId in lockDef.RequiredCompletedEvents)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            if (!state.Story.HasCompletedEvent(canonical)) return false;
        }
        if (lockDef.AnyRequiredCompletedEvents.Count > 0 &&
            !lockDef.AnyRequiredCompletedEvents.Any(e => state.Story.HasCompletedEvent(data.GetScheduledVisit(e)?.Id ?? e)))
        {
            return false;
        }
        foreach (var evtId in lockDef.ForbiddenCompletedEvents)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            if (state.Story.HasCompletedEvent(canonical)) return false;
        }

        foreach (var mailId in lockDef.RequiredReadMails)
        {
            var canonical = data.GetMail(mailId)?.Id ?? mailId;
            if (!state.Story.ReadMailIds.Contains(canonical)) return false;
        }
        foreach (var mailId in lockDef.RequiredDeliveredMails)
        {
            if (!GetMailDeliveredDayIfAvailable(mailId, state, data, visitingMails).HasValue) return false;
        }

        foreach (var (questId, minStage) in lockDef.RequiredQuestStages)
        {
            if (state.Story.QuestStages.GetValueOrDefault(questId) < minStage) return false;
        }

        foreach (var topic in lockDef.RequiredTodayTopics)
        {
            if (!state.Story.TodayTopics.Contains(topic)) return false;
        }

        foreach (var stack in lockDef.RequireInventoryItems)
        {
            if (string.IsNullOrWhiteSpace(stack.ItemId)) continue;
            if (_economy.GetItemCount(state, stack.ItemId) < Math.Max(1, stack.Quantity))
            {
                return false;
            }
        }
        foreach (var stack in lockDef.ForbidInventoryItems)
        {
            if (string.IsNullOrWhiteSpace(stack.ItemId)) continue;
            if (_economy.GetItemCount(state, stack.ItemId) >= Math.Max(1, stack.Quantity))
            {
                return false;
            }
        }

        foreach (var memId in lockDef.RequiredMemorialIds)
        {
            if (!_economy.HasMemorial(state, memId)) return false;
        }

        foreach (var commId in lockDef.ForbiddenActiveCommissions)
        {
            if (state.ActiveCommissions.Any(c => !c.Claimed && string.Equals(c.RecipeId, commId, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        if (lockDef.MinCash.HasValue && state.Cash < lockDef.MinCash.Value) return false;
        if (lockDef.MaxCash.HasValue && state.Cash > lockDef.MaxCash.Value) return false;
        if (lockDef.MinSonPerspective.HasValue && state.Story.SonPerspective < lockDef.MinSonPerspective.Value) return false;
        if (lockDef.MinNeighborHelp.HasValue && state.Story.NeighborHelpCount < lockDef.MinNeighborHelp.Value) return false;

        if (!string.IsNullOrWhiteSpace(lockDef.Condition) &&
            !_conditionEvaluator.Evaluate(lockDef.Condition, state, data, inheritedVars, visitingMails))
        {
            return false;
        }

        return true;
    }

    public bool EvaluateConditionExpression(
        string expression,
        GameState state,
        GameDataRepository data,
        IReadOnlyDictionary<string, string>? inheritedVars = null) =>
        _conditionEvaluator.Evaluate(expression, state, data, inheritedVars, visitingMails: null);

    public static List<string> ValidateConditionExpression(
        string expression,
        string context,
        ConditionValidationContext validation) =>
        StoryConditionEvaluator.Validate(expression, context, validation);

    private bool EvaluateMailEligibility(
        MailDef mail,
        GameState state,
        GameDataRepository data,
        HashSet<string>? visitingMails)
    {
        visitingMails ??= new HashSet<string>(StringComparer.Ordinal);
        if (!visitingMails.Add(mail.Id))
        {
            return false;
        }

        try
        {
            var time = mail.GetEffectiveTimeTrigger();
            var lockDef = mail.GetEffectiveLock();
            var unlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? mail.Id : lockDef.UnlockKey;

            if (!EvaluateTimeTriggerInternal(time, ownerEventId: null, unlockKey: unlockKey, state, data, visitingMails))
            {
                return false;
            }

            return EvaluateLockInternal(lockDef, mail.Id, state, data, inheritedVars: null, visitingMails);
        }
        finally
        {
            visitingMails.Remove(mail.Id);
        }
    }

    internal int ResolveInitialMailDeliveryDay(
        MailDef mail,
        GameState state,
        GameDataRepository data,
        HashSet<string>? visitingMails,
        bool preferCurrentDayForDynamicLocks)
    {
        var time = mail.GetEffectiveTimeTrigger();
        var lockDef = mail.GetEffectiveLock();

        if (preferCurrentDayForDynamicLocks && HasNonTimestampedDynamicLock(lockDef))
        {
            return Math.Max(1, state.Day);
        }

        int earliest = Math.Max(1, time.Day ?? time.MinDay ?? mail.Day);

        foreach (var (flag, minDays) in time.MinDaysAfterFlag)
        {
            if (state.Story.FlagSetDay.TryGetValue(flag, out var setDay) && setDay > 0)
            {
                earliest = Math.Max(earliest, setDay + Math.Max(0, minDays));
            }
        }
        foreach (var flagExpr in lockDef.RequiredFlags)
        {
            var baseFlag = ExtractBaseFlagName(flagExpr);
            if (!string.IsNullOrWhiteSpace(baseFlag) &&
                state.Story.FlagSetDay.TryGetValue(baseFlag, out var setDay) &&
                setDay > 0)
            {
                earliest = Math.Max(earliest, setDay);
            }
        }

        foreach (var (evtId, minDays) in time.MinDaysAfterEvent.Concat(time.DaysAfterEvent))
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            var completedDay = state.Story.GetEventCompletedDay(canonical);
            if (completedDay.HasValue)
            {
                earliest = Math.Max(earliest, completedDay.Value + Math.Max(0, minDays));
            }
        }
        foreach (var evtId in lockDef.RequiredCompletedEvents)
        {
            var canonical = data.GetScheduledVisit(evtId)?.Id ?? evtId;
            var completedDay = state.Story.GetEventCompletedDay(canonical);
            if (completedDay.HasValue)
            {
                earliest = Math.Max(earliest, completedDay.Value);
            }
        }

        if (lockDef.NeedsUnlock || time.MinDaysAfterUnlock is > 0)
        {
            var unlockKey = string.IsNullOrWhiteSpace(lockDef.UnlockKey) ? mail.Id : lockDef.UnlockKey;
            if (TryGetUnlockedDay(unlockKey, state, data, out var uDay) && uDay > 0)
            {
                earliest = Math.Max(earliest, uDay + Math.Max(0, time.MinDaysAfterUnlock ?? 0));
            }
        }

        foreach (var (reqMailId, minDays) in time.MinDaysAfterMailDelivered)
        {
            var delDay = GetMailDeliveredDayIfAvailable(reqMailId, state, data, visitingMails);
            if (delDay.HasValue)
            {
                earliest = Math.Max(earliest, delDay.Value + Math.Max(0, minDays));
            }
        }
        foreach (var reqMailId in lockDef.RequiredDeliveredMails)
        {
            var delDay = GetMailDeliveredDayIfAvailable(reqMailId, state, data, visitingMails);
            if (delDay.HasValue)
            {
                earliest = Math.Max(earliest, delDay.Value);
            }
        }

        if (time.EvenDaysOnly && earliest % 2 != 0) earliest++;
        if (time.OddDaysOnly && earliest % 2 == 0) earliest++;

        return Math.Clamp(earliest, 1, Math.Max(1, state.Day));
    }

    private static bool HasNonTimestampedDynamicLock(StoryPrerequisiteLockDef lockDef) =>
        lockDef.AnyRequiredFlags.Count > 0 ||
        lockDef.ForbiddenFlags.Count > 0 ||
        lockDef.RequiredVars.Count > 0 ||
        lockDef.ForbiddenVars.Count > 0 ||
        lockDef.AnyRequiredCompletedEvents.Count > 0 ||
        lockDef.ForbiddenCompletedEvents.Count > 0 ||
        lockDef.RequiredReadMails.Count > 0 ||
        lockDef.RequiredQuestStages.Count > 0 ||
        lockDef.RequiredTodayTopics.Count > 0 ||
        lockDef.RequireInventoryItems.Count > 0 ||
        lockDef.ForbidInventoryItems.Count > 0 ||
        lockDef.RequiredMemorialIds.Count > 0 ||
        lockDef.ForbiddenActiveCommissions.Count > 0 ||
        lockDef.MinCash.HasValue ||
        lockDef.MaxCash.HasValue ||
        lockDef.MinSonPerspective.HasValue ||
        lockDef.MinNeighborHelp.HasValue ||
        !string.IsNullOrWhiteSpace(lockDef.Condition);

    private static string? ExtractBaseFlagName(string flagExpr)
    {
        if (string.IsNullOrWhiteSpace(flagExpr)) return null;
        var raw = flagExpr.Trim();
        if (raw.StartsWith('!')) return null;
        return StoryState.TrySplitComparison(raw, out var name, out _, out _) ? name : raw;
    }

    private int? GetMailDeliveredDayIfAvailable(
        string mailId,
        GameState state,
        GameDataRepository data,
        HashSet<string>? visitingMails)
    {
        var mail = data.GetMail(mailId);
        var canonical = mail?.Id ?? mailId;
        if (state.Story.DeliveredMailDays.TryGetValue(canonical, out var deliveredDay) && deliveredDay > 0)
        {
            return deliveredDay <= state.Day ? deliveredDay : null;
        }
        if (mail is not null)
        {
            visitingMails ??= new HashSet<string>(StringComparer.Ordinal);
            if (visitingMails.Contains(mail.Id))
            {
                return null;
            }
            if (EvaluateMailEligibility(mail, state, data, visitingMails))
            {
                var resolved = ResolveInitialMailDeliveryDay(
                    mail,
                    state,
                    data,
                    visitingMails,
                    preferCurrentDayForDynamicLocks: true);
                state.Story.DeliveredMailDays[mail.Id] = resolved;
                return resolved <= state.Day ? resolved : null;
            }
        }
        return null;
    }

    private static bool TryGetUnlockedDay(string id, GameState state, GameDataRepository data, out int unlockedDay)
    {
        var canonical = data.GetScheduledVisit(id)?.Id ?? data.GetMail(id)?.Id ?? id;
        if (state.Story.UnlockedDay.TryGetValue(canonical, out unlockedDay) && unlockedDay > 0)
        {
            return true;
        }
        if (state.Story.UnlockedDay.TryGetValue(id, out unlockedDay) && unlockedDay > 0)
        {
            return true;
        }
        unlockedDay = 0;
        return false;
    }
}
