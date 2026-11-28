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
        GameDataRepository? data = null)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var state = element.Deserialize<GameState>(Options);
        if (state is null)
        {
            return null;
        }

        if (data is not null)
        {
            if (state.WarehouseWidth < 2)
            {
                state.WarehouseWidth = Math.Max(2, data.Config.WarehouseWidth);
            }
            if (state.WarehouseHeight < 2)
            {
                state.WarehouseHeight = Math.Max(2, data.Config.WarehouseHeight);
            }
        }

        state.EnsureNormalized();
        if (data is not null && state.CurrentVisit is not null)
        {
            state.CurrentVisit.Hydrate(data, state.Day);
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
