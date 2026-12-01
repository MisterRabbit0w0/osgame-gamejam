namespace Shopkeeper.Core.State;

public sealed class MemorialItem
{
    public string InstanceId { get; set; } = "";
    public string ItemId { get; set; } = "";
    public int AcquiredDay { get; set; } = 1;

    internal MemorialItem Copy() => (MemorialItem)MemberwiseClone();
}
