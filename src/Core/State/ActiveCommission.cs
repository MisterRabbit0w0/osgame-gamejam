namespace Shopkeeper.Core.State;

public sealed class ActiveCommission
{
    public string InstanceId { get; set; } = "";
    public string RecipeId { get; set; } = "";
    public int StartDay { get; set; }
    public int DueDay { get; set; }
    public bool Claimed { get; set; }
    public bool IgnoredDailyLimit { get; set; }

    internal ActiveCommission Copy() => (ActiveCommission)MemberwiseClone();
}
