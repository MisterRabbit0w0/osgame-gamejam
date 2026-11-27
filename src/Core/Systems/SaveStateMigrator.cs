using System.Text.Json;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

/// <summary>
/// Version-agnostic state migrator ensuring Version 1 (raw GameState) and Version 2 (SaveSlotFile V2)
/// saves deserialize cleanly and upgrade without losing story progress, unlocked branches, or read-mail tracking.
/// </summary>
public static class SaveStateMigrator
{
    public const string LegacySq3StrictMailId = "mail_sq3_zhou_strict_day15";
    public const string CurrentSq3StrictMailId = "mail_sq3_zhou_strict_day12";

    public static int DetectRawStateVersion(JsonElement stateRoot)
    {
        if (stateRoot.ValueKind != JsonValueKind.Object) return 1;

        foreach (var prop in stateRoot.EnumerateObject())
        {
            if (string.Equals(prop.Name, "ActiveVisitSnapshot", StringComparison.OrdinalIgnoreCase))
            {
                return SaveSlotFile.CurrentVersion;
            }
            if (string.Equals(prop.Name, "Story", StringComparison.OrdinalIgnoreCase) &&
                prop.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var storyProp in prop.Value.EnumerateObject())
                {
                    if (string.Equals(storyProp.Name, "UnlockedIds", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(storyProp.Name, "UnlockedDay", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(storyProp.Name, "FlagSetDay", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(storyProp.Name, "StoryVars", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(storyProp.Name, "EventRecords", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(storyProp.Name, "DeliveredMailDays", StringComparison.OrdinalIgnoreCase))
                    {
                        return SaveSlotFile.CurrentVersion;
                    }
                }
            }
        }
        return 1;
    }

    public static void MigrateBasic(GameState state, int? sourceVersion = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.EnsureNormalized();

        // Migrate renamed SQ3 strict apology letter ID from Day 15 -> Day 12.
        MigrateMailId(state.Story, LegacySq3StrictMailId, CurrentSq3StrictMailId);

        // Backfill SQ3 route variable from legacy flags if absent.
        if (!state.Story.StoryVars.ContainsKey("sq3_route"))
        {
            if (state.Story.HasFlag("sq3_helped_cash"))
            {
                state.Story.StoryVars["sq3_route"] = "cash";
            }
            else if (state.Story.HasFlag("sq3_helped"))
            {
                state.Story.StoryVars["sq3_route"] = "subtle";
            }
            else if (state.Story.HasFlag("sq3_strict"))
            {
                state.Story.StoryVars["sq3_route"] = "strict";
            }
        }

        // Prevent V1/V2 mid-dialogue double reward if saved specifically on sq3_zhou_return :: start
        // (where V1/V2 OnEnterActions had already granted +¥20 & cloth_bundle before moving to repay).
        if (sourceVersion is < 3 &&
            state.Phase == GamePhase.CustomerServe &&
            string.Equals(state.CurrentVisit?.DialogueId, "sq3_zhou_return", StringComparison.Ordinal) &&
            string.Equals(state.ActiveDialogueNodeId, "start", StringComparison.Ordinal) &&
            state.Story.HasFlag("sq3_followup_done"))
        {
            state.ActiveDialogueNodeId = state.Story.HasFlag("sq3_helped_cash") ? "repay" : "repay_subtle";
        }

        // Backfill EventRecords from CompletedVisitDay for V1/V2 saves.
        foreach (var (eventId, completedDay) in state.Story.CompletedVisitDay)
        {
            if (!state.Story.EventRecords.ContainsKey(eventId))
            {
                state.Story.EventRecords[eventId] = new StoryEventRecord
                {
                    EventId = eventId,
                    CompletedDay = completedDay,
                    LastTriggeredDay = completedDay,
                    IsCompleted = true,
                    TriggerCount = 1
                };
            }
        }

        // Sync unlocked commissions into Story.UnlockedIds.
        foreach (var commId in state.UnlockedCommissions)
        {
            state.Story.Unlock(commId, 1);
        }

        // Ensure QueueSlot is populated on loaded TodayQueue items.
        for (int i = 0; i < state.TodayQueue.Count; i++)
        {
            if (state.TodayQueue[i].QueueSlot <= 0)
            {
                state.TodayQueue[i].QueueSlot = i + 1;
            }
        }
    }

    /// <summary>
    /// Upgrades & hydrates Version 1/2 saves cleanly into the centralized StoryProcessor state
    /// using repository definitions without losing any progress, read mails, unlocked branches, or cross-day continuity.
    /// </summary>
    public static void HydrateLegacySave(GameState state, GameDataRepository data, StoryProcessor story)
    {
        MigrateBasic(state);

        // 1. Migrate legacy IDs declared on Mails and ScheduledVisits.
        foreach (var mail in data.Mails.Values)
        {
            foreach (var legacyId in mail.LegacyIds)
            {
                MigrateMailId(state.Story, legacyId, mail.Id);
            }
        }
        foreach (var evt in data.ScheduledVisits)
        {
            foreach (var legacyId in evt.LegacyIds)
            {
                MigrateEventId(state.Story, legacyId, evt.Id);
                foreach (var visit in state.TodayQueue)
                {
                    if (string.Equals(visit.ScheduledEventId, legacyId, StringComparison.Ordinal))
                    {
                        visit.ScheduledEventId = evt.Id;
                    }
                }
                if (state.ActiveVisitSnapshot is not null &&
                    string.Equals(state.ActiveVisitSnapshot.EventId, legacyId, StringComparison.Ordinal))
                {
                    state.ActiveVisitSnapshot.EventId = evt.Id;
                }
            }
        }

        // 2. Backfill EventRecords from CompletedVisitDay with arc/dialogue metadata,
        //    rescue legacy one-shot burns guarded by CompleteOnFlags, and replay OnComplete unlocks.
        var completedPairs = state.Story.CompletedVisitDay
            .OrderBy(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .ToList();

        foreach (var (eventId, completedDay) in completedPairs)
        {
            var evt = data.GetScheduledVisit(eventId);
            var canonicalId = evt?.Id ?? eventId;

            bool completionSatisfied = evt is null ||
                evt.CompleteOnFlags.Count == 0 ||
                evt.CompleteOnFlags.All(f => state.Story.HasFlag(f));

            if (!state.Story.EventRecords.TryGetValue(canonicalId, out var rec))
            {
                rec = new StoryEventRecord
                {
                    EventId = canonicalId,
                    StoryArcId = evt?.StoryArcId,
                    CompletedDay = completionSatisfied ? completedDay : 0,
                    LastTriggeredDay = completedDay,
                    DialogueId = evt?.DialogueId,
                    IsCompleted = completionSatisfied,
                    TriggerCount = 1
                };
                state.Story.EventRecords[canonicalId] = rec;
            }
            else
            {
                rec.StoryArcId ??= evt?.StoryArcId;
                rec.DialogueId ??= evt?.DialogueId;
                if (rec.LastTriggeredDay <= 0) rec.LastTriggeredDay = completedDay;
                if (completionSatisfied)
                {
                    rec.IsCompleted = true;
                    if (rec.CompletedDay <= 0) rec.CompletedDay = completedDay;
                }
                else
                {
                    rec.IsCompleted = false;
                    rec.CompletedDay = 0;
                }
            }

            if (!completionSatisfied)
            {
                state.Story.CompletedVisitDay.Remove(canonicalId);
                continue;
            }

            if (evt?.OnComplete is not null)
            {
                foreach (var unlockId in evt.OnComplete.UnlockIds)
                {
                    var target = data.GetScheduledVisit(unlockId)?.Id ?? data.GetMail(unlockId)?.Id ?? unlockId;
                    state.Story.Unlock(target, completedDay);
                }
            }

            // Backfill FlagSetDay for already-set flags produced by this completed event's dialogues/actions.
            if (evt is not null)
            {
                BackfillEventFlagDays(evt, completedDay, state, data);
            }
        }

        // Also backfill FlagSetDay for an active mid-dialogue visit whose earlier nodes/choices already mutated flags.
        if (state.Phase == GamePhase.CustomerServe &&
            state.CurrentVisit is { Kind: VisitKind.StoryDialogue } activeVisit &&
            !string.IsNullOrWhiteSpace(activeVisit.ScheduledEventId))
        {
            var activeEvt = data.GetScheduledVisit(activeVisit.ScheduledEventId);
            if (activeEvt is not null)
            {
                BackfillEventFlagDays(activeEvt, state.Day, state, data);
            }
        }

        // 3. Reconcile unlocks implied by already-set branch flags in legacy V2 saves (e.g. SQ3 routes).
        bool inSq3IncidentNow = state.Phase == GamePhase.CustomerServe &&
            string.Equals(state.CurrentVisit?.ScheduledEventId, "sq3_thief_incident", StringComparison.Ordinal);

        if (state.Story.HasFlag("sq3_helped"))
        {
            var day = state.Story.GetEventCompletedDay("sq3_thief_incident")
                ?? (inSq3IncidentNow ? state.Day : Math.Min(state.Day, 4));
            state.Story.Unlock("sq3_thief_followup", day);
            state.Story.Unlock("mail_sq3_zhou_helped_day15", day);
        }
        if (state.Story.HasFlag("sq3_strict"))
        {
            var day = state.Story.GetEventCompletedDay("sq3_thief_incident")
                ?? (inSq3IncidentNow ? state.Day : Math.Min(state.Day, 4));
            state.Story.Unlock("mail_sq3_zhou_strict_day12", day);
            state.Story.Unlock("sq3_thief_strict_followup", day);
        }

        // 4. Sync already-unlocked commissions into Story.UnlockedIds.
        foreach (var commId in state.UnlockedCommissions)
        {
            state.Story.Unlock(commId, 1);
        }

        // 5. Backfill DeliveredMailDays for already-read or currently eligible mails.
        foreach (var mailId in state.Story.ReadMailIds)
        {
            var mail = data.GetMail(mailId);
            if (mail is not null && !state.Story.DeliveredMailDays.ContainsKey(mail.Id))
            {
                state.Story.DeliveredMailDays[mail.Id] = story.ResolveInitialMailDeliveryDay(
                    mail,
                    state,
                    data,
                    new HashSet<string>(StringComparer.Ordinal),
                    preferCurrentDayForDynamicLocks: false);
            }
        }
        story.SyncDeliveredMails(state, data, preferCurrentDayForDynamicLocks: false);
    }

    /// <summary>
    /// Removes retired SQ4 collector (Amin) visits from TodayQueue, clears legacy Amin-origin SQ4 completion
    /// and milestone state so Yang Yi's 7-stage arc (especially Day 20 Stage 7) is never blocked, and refreshes
    /// stale CustomerVisit portrait keys (e.g. branch-era "t4_yy") from customer definitions.
    /// Returns true if the active CurrentVisit was retired and removed.
    /// </summary>
    public static bool MigrateRetiredSq4CollectorState(GameState state, GameDataRepository data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);

        static bool IsRetiredCollectorVisit(CustomerVisit visit) =>
            string.Equals(visit.CustomerId, "customer_collector", StringComparison.Ordinal) ||
            string.Equals(visit.RecurringRuleId, "sq4_daily_collector", StringComparison.Ordinal) ||
            string.Equals(visit.SalesCounterFlag, "collector_sales_count", StringComparison.Ordinal);

        bool retiredCurrentVisit = state.CurrentVisit is { } current && IsRetiredCollectorVisit(current);
        for (int i = state.TodayQueue.Count - 1; i >= 0; i--)
        {
            if (!IsRetiredCollectorVisit(state.TodayQueue[i])) continue;
            state.TodayQueue.RemoveAt(i);
            if (i < state.CurrentCustomerIndex)
            {
                state.CurrentCustomerIndex--;
            }
        }
        if (state.CurrentCustomerIndex < 0)
        {
            state.CurrentCustomerIndex = 0;
        }

        // Clear legacy Amin-origin SQ4 completion/milestone/quest stage flags when Yang Yi has not started/completed.
        if (!state.Story.HasFlag("sq4_stage_7") && !state.Story.HasFlag("sq4_stage_1"))
        {
            if (state.Story.GetFlag("sq4_toy_sales") == 0)
            {
                state.Story.Flags.Remove("sq4_completed");
                state.Story.FlagSetDay.Remove("sq4_completed");
                state.Story.Flags.Remove("sq4_milestone_3");
                state.Story.FlagSetDay.Remove("sq4_milestone_3");
                state.Story.Flags.Remove("sq4_milestone_5");
                state.Story.FlagSetDay.Remove("sq4_milestone_5");
                state.Story.QuestStages.Remove("sq4");
            }
        }
        else if (!state.Story.HasFlag("sq4_stage_7") && state.Story.HasFlag("collector_sales_count"))
        {
            // Guard against partially-migrated saves that still carry Amin's sq4_completed flag before Stage 7.
            state.Story.Flags.Remove("sq4_completed");
            state.Story.FlagSetDay.Remove("sq4_completed");
        }

        // Refresh stale visit PortraitKey (e.g. legacy "t4_yy") from canonical customer definitions.
        foreach (var visit in state.TodayQueue)
        {
            if (string.IsNullOrWhiteSpace(visit.CustomerId)) continue;
            var customer = data.GetCustomer(visit.CustomerId);
            if (customer is not null &&
                !string.IsNullOrWhiteSpace(customer.PortraitKey) &&
                !string.Equals(visit.PortraitKey, customer.PortraitKey, StringComparison.Ordinal))
            {
                visit.PortraitKey = customer.PortraitKey;
            }
        }

        return retiredCurrentVisit;
    }

    public static void MigrateMailId(StoryState story, string oldId, string newId)
    {
        if (string.IsNullOrWhiteSpace(oldId) || string.IsNullOrWhiteSpace(newId) ||
            string.Equals(oldId, newId, StringComparison.Ordinal))
        {
            return;
        }

        if (story.ReadMailIds.Remove(oldId))
        {
            story.ReadMailIds.Add(newId);
        }
        if (story.ClaimedMailAttachments.Remove(oldId))
        {
            story.ClaimedMailAttachments.Add(newId);
        }
        if (story.DeliveredMailDays.Remove(oldId, out var deliveredDay))
        {
            story.DeliveredMailDays.TryAdd(newId, deliveredDay);
        }
        if (story.UnlockedIds.Remove(oldId))
        {
            story.UnlockedIds.Add(newId);
        }
        if (story.UnlockedDay.Remove(oldId, out var uDay))
        {
            story.UnlockedDay.TryAdd(newId, uDay);
        }
    }

    public static void MigrateEventId(StoryState story, string oldId, string newId)
    {
        if (string.IsNullOrWhiteSpace(oldId) || string.IsNullOrWhiteSpace(newId) ||
            string.Equals(oldId, newId, StringComparison.Ordinal))
        {
            return;
        }

        if (story.CompletedVisitDay.Remove(oldId, out var day))
        {
            story.CompletedVisitDay.TryAdd(newId, day);
        }
        if (story.EventRecords.Remove(oldId, out var rec))
        {
            rec.EventId = newId;
            story.EventRecords.TryAdd(newId, rec);
        }
        if (story.UnlockedIds.Remove(oldId))
        {
            story.UnlockedIds.Add(newId);
        }
        if (story.UnlockedDay.Remove(oldId, out var uDay))
        {
            story.UnlockedDay.TryAdd(newId, uDay);
        }
    }

    private static void BackfillEventFlagDays(
        ScheduledStoryVisitDef evt,
        int day,
        GameState state,
        GameDataRepository data)
    {
        if (day <= 0) return;

        var candidateFlags = new HashSet<string>(StringComparer.Ordinal);
        void Collect(IEnumerable<DialogueActionDef> actions)
        {
            foreach (var act in actions)
            {
                if (act.Type is DialogueActionType.SetFlag or DialogueActionType.AddFlagCounter &&
                    !string.IsNullOrWhiteSpace(act.Target))
                {
                    candidateFlags.Add(act.Target);
                }
            }
        }

        var dialogueIds = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(evt.DialogueId)) dialogueIds.Add(evt.DialogueId);
        foreach (var route in evt.Routes)
        {
            if (!string.IsNullOrWhiteSpace(route.DialogueId)) dialogueIds.Add(route.DialogueId);
        }

        foreach (var did in dialogueIds)
        {
            if (!data.Dialogues.TryGetValue(did, out var graph)) continue;
            foreach (var node in graph.Nodes.Values)
            {
                Collect(node.OnEnterActions);
                foreach (var ch in node.Choices)
                {
                    Collect(ch.Actions);
                }
            }
        }

        if (evt.OnComplete is not null)
        {
            Collect(evt.OnComplete.Actions);
        }

        foreach (var flag in candidateFlags)
        {
            if (state.Story.HasFlag(flag) && !state.Story.FlagSetDay.ContainsKey(flag))
            {
                state.Story.FlagSetDay[flag] = day;
            }
        }
    }
}
