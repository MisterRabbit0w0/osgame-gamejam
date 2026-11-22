using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI;

public static class DataLoader
{
    public static GameDataRepository LoadGameData()
    {
        var globalDataDir = ProjectSettings.GlobalizePath("res://data");
        if (Directory.Exists(globalDataDir))
        {
            return GameDataRepository.LoadFromDirectory(globalDataDir);
        }

        var localFallback = Path.Combine(AppContext.BaseDirectory, "data");
        if (Directory.Exists(localFallback))
        {
            return GameDataRepository.LoadFromDirectory(localFallback);
        }

        return new GameDataRepository();
    }
}
