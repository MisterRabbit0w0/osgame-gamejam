using System.Text.Json.Serialization;

namespace Shopkeeper.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemCategory
{
    Daily,
    Food,
    Appliance,
    Collectible,
    Material,
    Memorial,
    Misc
}

public sealed class ItemDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public ItemCategory Category { get; set; } = ItemCategory.Daily;
    public int BuyPrice { get; set; }
    public int SellPrice { get; set; }
    public int GridWidth { get; set; } = 1;
    public int GridHeight { get; set; } = 1;

    [JsonIgnore]
    public int StorageWidth
    {
        get => GridWidth;
        set => GridWidth = value;
    }

    [JsonIgnore]
    public int StorageHeight
    {
        get => GridHeight;
        set => GridHeight = value;
    }
    public string Description { get; set; } = "";
    public bool IsMemorial { get; set; }
    public List<string> Tags { get; set; } = new();
    public string IconPath { get; set; } = "";
    public bool StoryTradeOnly { get; set; }

    [JsonIgnore]
    public int CellArea => GridWidth * GridHeight;

    [JsonIgnore]
    public bool IsNonSellableKeepsake =>
        IsMemorial || Category == ItemCategory.Memorial || SellPrice <= 0;

    public static bool IsAllowedGridSize(int width, int height) =>
        (width == 1 || width == 2) && (height == 1 || height == 2);
}

public sealed class ItemStack
{
    public string ItemId { get; set; } = "";
    public int Quantity { get; set; } = 1;
}
