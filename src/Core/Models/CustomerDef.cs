namespace Shopkeeper.Core.Models;

public sealed class CustomerDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public bool IsStoryCharacter { get; set; }
    public string PortraitKey { get; set; } = "";
    public List<ItemCategory> PreferredBuyCategories { get; set; } = new();
    public List<string> SellPoolItemIds { get; set; } = new();
    public List<string> BuyPoolItemIds { get; set; } = new();
    public string DefaultGreeting { get; set; } = "老板，来看看这件东西。";
    public List<string> BuyGreetingTemplates { get; set; } = new();
    public List<string> SellGreetingTemplates { get; set; } = new();
}

public sealed class ScheduledStoryVisitDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public List<string> LegacyIds { get; set; } = new();
    public string CustomerId { get; set; } = "";
    public string DialogueId { get; set; } = "";
    public int Priority { get; set; } = 100;
    public bool Urgent { get; set; }
    public bool AtClosing { get; set; }
    public bool AllowSameCustomerMultipleVisits { get; set; }

    // Legacy & shorthand Trigger 1 (Time Trigger) fields — merged cleanly with Time if both exist.
    public int MinDay { get; set; } = 1;
    public int MaxDay { get; set; } = 20;
    public bool EvenDaysOnly { get; set; }
    public bool OddDaysOnly { get; set; }
    public int? CustomerSlot { get; set; }
    public int? MinCustomerSlot { get; set; }
    public int? MaxCustomerSlot { get; set; }
    public bool Repeatable { get; set; }
    public int CooldownDays { get; set; }
    public StoryTimeTriggerDef? Time { get; set; }

    // Legacy & structured Trigger 2 (Prerequisite Lock) fields — merged cleanly with Lock if both exist.
    public List<string> RequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();
    public List<string> RequiredTodayTopics { get; set; } = new();
    public string? RequireInventoryItemId { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }

    // Cross-day state inheritance, conditional completion, branching routes, and unlock outcomes.
    public List<string> InheritFromEvents { get; set; } = new();
    public List<string> CompleteOnFlags { get; set; } = new();
    public List<StoryDialogueRouteDef> Routes { get; set; } = new();
    public StoryOutcomeDef? OnComplete { get; set; }

    public StoryTimeTriggerDef GetEffectiveTimeTrigger()
    {
        var t = Time;
        int minDay = t?.Day ?? t?.MinDay ?? MinDay;
        int maxDay = t?.Day ?? t?.MaxDay ?? MaxDay;

        return new StoryTimeTriggerDef
        {
            Day = t?.Day,
            MinDay = minDay,
            MaxDay = maxDay,
            EvenDaysOnly = EvenDaysOnly || (t?.EvenDaysOnly ?? false),
            OddDaysOnly = OddDaysOnly || (t?.OddDaysOnly ?? false),
            CustomerSlot = t?.CustomerSlot ?? CustomerSlot,
            MinCustomerSlot = t?.MinCustomerSlot ?? MinCustomerSlot,
            MaxCustomerSlot = t?.MaxCustomerSlot ?? MaxCustomerSlot,
            Repeatable = t?.Repeatable ?? Repeatable,
            CooldownDays = t?.CooldownDays ?? CooldownDays,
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

        merged.ForbiddenFlags.AddRange(ForbiddenFlags);
        merged.RequiredTodayTopics.AddRange(RequiredTodayTopics);
        if (!string.IsNullOrWhiteSpace(RequireInventoryItemId))
        {
            merged.RequireInventoryItems.Add(new ItemStack { ItemId = RequireInventoryItemId, Quantity = 1 });
        }

        return merged;
    }
}
