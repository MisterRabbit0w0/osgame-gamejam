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
    public StoryTimeTriggerDef Time { get; set; } = new();
    public StoryPrerequisiteLockDef Lock { get; set; } = new();
    public string Sender { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? AttachedItemId { get; set; }
    public int AttachedQuantity { get; set; } = 1;
}
