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
    public StoryTimeTriggerDef? Time { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public List<string> SetFlagsOnComplete { get; set; } = new();
}
