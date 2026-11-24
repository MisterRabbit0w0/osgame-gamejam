namespace Shopkeeper.Core.Models;

public sealed class CommissionRecipeDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public string Title { get; set; } = "";
    public string CraftsmanName { get; set; } = "";
    public string Description { get; set; } = "";
    public List<ItemStack> Inputs { get; set; } = new();
    public int Fee { get; set; }
    public int LeadDays { get; set; } = 1;
    public string OutputItemId { get; set; } = "";
    public int OutputQuantity { get; set; } = 1;
    public bool UnlockedByDefault { get; set; } = true;
    public List<string> RequiredFlags { get; set; } = new();
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public List<string> SetFlagsOnComplete { get; set; } = new();
    public List<DialogueActionDef> OnCompleteActions { get; set; } = new();
    public List<string> OnCompleteUnlocks { get; set; } = new();

    public StoryPrerequisiteLockDef GetEffectiveLock()
    {
        var l = Lock;
        var merged = new StoryPrerequisiteLockDef
        {
            RequiresUnlock = !UnlockedByDefault || (l?.RequiresUnlock ?? false),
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
