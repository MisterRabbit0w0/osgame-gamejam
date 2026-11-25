using System.Text.Json;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public static class SaveManager
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize(GameState state) => JsonSerializer.Serialize(state, Options);

    public static GameState? Deserialize(string json, GameDataRepository? data = null)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        return DeserializeElement(doc.RootElement, data);
    }

    public static GameState? DeserializeElement(
        JsonElement element,
        GameDataRepository? data = null,
        int? sourceVersion = null)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        int effectiveVersion = sourceVersion ?? SaveStateMigrator.DetectRawStateVersion(element);
        var state = element.Deserialize<GameState>(Options);
        if (state is null)
        {
            return null;
        }

        if (state.WarehouseWidth < 2)
        {
            state.WarehouseWidth = data is not null
                ? Math.Max(2, data.Config.WarehouseWidth)
                : GameConfig.DefaultWarehouseWidth;
        }
        if (state.WarehouseHeight < 2)
        {
            state.WarehouseHeight = data is not null
                ? Math.Max(2, data.Config.WarehouseHeight)
                : GameConfig.DefaultWarehouseHeight;
        }

        state.WarehouseItems ??= new List<WarehouseItem>();
        state.PendingDeliveryItemIds ??= new List<string>();
        state.MemorialItems ??= new List<MemorialItem>();

        var economy = new EconomySystem();

        // Migrate legacy v1/v2/v3 "MemorialIds": [...] array into the dedicated MemorialItems vault.
        if (TryGetPropertyIgnoreCase(element, "MemorialIds", out var legacyMemElem) &&
            legacyMemElem.ValueKind == JsonValueKind.Array)
        {
            var legacyMemIds = legacyMemElem.Deserialize<List<string>>(Options);
            if (legacyMemIds is not null)
            {
                foreach (var memId in legacyMemIds)
                {
                    if (!string.IsNullOrWhiteSpace(memId))
                    {
                        economy.AddMemorial(state, memId);
                    }
                }
            }
        }

        // Migrate legacy saves that stored Dictionary<string, int> Inventory without WarehouseItems.
        if (!TryGetPropertyIgnoreCase(element, "WarehouseItems", out _) &&
            TryGetPropertyIgnoreCase(element, "Inventory", out var legacyInvElem) &&
            legacyInvElem.ValueKind == JsonValueKind.Object)
        {
            var legacyInv = legacyInvElem.Deserialize<Dictionary<string, int>>(Options);
            if (legacyInv is not null && legacyInv.Count > 0)
            {
                var expanded = new List<(string ItemId, int Area)>();
                foreach (var (itemId, qty) in legacyInv)
                {
                    if (string.IsNullOrWhiteSpace(itemId) || qty <= 0) continue;
                    if (economy.IsMemorialStorageItem(data, itemId))
                    {
                        economy.AddMemorial(state, itemId);
                        continue;
                    }
                    var (w, h) = economy.GetItemFootprint(data, itemId);
                    for (int i = 0; i < qty; i++)
                    {
                        expanded.Add((itemId, w * h));
                    }
                }

                foreach (var entry in expanded
                             .OrderByDescending(e => e.Area)
                             .ThenBy(e => e.ItemId, StringComparer.Ordinal))
                {
                    if (!economy.TryAddItemToWarehouse(state, data, entry.ItemId, out _).Success)
                    {
                        state.PendingDeliveryItemIds.Add(entry.ItemId);
                    }
                }
            }
        }

        SaveStateMigrator.MigrateBasic(state, effectiveVersion);

        if (data is not null)
        {
            economy.NormalizeLoadedState(state, data);
        }

        return state;
    }

    public static void SaveToFile(GameState state, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(path, Serialize(state));
    }

    public static GameState? LoadFromFile(string path, GameDataRepository? data = null)
    {
        if (!File.Exists(path)) return null;
        return Deserialize(File.ReadAllText(path), data);
    }

    internal static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }
}
