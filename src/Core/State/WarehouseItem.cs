namespace Shopkeeper.Core.State;

public sealed class WarehouseItem
{
    public string InstanceId { get; set; } = "";
    public string ItemId { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    public int AcquiredDay { get; set; }
    public bool AcquiredFromCommission { get; set; }
    public bool AcquiredFromOrdinaryPurchase { get; set; }

    internal WarehouseItem Copy() => (WarehouseItem)MemberwiseClone();

    public bool OccupiesCell(int cellX, int cellY) =>
        cellX >= X && cellX < X + Width &&
        cellY >= Y && cellY < Y + Height;
}

public sealed class CounterItem
{
    public string InstanceId { get; set; } = "";
    public string ItemId { get; set; } = "";
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    public int AcquiredDay { get; set; }
    public bool AcquiredFromCommission { get; set; }
    public bool AcquiredFromOrdinaryPurchase { get; set; }

    internal CounterItem Copy() => (CounterItem)MemberwiseClone();
}
