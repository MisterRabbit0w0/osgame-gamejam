using System.Text.Json;
using Shopkeeper.Core.Models;

namespace Shopkeeper.Core.Systems;

public static class SettingsManager
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize(GameSettings settings) =>
        JsonSerializer.Serialize(settings.Clone().Normalize(), Options);

    public static GameSettings Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return GameSettings.CreateDefault();
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<GameSettings>(json, Options);
            return (parsed ?? GameSettings.CreateDefault()).Normalize();
        }
        catch (JsonException)
        {
            return GameSettings.CreateDefault();
        }
    }

    public static void SaveToFile(GameSettings settings, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(path, Serialize(settings));
    }

    public static GameSettings LoadFromFile(string path)
    {
        if (!File.Exists(path))
        {
            return GameSettings.CreateDefault();
        }

        try
        {
            return Deserialize(File.ReadAllText(path));
        }
        catch (IOException)
        {
            return GameSettings.CreateDefault();
        }
        catch (UnauthorizedAccessException)
        {
            return GameSettings.CreateDefault();
        }
    }
}
