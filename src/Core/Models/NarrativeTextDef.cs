namespace Shopkeeper.Core.Models;

public sealed class EndingsDef
{
    public BankruptcyEndingDef Bankruptcy { get; set; } = new();
    public GoodEndingDef GoodEnding { get; set; } = new();
}

public sealed class BankruptcyEndingDef
{
    public string Title { get; set; } = "";
    public string LeadParagraph { get; set; } = "";
    public List<string> Notes { get; set; } = new();
}

public sealed class GoodEndingDef
{
    public string Title { get; set; } = "";
    public string LeadParagraph { get; set; } = "";
    public List<EndingEpilogueDef> Epilogues { get; set; } = new();
}

public sealed class EndingEpilogueBranchDef
{
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public string Text { get; set; } = "";
}

public sealed class EndingEpilogueDef
{
    public string Id { get; set; } = "";
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public List<EndingEpilogueBranchDef> Branches { get; set; } = new();
    public string Text { get; set; } = "";
    public string? FallbackText { get; set; }
}

public sealed class NarrativeTextsDef
{
    public string DefaultBuyGreetingTemplate { get; set; } = "";
    public string DefaultSellGreetingTemplate { get; set; } = "";
    public List<List<string>> DefaultSellAcceptedLines { get; set; } = new();
    public List<List<string>> DefaultBuyAcceptedLines { get; set; } = new();
    public List<List<string>> DefaultSellDeclinedLines { get; set; } = new();
    public List<List<string>> DefaultBuyDeclinedLines { get; set; } = new();
    public string FallbackPaperHeadlineTemplate { get; set; } = "";
    public string FallbackPaperSubHeadline { get; set; } = "";
    public string FallbackPaperBody { get; set; } = "";

    public List<PerspectiveReflectionDef> SonEveningReflections { get; set; } = new();
}

public sealed class PerspectiveReflectionDef
{
    public int MinPerspective { get; set; }
    public string Text { get; set; } = "";
}
