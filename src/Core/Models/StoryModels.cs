using System.Text.Json.Serialization;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Models;

/// <summary>
/// Trigger 1 (Time Trigger): controls when a story beat, mail, commission, or recurring visit may activate.
/// Supports absolute day windows, parity, customer slot targeting ("Day N, Customer #K"), cooldowns,
/// and cross-day relative delays after flags, events, unlocks, or mail deliveries.
/// </summary>
public sealed class StoryTimeTriggerDef
{
    public int? Day { get; set; }
    public int? MinDay { get; set; }
    public int? MaxDay { get; set; }
    public bool EvenDaysOnly { get; set; }
    public bool OddDaysOnly { get; set; }

    /// <summary>
    /// 1-based target slot in the daily customer queue (1 = first customer, 2 = second, -1 = last customer).
    /// </summary>
    public int? CustomerSlot { get; set; }

    /// <summary>
    /// Optional inclusive 1-based slot window when not pinned to an exact slot.
    /// </summary>
    public int? MinCustomerSlot { get; set; }
    public int? MaxCustomerSlot { get; set; }

    public bool? Repeatable { get; set; }
    public int? CooldownDays { get; set; }

    /// <summary>
    /// Minimum days elapsed since this item's unlock key was unlocked.
    /// </summary>
    public int? MinDaysAfterUnlock { get; set; }

    /// <summary>
    /// Relative day delays after specified story events completed (eventId -> minDays).
    /// </summary>
    public Dictionary<string, int> MinDaysAfterEvent { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Exact number of days since a story event completed (0 = the same day).
    /// </summary>
    public Dictionary<string, int> DaysAfterEvent { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Relative day delays after specified flags were set (flag -> minDays).
    /// </summary>
    public Dictionary<string, int> MinDaysAfterFlag { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Relative day delays after specified mails were delivered (mailId -> minDays).
    /// </summary>
    public Dictionary<string, int> MinDaysAfterMailDelivered { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Trigger 2 (Prerequisite Lock): controls unlock state, flags, inherited branch variables,
/// completed events, mails, quest stages, newspaper topics, inventory, memorials, and resources.
/// </summary>
public sealed class StoryPrerequisiteLockDef
{
    public bool RequiresUnlock { get; set; }
    public string? UnlockKey { get; set; }

    [JsonIgnore]
    public bool NeedsUnlock => RequiresUnlock || !string.IsNullOrWhiteSpace(UnlockKey);

    public List<string> RequiredFlags { get; set; } = new();
    public List<string> AnyRequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();

    public Dictionary<string, string> RequiredVars { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> ForbiddenVars { get; set; } = new(StringComparer.Ordinal);

    public List<string> RequiredCompletedEvents { get; set; } = new();
    public List<string> AnyRequiredCompletedEvents { get; set; } = new();
    public List<string> ForbiddenCompletedEvents { get; set; } = new();

    public List<string> RequiredReadMails { get; set; } = new();
    public List<string> RequiredDeliveredMails { get; set; } = new();
    public Dictionary<string, int> RequiredQuestStages { get; set; } = new(StringComparer.Ordinal);
    public List<string> RequiredTodayTopics { get; set; } = new();

    public List<ItemStack> RequireInventoryItems { get; set; } = new();
    public List<ItemStack> ForbidInventoryItems { get; set; } = new();
    public List<string> RequiredMemorialIds { get; set; } = new();
    public List<string> ForbiddenActiveCommissions { get; set; } = new();

    public int? MinCash { get; set; }
    public int? MaxCash { get; set; }
    public int? MinSonPerspective { get; set; }
    public int? MinNeighborHelp { get; set; }

    /// <summary>
    /// Optional concise condition expression (e.g. "sq3_candy_gift & !sq3_candy_sale").
    /// </summary>
    public string? Condition { get; set; }

    public bool IsEmpty =>
        !RequiresUnlock &&
        string.IsNullOrWhiteSpace(UnlockKey) &&
        RequiredFlags.Count == 0 &&
        AnyRequiredFlags.Count == 0 &&
        ForbiddenFlags.Count == 0 &&
        RequiredVars.Count == 0 &&
        ForbiddenVars.Count == 0 &&
        RequiredCompletedEvents.Count == 0 &&
        AnyRequiredCompletedEvents.Count == 0 &&
        ForbiddenCompletedEvents.Count == 0 &&
        RequiredReadMails.Count == 0 &&
        RequiredDeliveredMails.Count == 0 &&
        RequiredQuestStages.Count == 0 &&
        RequiredTodayTopics.Count == 0 &&
        RequireInventoryItems.Count == 0 &&
        ForbidInventoryItems.Count == 0 &&
        RequiredMemorialIds.Count == 0 &&
        ForbiddenActiveCommissions.Count == 0 &&
        !MinCash.HasValue &&
        !MaxCash.HasValue &&
        !MinSonPerspective.HasValue &&
        !MinNeighborHelp.HasValue &&
        string.IsNullOrWhiteSpace(Condition);
}

/// <summary>
/// Conditional dialogue dispatch route on a scheduled story event, enabling one event definition
/// to route to different dialogues or entry nodes based on inherited prerequisite state.
/// </summary>
public sealed class StoryDialogueRouteDef
{
    public string DialogueId { get; set; } = "";
    public string? EntryNodeId { get; set; }
    public string? Condition { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
}

/// <summary>
/// Outcome effects applied automatically when a scheduled story event completes.
/// </summary>
public sealed class StoryOutcomeDef
{
    public List<string> UnlockIds { get; set; } = new();
    public List<DialogueActionDef> Actions { get; set; } = new();
}

/// <summary>
/// Metadata registry entry for a main or side story arc.
/// </summary>
public sealed class StoryArcDef
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> InheritedStateKeys { get; set; } = new();
}

/// <summary>
/// Data-driven recurring trade customer rule (e.g. SideQuest 4 daily collector).
/// </summary>
public sealed class RecurringTradeVisitDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public string CustomerId { get; set; } = "";
    public VisitKind Kind { get; set; } = VisitKind.TradeBuyCategoryFromShop;
    public ItemCategory? RequestCategory { get; set; }
    public string? RequestItemId { get; set; }
    public string? OfferItemId { get; set; }
    public int Priority { get; set; } = 50;
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public string? SalesCounterFlag { get; set; }
}

/// <summary>
/// Data-driven quest item sourcing & protection rule used by CustomerScheduler via StoryProcessor.
/// Replaces hardcoded quest item pity/boost logic so new sidequests stay purely data-driven.
/// </summary>
public sealed class StoryItemDirectiveDef
{
    public string Id { get; set; } = "";
    public string? StoryArcId { get; set; }
    public string ItemId { get; set; } = "";
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public int? BoostMinDay { get; set; }
    public int? BoostMaxDay { get; set; }
    public double BoostChance { get; set; }
    public List<int> PityDays { get; set; } = new();
    public bool ProtectFromOrdinaryBuyers { get; set; }
}

/// <summary>
/// Data-driven protagonist perspective milestone rule.
/// </summary>
public sealed class PerspectiveMilestoneDef
{
    public int TargetPerspective { get; set; }
    public int? MinDay { get; set; }
    public int? MinNeighborHelp { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
}

/// <summary>
/// Centralized story rules loaded from data/story_rules.json (with built-in safe defaults).
/// </summary>
public sealed class StoryRulesDef
{
    public List<StoryArcDef> Arcs { get; set; } = CreateDefaultArcs();
    public List<RecurringTradeVisitDef> RecurringVisits { get; set; } = CreateDefaultRecurringVisits();
    public List<StoryItemDirectiveDef> ItemDirectives { get; set; } = CreateDefaultItemDirectives();
    public List<PerspectiveMilestoneDef> PerspectiveMilestones { get; set; } = CreateDefaultPerspectiveMilestones();

    public static List<StoryArcDef> CreateDefaultArcs() => new()
    {
        new() { Id = "main", Title = "主线 · 守望传承", Description = "二十天代父看店，从只看账面利润到理解老街邻里互助。", InheritedStateKeys = new() { "main_opening_stance", "main_opening_done", "main_midgame_done", "main_day20_done" } },
        new() { Id = "sq1", Title = "支线一 · 隔日登门的老人", Description = "周老伯逢双数日来铺子喝茶闲谈，离世后儿子送来怀表与青花小杯留念。", InheritedStateKeys = new() { "sq1_oldman_visits", "sq1_visit_1", "sq1_visit_2", "sq1_visit_3", "sq1_visit_4", "sq1_visit_5", "sq1_completed" } },
        new() { Id = "sq2", Title = "支线二 · 酗酒倾诉的邻居", Description = "帮机械厂老李修好红灯收音机，让他每晚听评书戒掉晚酒。", InheritedStateKeys = new() { "sq2_met", "crafted_working_radio", "sq2_got_radio", "sq2_epilogue_seen" } },
        new() { Id = "sq3", Title = "支线三 · 余思敏的棒棒糖", Description = "余思敏来小铺买棒棒糖，后来把写到小铺的作文送给阿林。", InheritedStateKeys = new() { "sq3_simin_met", "sq3_snacks_open", "sq3_snacks_declined", "sq3_candy_gift", "sq3_candy_sale", "sq3_simin_ended", "sq3_essay_received" } },
        new() { Id = "sq4", Title = "支线四 · 守望情感的画师", Description = "小镇画师杨易来铺子收集木头玩具，从画布聊到人情，与阿林成为彼此倾听的朋友。", InheritedStateKeys = new() { "sq4_toy_sales", "sq4_day3_traded", "sq4_stage_1", "sq4_stage_2", "sq4_stage_3", "sq4_stage_4", "sq4_stage_5", "sq4_stage_6", "sq4_stage_7", "sq4_milestone_3", "sq4_milestone_5", "sq4_completed" } },
        new() { Id = "sq5", Title = "支线五 · 爱看报的镇民", Description = "老陈常拿《青山镇报》来柜台边聊镇外的新变化。", InheritedStateKeys = new() { "sq5_chats", "sq5_chat_1", "sq5_chat_2", "sq5_chat_3", "sq5_chat_4", "sq5_chat_5" } }
    };

    public static List<RecurringTradeVisitDef> CreateDefaultRecurringVisits() => new();

    public static List<StoryItemDirectiveDef> CreateDefaultItemDirectives() => new()
    {
        new()
        {
            Id = "sq2_broken_radio_supply",
            StoryArcId = "sq2",
            ItemId = "broken_radio",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq2_got_radio" },
                ForbidInventoryItems = new()
                {
                    new() { ItemId = "broken_radio", Quantity = 1 },
                    new() { ItemId = "working_radio", Quantity = 1 }
                },
                ForbiddenActiveCommissions = new() { "comm_fix_radio" }
            },
            BoostMinDay = 2,
            BoostMaxDay = 12,
            BoostChance = 0.40,
            PityDays = new() { 4, 7, 10, 14 },
            ProtectFromOrdinaryBuyers = true
        },
        new()
        {
            Id = "sq2_radio_parts_supply",
            StoryArcId = "sq2",
            ItemId = "radio_parts",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq2_got_radio" },
                RequireInventoryItems = new()
                {
                    new() { ItemId = "broken_radio", Quantity = 1 }
                },
                ForbidInventoryItems = new()
                {
                    new() { ItemId = "radio_parts", Quantity = 1 },
                    new() { ItemId = "working_radio", Quantity = 1 }
                },
                ForbiddenActiveCommissions = new() { "comm_fix_radio" }
            },
            BoostMinDay = 3,
            BoostMaxDay = 14,
            BoostChance = 0.45,
            PityDays = new() { 6, 9, 12, 15 },
            ProtectFromOrdinaryBuyers = true
        },
        new()
        {
            Id = "sq2_protect_broken_radio",
            StoryArcId = "sq2",
            ItemId = "broken_radio",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq2_got_radio" }
            },
            ProtectFromOrdinaryBuyers = true
        },
        new()
        {
            Id = "sq2_protect_radio_parts",
            StoryArcId = "sq2",
            ItemId = "radio_parts",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq2_got_radio" }
            },
            ProtectFromOrdinaryBuyers = true
        },
        new()
        {
            Id = "sq4_wooden_toy_supply",
            StoryArcId = "sq4",
            ItemId = "wooden_toy",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq4_stage_5" },
                ForbidInventoryItems = new()
                {
                    new() { ItemId = "wooden_toy", Quantity = 1 }
                }
            },
            BoostMinDay = 2,
            BoostMaxDay = 15,
            BoostChance = 0.55,
            PityDays = new() { 3, 6, 9, 12 },
            ProtectFromOrdinaryBuyers = true
        },
        new()
        {
            Id = "sq4_protect_wooden_toy",
            StoryArcId = "sq4",
            ItemId = "wooden_toy",
            Lock = new StoryPrerequisiteLockDef
            {
                ForbiddenFlags = new() { "sq4_stage_5" }
            },
            ProtectFromOrdinaryBuyers = true
        }
    };

    public static List<PerspectiveMilestoneDef> CreateDefaultPerspectiveMilestones() => new()
    {
        new() { TargetPerspective = 1, MinDay = 7, MinNeighborHelp = 1 },
        new() { TargetPerspective = 2, MinDay = 14, MinNeighborHelp = 3 }
    };
}
