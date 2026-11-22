using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI;

/// <summary>
/// Safe runtime texture loader with caching and graceful null fallback.
/// Loads PNGs directly via Image.LoadFromFile when Godot .import metadata is absent
/// (e.g. headless CLI runs), while supporting ResourceLoader when imported/exported.
/// </summary>
public static class AssetCatalog
{
    private const string BackgroundsDir = "res://assets/sprites/backgrounds/";
    private const string CharactersDir = "res://assets/sprites/characters/";
    private const string ItemsDir = "res://assets/sprites/items/";

    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Texture2D? GetBackground(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return LoadTexture($"{BackgroundsDir}{key}.png");
    }

    public static Texture2D? GetCharacterPortrait(string portraitKey)
    {
        if (string.IsNullOrWhiteSpace(portraitKey)) return null;
        return LoadTexture($"{CharactersDir}{portraitKey}.png");
    }

    public static Texture2D? GetItemIcon(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        return LoadTexture($"{ItemsDir}{itemId}.png");
    }

    public static Texture2D? LoadTexture(string resPath)
    {
        if (Cache.TryGetValue(resPath, out var cached))
        {
            return cached;
        }

        Texture2D? texture = null;

        // 1. Prefer ResourceLoader only when Godot import metadata exists (exported / editor-imported builds).
        if (Godot.FileAccess.FileExists(resPath + ".import") && ResourceLoader.Exists(resPath))
        {
            texture = ResourceLoader.Load<Texture2D>(resPath);
        }

        // 2. Direct filesystem PNG load via Image.LoadFromFile (works immediately in headless/CLI runs).
        if (texture is null)
        {
            var globalPath = ProjectSettings.GlobalizePath(resPath);
            texture = TryLoadImageTextureFromDisk(globalPath);
        }

        // 3. Fallback relative to executable base directory.
        if (texture is null && resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
            var localPath = Path.Combine(AppContext.BaseDirectory, rel);
            texture = TryLoadImageTextureFromDisk(localPath);
        }

        Cache[resPath] = texture;
        return texture;
    }

    public static (int Loaded, int Expected) VerifyAllGameAssets(GameDataRepository data)
    {
        int loaded = 0;
        int expected = 0;

        foreach (var bg in new[] { "shop_bg", "title_bg" })
        {
            expected++;
            if (GetBackground(bg) is not null) loaded++;
        }

        var portraitKeys = data.Customers.Values
            .Select(c => c.PortraitKey)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var key in portraitKeys)
        {
            expected++;
            if (GetCharacterPortrait(key) is not null) loaded++;
        }

        foreach (var itemId in data.Items.Keys)
        {
            expected++;
            if (GetItemIcon(itemId) is not null) loaded++;
        }

        return (loaded, expected);
    }

    private static Texture2D? TryLoadImageTextureFromDisk(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        try
        {
            var image = Image.LoadFromFile(filePath);
            if (image is null || image.IsEmpty())
            {
                return null;
            }

            return ImageTexture.CreateFromImage(image);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[AssetCatalog] Failed to load texture '{filePath}': {ex.Message}");
            return null;
        }
    }
}
