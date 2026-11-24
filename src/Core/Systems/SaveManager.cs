using System.Text.Json;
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

    public static GameState? Deserialize(string json)
    {
        int detectedVersion = 1;
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                detectedVersion = SaveStateMigrator.DetectRawStateVersion(doc.RootElement);
            }
        }

        var state = JsonSerializer.Deserialize<GameState>(json, Options);
        if (state is not null)
        {
            SaveStateMigrator.MigrateBasic(state, detectedVersion);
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

    public static GameState? LoadFromFile(string path)
    {
        if (!File.Exists(path)) return null;
        return Deserialize(File.ReadAllText(path));
    }
}
