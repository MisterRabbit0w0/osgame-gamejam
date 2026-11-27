namespace Shopkeeper.Core.Models;

public sealed class DailyPaperDef
{
    public int Day { get; set; }
    public string Headline { get; set; } = "";
    public string SubHeadline { get; set; } = "";
    public string Body { get; set; } = "";
    public List<string> TopicTags { get; set; } = new();
}

public sealed class MailDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public List<string> LegacyIds { get; set; } = new();
    public int Day { get; set; }
    public List<string> RequiredFlags { get; set; } = new();
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public string Sender { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? AttachedItemId { get; set; }
    public int AttachedQuantity { get; set; } = 1;
    public List<DialogueActionDef> OnReadActions { get; set; } = new();
    public List<string> OnReadUnlocks { get; set; } = new();

    public StoryTimeTriggerDef GetEffectiveTimeTrigger(int defaultMaxDay = int.MaxValue)
    {
        var t = Time;
        int minDay = t?.Day ?? t?.MinDay ?? Day;
        int maxDay = t?.Day ?? t?.MaxDay ?? defaultMaxDay;

        return new StoryTimeTriggerDef
        {
            Day = t?.Day,
            MinDay = minDay,
            MaxDay = maxDay,
            EvenDaysOnly = t?.EvenDaysOnly ?? false,
            OddDaysOnly = t?.OddDaysOnly ?? false,
            MinDaysAfterUnlock = t?.MinDaysAfterUnlock,
            MinDaysAfterEvent = t is not null
                ? new Dictionary<string, int>(t.MinDaysAfterEvent, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal),
            DaysAfterEvent = t is not null
                ? new Dictionary<string, int>(t.DaysAfterEvent, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal),
            MinDaysAfterFlag = t is not null
                ? new Dictionary<string, int>(t.MinDaysAfterFlag, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal),
            MinDaysAfterMailDelivered = t is not null
                ? new Dictionary<string, int>(t.MinDaysAfterMailDelivered, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal)
        };
    }

    public StoryPrerequisiteLockDef GetEffectiveLock()
    {
        var l = Lock;
        var merged = new StoryPrerequisiteLockDef
        {
            RequiresUnlock = l?.RequiresUnlock ?? false,
            UnlockKey = l?.UnlockKey,
            Condition = l?.Condition,
            MinCash = l?.MinCash,
            MaxCash = l?.MaxCash,
            MinSonPerspective = l?.MinSonPerspective,
            MinNeighborHelp = l?.MinNeighborHelp
        };

        merged.RequiredFlags.AddRange(RequiredFlags);
        if (l is not null)
        {
            merged.RequiredFlags.AddRange(l.RequiredFlags);
            merged.AnyRequiredFlags.AddRange(l.AnyRequiredFlags);
            merged.ForbiddenFlags.AddRange(l.ForbiddenFlags);
            foreach (var (k, v) in l.RequiredVars) merged.RequiredVars[k] = v;
            foreach (var (k, v) in l.ForbiddenVars) merged.ForbiddenVars[k] = v;
            merged.RequiredCompletedEvents.AddRange(l.RequiredCompletedEvents);
            merged.AnyRequiredCompletedEvents.AddRange(l.AnyRequiredCompletedEvents);
            merged.ForbiddenCompletedEvents.AddRange(l.ForbiddenCompletedEvents);
            merged.RequiredReadMails.AddRange(l.RequiredReadMails);
            merged.RequiredDeliveredMails.AddRange(l.RequiredDeliveredMails);
            foreach (var (k, v) in l.RequiredQuestStages) merged.RequiredQuestStages[k] = v;
            merged.RequiredTodayTopics.AddRange(l.RequiredTodayTopics);
            merged.RequireInventoryItems.AddRange(l.RequireInventoryItems);
            merged.ForbidInventoryItems.AddRange(l.ForbidInventoryItems);
            merged.RequiredMemorialIds.AddRange(l.RequiredMemorialIds);
            merged.ForbiddenActiveCommissions.AddRange(l.ForbiddenActiveCommissions);
        }

        return merged;
    }
}
