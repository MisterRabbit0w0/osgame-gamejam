namespace Shopkeeper.Core.State;

public sealed class StoragePlacement
{
    public string Area { get; set; } = "cabinet";
    public int X { get; set; }
    public int Y { get; set; }
    public bool Rotated { get; set; }

    public StoragePlacement Copy() => new()
    {
        Area = Area,
        X = X,
        Y = Y,
        Rotated = Rotated
    };
}
