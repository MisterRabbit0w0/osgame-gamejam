using System.Text.RegularExpressions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class PlannedStoryVisit
{
    public ScheduledStoryVisitDef Event { get; init; } = new();
    public CustomerDef Customer { get; init; } = new();
    public string DialogueId { get; init; } = "";
    public int? CustomerSlot { get; init; }
    public bool IsUrgent { get; init; }
    public bool IsLastChance { get; init; }
}

/// <summary>
/// Centralized story processor unifying Trigger 1 (Time Trigger) + Trigger 2 (Prerequisite Lock),
/// customer slot targeting, dialogue actions, mail delivery, commission hooks, milestones, and endings.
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

    public void CompleteStoryVisit(
        CustomerVisit visit,
        GameState state,
        GameDataRepository data)
    {
        if (string.IsNullOrWhiteSpace(visit.ScheduledEventId))
        {
            return;
        }

        var eventId = visit.ScheduledEventId;
        var evt = data.GetScheduledVisit(eventId);

        bool completionSatisfied = evt is null ||
            evt.CompleteOnFlags.Count == 0 ||
            evt.CompleteOnFlags.All(f => state.Story.HasFlag(f));

        state.Story.RecordEventVisit(eventId, state.Day, completionSatisfied);
    }

    public bool IsEventEligible(
        ScheduledStoryVisitDef evt,
        GameState state,
        GameDataRepository data) =>
        EvaluateTimeTrigger(evt.Time, evt.Id, state) && EvaluateLock(evt.Lock, state);

    public List<PlannedStoryVisit> GetEligibleStoryVisits(
        GameState state,
        GameDataRepository data,
        bool atClosing = false)
    {
        if (atClosing)
        {
            return GetEligibleStoryVisitsForSlot(state, data, DayPeriod.Closing, PhaseMoment.Before);
        }

        var businessPeriod = state.Period == DayPeriod.Afternoon
            ? DayPeriod.Afternoon
            : DayPeriod.Forenoon;
        return GetEligibleStoryVisitsForSlot(state, data, businessPeriod, PhaseMoment.During);
    }

    public List<PlannedStoryVisit> GetEligibleStoryVisitsForSlot(
        GameState state,
        GameDataRepository data,
        DayPeriod period,
        PhaseMoment moment)
    {
        bool isBusinessServing = moment == PhaseMoment.During &&
                                 period is DayPeriod.Forenoon or DayPeriod.Afternoon;
        var eligible = new List<PlannedStoryVisit>();
        foreach (var evt in data.ScheduledVisits)
        {
            var resolved = evt.ResolveTiming();
            if (resolved.HasValue)
            {
                if (resolved.Value.Period != period || resolved.Value.Moment != moment)
                {
                    continue;
                }
            }
            else if (!isBusinessServing)
            {
                continue;
            }

            if (state.TodayTriggeredEventIds.Contains(evt.Id)) continue;

            var customer = data.GetCustomer(evt.CustomerId);
            if (customer is null) continue;
            if (isBusinessServing && !evt.AllowSameCustomerMultipleVisits && state.TodayVisitedCustomerIds.Contains(customer.Id))
            {
                continue;
            }

            if (!IsEventEligible(evt, state, data)) continue;
            if (string.IsNullOrWhiteSpace(evt.DialogueId) || !data.Dialogues.ContainsKey(evt.DialogueId)) continue;

            var time = evt.Time;
            var lockDef = evt.Lock;
            bool isLastChance = IsLastChanceToday(time, lockDef, state.Day, data);
            bool isUrgent = IsEventUrgent(evt, time, lockDef, state.Day, data);

            eligible.Add(new PlannedStoryVisit
            {
                Event = evt,
                Customer = customer,
                DialogueId = evt.DialogueId,
                CustomerSlot = time.CustomerSlot,
                IsUrgent = isUrgent,
                IsLastChance = isLastChance
            });
        }

        return eligible;
    }

    public bool IsEventUrgent(
        ScheduledStoryVisitDef evt,
        StoryTimeTriggerDef time,
        StoryPrerequisiteLockDef lockDef,
        int currentDay,
        GameDataRepository data)
    {
        if (evt.Urgent || time.CustomerSlot.HasValue)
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

        int maxDay = Math.Min(time.MaxDay ?? data.Config.TotalDays, data.Config.TotalDays);
        if (maxDay <= currentDay)
        {
            return true;
        }

        for (int futureDay = currentDay + 1; futureDay <= maxDay; futureDay++)
        {
            if (time.EvenDaysOnly && futureDay % 2 != 0) continue;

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

    public List<StoryItemDirectiveDef> GetActiveItemDirectives(GameState state, GameDataRepository data)
    {
        var active = new List<StoryItemDirectiveDef>();
        foreach (var dir in data.StoryRules.ItemDirectives)
        {
            if (string.IsNullOrWhiteSpace(dir.ItemId) || !data.Items.ContainsKey(dir.ItemId))
            {
                continue;
            }
            if (dir.Time is not null && !EvaluateTimeTrigger(dir.Time, null, state))
            {
                continue;
            }
            if (dir.Lock is not null && !EvaluateLock(dir.Lock, state))
            {
                continue;
            }
            active.Add(dir);
        }
        return active;
    }

    public int SyncDeliveredMails(
        GameState state,
        GameDataRepository data,
        List<SessionNotification>? notifications = null)
    {
        // Press & mailbox system is temporarily disabled.
        return 0;
    }

    public bool IsMailAvailable(MailDef mail, GameState state, GameDataRepository data) =>
        false;

    public List<MailDef> GetAvailableMails(GameState state, GameDataRepository data) =>
        new();

    public int GetMailDisplayDay(MailDef mail, GameState state)
    {
        if (state.Story.DeliveredMailDays.TryGetValue(mail.Id, out var deliveredDay) && deliveredDay > 0)
        {
            return deliveredDay;
        }
        return mail.Time.MinDay ?? 1;
    }

    public void OnMailRead(MailDef mail, GameState state)
    {
        state.Story.ReadMailIds.Add(mail.Id);
        if (!state.Story.DeliveredMailDays.ContainsKey(mail.Id))
        {
            state.Story.DeliveredMailDays[mail.Id] = Math.Max(1, state.Day);
        }
    }

    public bool IsCommissionUnlocked(CommissionRecipeDef recipe, GameState state, GameDataRepository data)
    {
        if (!recipe.UnlockedByDefault && !state.Story.IsUnlocked(recipe.Id))
        {
            return false;
        }
        if (recipe.Time is not null && !EvaluateTimeTrigger(recipe.Time, null, state))
        {
            return false;
        }

        return EvaluateLock(recipe.Lock, state);
    }

    public void OnCommissionCompleted(CommissionRecipeDef recipe, GameState state)
    {
        foreach (var flag in recipe.SetFlagsOnComplete)
        {
            if (!string.IsNullOrWhiteSpace(flag))
            {
                state.Story.SetFlag(flag, 1, state.Day);
            }
        }
    }

    public bool EvaluateDialogueBranch(
        DialogueBranchDef branch,
        GameState state,
        GameDataRepository data)
    {
        if (!string.IsNullOrWhiteSpace(branch.Condition) &&
            !EvaluateConditionExpression(branch.Condition, state, data))
        {
            return false;
        }
        return true;
    }

    public void ExecuteActions(
        IEnumerable<DialogueActionDef> actions,
        GameState state,
        GameDataRepository data,
        List<SessionNotification> notifications)
    {
        var actionList = actions as IReadOnlyList<DialogueActionDef> ?? actions.ToList();
        bool hasTakeItem = actionList.Any(a => a.Type == DialogueActionType.TakePlayerItem);
        bool hasGiveItem = actionList.Any(a => a.Type == DialogueActionType.GivePlayerItem);

        foreach (var act in actionList)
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
                        notifications.Add(new SessionNotification(SessionNotificationKind.MemorialAcquired, $"获得留念物「{itemName}」"));
                    }
                    else if (toPending > 0)
                    {
                        notifications.Add(new SessionNotification(SessionNotificationKind.ItemAcquired, $"获得物品「{itemName}」（仓库已满，暂存待收）"));
                    }
                    else if (toCounter > 0)
                    {
                        notifications.Add(new SessionNotification(SessionNotificationKind.ItemAcquired, $"获得物品「{itemName}」（已置于柜台）"));
                    }
                    else
                    {
                        notifications.Add(new SessionNotification(SessionNotificationKind.ItemAcquired, $"获得物品「{itemName}」"));
                    }
                    break;
                }
                case DialogueActionType.TakePlayerItem:
                    if (_economy.RemoveItem(state, act.Target, Math.Max(1, act.Amount)))
                    {
                        notifications.Add(new SessionNotification(SessionNotificationKind.ItemDelivered, $"交付物品「{data.GetItem(act.Target)?.Name ?? act.Target}」"));
                        var drained = _economy.DrainPendingDeliveries(state, data);
                        foreach (var arrived in drained)
                        {
                            notifications.Add(new SessionNotification(SessionNotificationKind.Info, $"暂存物品「{data.GetItem(arrived.ItemId)?.Name ?? arrived.ItemId}」已入库"));
                        }
                    }
                    break;
                case DialogueActionType.GiveMemorial:
                    _economy.AddMemorial(state, act.Target);
                    notifications.Add(new SessionNotification(SessionNotificationKind.MemorialAcquired, $"获得留念物「{data.GetItem(act.Target)?.Name ?? act.Target}」"));
                    break;
                case DialogueActionType.AdjustCash:
                    if (hasTakeItem && !hasGiveItem && act.Amount > 0)
                    {
                        _economy.RecordStorySale(state, act.Amount);
                    }
                    else if (hasGiveItem && !hasTakeItem && act.Amount < 0)
                    {
                        _economy.RecordStoryPurchase(state, -act.Amount);
                    }
                    else
                    {
                        _economy.AdjustCash(state, act.Amount);
                    }
                    notifications.Add(new SessionNotification(
                        SessionNotificationKind.CashAdjusted,
                        act.Amount >= 0 ? $"现金 +¥{act.Amount}" : $"现金 -¥{-act.Amount}"));
                    break;
                case DialogueActionType.UnlockCommission:
                    if (state.Story.Unlock(act.Target))
                    {
                        notifications.Add(new SessionNotification(SessionNotificationKind.Info, $"解锁新委托「{data.GetCommission(act.Target)?.Title ?? act.Target}」"));
                    }
                    break;
                case DialogueActionType.StartCommission:
                {
                    var result = Commissions.StartCommission(state, data, act.Target, ignoreDailyLimits: true);
                    if (!string.IsNullOrWhiteSpace(result.Message))
                    {
                        notifications.Add(new SessionNotification(
                            result.Success ? SessionNotificationKind.CommissionStarted : SessionNotificationKind.Warning,
                            result.Message));
                    }
                    if (result.Success)
                    {
                        _economy.DrainPendingDeliveries(state, data);
                    }
                    break;
                }
                case DialogueActionType.SetSonPerspective:
                    state.Story.SonPerspective = Math.Max(state.Story.SonPerspective, act.Amount);
                    break;
                case DialogueActionType.RecordNeighborHelp:
                    state.Story.NeighborHelpCount += Math.Max(1, act.Amount);
                    break;
            }
        }
    }

    public void EvaluateMilestones(GameState state, GameDataRepository data, List<SessionNotification> notifications)
    {
        // 1. Generic flag-counter milestones (data-driven via StoryRules)
        foreach (var ms in data.StoryRules.FlagCounterMilestones.OrderBy(m => m.Threshold))
        {
            if (string.IsNullOrWhiteSpace(ms.CounterFlag) ||
                string.IsNullOrWhiteSpace(ms.GrantFlag) ||
                state.Story.HasFlag(ms.GrantFlag) ||
                state.Story.GetFlag(ms.CounterFlag) < ms.Threshold)
            {
                continue;
            }

            state.Story.SetFlag(ms.GrantFlag, 1, state.Day);
            if (ms.NeighborHelpBonus > 0)
            {
                state.Story.NeighborHelpCount += ms.NeighborHelpBonus;
            }
            if (!string.IsNullOrWhiteSpace(ms.ToastMessage))
            {
                notifications.Add(new SessionNotification(
                    SessionNotificationKind.Milestone,
                    FormatStoryTemplate(ms.ToastMessage, state)));
            }
        }

        // 2. Protagonist perspective milestones (data-driven via explicit condition expressions)
        foreach (var pm in data.StoryRules.PerspectiveMilestones.OrderBy(p => p.TargetPerspective))
        {
            if (!string.IsNullOrWhiteSpace(pm.Condition) &&
                EvaluateConditionExpression(pm.Condition, state, data))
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
            string? selectedText = ResolveEpilogueText(ep, state);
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

    private string? ResolveEpilogueText(EndingEpilogueDef ep, GameState state)
    {
        if (ep.Branches.Count > 0)
        {
            foreach (var branch in ep.Branches)
            {
                if (EvaluateLock(branch.Lock, state))
                {
                    return branch.Text;
                }
            }
            return ep.FallbackText;
        }

        return EvaluateLock(ep.Lock, state) ? ep.Text : ep.FallbackText;
    }

    public static string FormatStoryTemplate(string template, GameState state)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;

        return Regex.Replace(template, @"\{([a-zA-Z0-9_:.]+)\}", m =>
        {
            var key = m.Groups[1].Value;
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

    public bool EvaluateTimeTrigger(
        StoryTimeTriggerDef time,
        string? ownerEventId,
        GameState state)
    {
        int minDay = time.MinDay ?? 1;
        int maxDay = time.MaxDay ?? int.MaxValue;

        if (state.Day < minDay || state.Day > maxDay) return false;
        if (time.EvenDaysOnly && state.Day % 2 != 0) return false;

        if (!string.IsNullOrWhiteSpace(ownerEventId))
        {
            bool repeatable = time.Repeatable;
            int cooldown = Math.Max(0, time.CooldownDays);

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

        foreach (var (evtId, days) in time.DaysAfterEvent)
        {
            var completedDay = state.Story.GetEventCompletedDay(evtId);
            if (!completedDay.HasValue || state.Day - completedDay.Value != days)
            {
                return false;
            }
        }

        foreach (var (evtId, minDays) in time.MinDaysAfterEvent)
        {
            if (!state.Story.HasCompletedEvent(evtId))
            {
                return false;
            }
            if (minDays <= 0) continue;
            var completedDay = state.Story.GetEventCompletedDay(evtId);
            if (completedDay.HasValue && state.Day - completedDay.Value < minDays)
            {
                return false;
            }
        }

        foreach (var (flag, minDays) in time.MinDaysAfterFlag)
        {
            if (!state.Story.HasFlag(flag))
            {
                return false;
            }
            if (minDays <= 0) continue;
            if (state.Story.FlagSetDay.TryGetValue(flag, out var setDay) &&
                setDay > 0 &&
                state.Day - setDay < minDays)
            {
                return false;
            }
        }

        return true;
    }

    public bool EvaluateLock(
        StoryPrerequisiteLockDef? lockDef,
        GameState state)
    {
        if (lockDef is null) return true;
        foreach (var flag in lockDef.RequiredFlags)
        {
            if (!state.Story.HasFlag(flag)) return false;
        }
        foreach (var flag in lockDef.ForbiddenFlags)
        {
            if (state.Story.HasFlag(flag)) return false;
        }
        foreach (var evtId in lockDef.RequiredCompletedEvents)
        {
            if (!state.Story.HasCompletedEvent(evtId)) return false;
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
        foreach (var commId in lockDef.ForbiddenActiveCommissions)
        {
            if (state.ActiveCommissions.Any(c => !c.Claimed && string.Equals(c.RecipeId, commId, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return true;
    }

    public bool EvaluateConditionExpression(
        string expression,
        GameState state,
        GameDataRepository data) =>
        _conditionEvaluator.Evaluate(expression, state, data);

    public static List<string> ValidateConditionExpression(
        string expression,
        string context,
        ConditionValidationContext validation) =>
        StoryConditionEvaluator.Validate(expression, context, validation);

    private bool EvaluateMailEligibility(MailDef mail, GameState state) =>
        EvaluateTimeTrigger(mail.Time, ownerEventId: null, state) && EvaluateLock(mail.Lock, state);

    private static int? GetMailDeliveredDayIfAvailable(string mailId, GameState state)
    {
        if (state.Story.DeliveredMailDays.TryGetValue(mailId, out var deliveredDay) && deliveredDay > 0)
        {
            return deliveredDay <= state.Day ? deliveredDay : null;
        }
        return null;
    }
}
