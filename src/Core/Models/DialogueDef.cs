using System.Text.Json.Serialization;

namespace Shopkeeper.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DialogueActionType
{
    SetFlag,
    ClearFlag,
    AddFlagCounter,
    GivePlayerItem,
    TakePlayerItem,
    GiveMemorial,
    AdjustCash,
    UnlockCommission,
    AdvanceQuest,
    SetSonPerspective,
    RecordNeighborHelp,
    UnlockStory,
    SetStoryVar,
    ClearStoryVar,
    CompleteEvent,
    StartCommission
}

public sealed class DialogueActionDef
{
    public DialogueActionType Type { get; set; }
    public string Target { get; set; } = "";
    public int Amount { get; set; } = 1;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; set; }
}

public sealed class DialogueBranchDef
{
    public string NextNodeId { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Condition { get; set; }

    public List<string> RequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();
    public Dictionary<string, string> RequiredVars { get; set; } = new(StringComparer.Ordinal);
}

public sealed class DialogueChoiceDef
{
    public string Text { get; set; } = "";
    public string? NextNodeId { get; set; }
    public List<string> RequiredFlags { get; set; } = new();
    public List<string> ForbiddenFlags { get; set; } = new();
    public Dictionary<string, string> RequiredVars { get; set; } = new(StringComparer.Ordinal);
    public List<string> RequiredEvents { get; set; } = new();
    public List<string> ForbiddenEvents { get; set; } = new();
    public List<string> RequiredUnlocked { get; set; } = new();
    public string? RequireItemId { get; set; }
    public ItemCategory? RequireItemCategory { get; set; }
    public int? RequireMinCash { get; set; }
    public List<DialogueActionDef> Actions { get; set; } = new();
}

public sealed class DialogueNodeDef
{
    public string Id { get; set; } = "";
    public string Speaker { get; set; } = "";
    public string PortraitKey { get; set; } = "";
    public string Expression { get; set; } = "neutral";
    public string Text { get; set; } = "";
    public List<DialogueActionDef> OnEnterActions { get; set; } = new();
    public List<DialogueChoiceDef> Choices { get; set; } = new();
    public List<DialogueBranchDef> Branches { get; set; } = new();
    public string? NextNodeId { get; set; }
}

public sealed class DialogueGraphDef
{
    public string Id { get; set; } = "";
    public string EntryNodeId { get; set; } = "start";
    public List<DialogueBranchDef> EntryBranches { get; set; } = new();
    public Dictionary<string, DialogueNodeDef> Nodes { get; set; } = new();
}
