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
    public string Description { get; set; } = "";
    public bool IsMemorial { get; set; }
    public List<string> Tags { get; set; } = new();
    public string IconPath { get; set; } = "";
}

public sealed class ItemStack
{
    public string ItemId { get; set; } = "";
    public int Quantity { get; set; } = 1;
}
