using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.Systems;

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
    private const string CounterPropsDir = "res://assets/sprites/counter/";
    private const string WordmarksDir = "res://assets/sprites/wordmarks/";
    private const string UiDir = "res://assets/sprites/ui/";

    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static IReadOnlyDictionary<string, string> _itemIconPaths = new Dictionary<string, string>();

    public static void ConfigureItemIcons(GameDataRepository data) =>
        _itemIconPaths = data.Items.Values
            .Where(item => !string.IsNullOrWhiteSpace(item.IconPath))
            .ToDictionary(item => item.Id, item => item.IconPath, StringComparer.Ordinal);

    public static Texture2D? GetBackground(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return LoadTexture($"{BackgroundsDir}{key}.png");
    }

    public static Texture2D? GetCharacterPortrait(string portraitKey)
    {
        if (string.IsNullOrWhiteSpace(portraitKey)) return null;
        return GetCharacterPortraitWithKey(portraitKey, null, null).Texture;
    }

    public static Texture2D? GetCharacterPortrait(
        string portraitKey,
        string? expression,
        string? fallbackPortraitKey = null) =>
        GetCharacterPortraitWithKey(portraitKey, expression, fallbackPortraitKey).Texture;

    public static (Texture2D? Texture, string ResolvedKey) GetCharacterPortraitWithKey(
        string portraitKey,
        string? expression,
        string? fallbackPortraitKey = null)
    {
        var pk = portraitKey?.Trim() ?? string.Empty;
        var fb = fallbackPortraitKey?.Trim() ?? string.Empty;

        foreach (var candidate in DialoguePortraitRules.GetCandidatePortraitKeys(portraitKey, expression, fallbackPortraitKey))
        {
            var texture = LoadCharacterCandidate(candidate, pk, fb);
            if (texture is not null)
            {
                return (texture, candidate);
            }
        }

        foreach (var owner in new[] { pk, fb }.Where(DialoguePortraitRules.IsValidKeyFormat).Distinct())
        {
            var candidate = $"{owner}_neutral";
            var texture = LoadCharacterCandidate(candidate, pk, fb);
            if (texture is not null)
            {
                return (texture, candidate);
            }
        }

        return (null, string.Empty);
    }

    private static Texture2D? LoadCharacterCandidate(string candidate, string portraitKey, string fallbackPortraitKey)
    {
        var texture = LoadTexture($"{CharactersDir}{candidate}.png");
        if (texture is not null)
        {
            return texture;
        }

        if (!string.IsNullOrWhiteSpace(portraitKey))
        {
            texture = LoadTexture($"{CharactersDir}{portraitKey}/{candidate}.png");
            if (texture is not null)
            {
                return texture;
            }
        }

        if (!string.IsNullOrWhiteSpace(fallbackPortraitKey) &&
            !string.Equals(fallbackPortraitKey, portraitKey, StringComparison.OrdinalIgnoreCase))
        {
            texture = LoadTexture($"{CharactersDir}{fallbackPortraitKey}/{candidate}.png");
            if (texture is not null)
            {
                return texture;
            }
        }

        return null;
    }

    public static Texture2D? GetItemIcon(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        return LoadTexture(_itemIconPaths.GetValueOrDefault(itemId, $"{ItemsDir}{itemId}.png"));
    }

    public static Texture2D? GetCounterProp(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return LoadTexture($"{CounterPropsDir}{key}.png");
    }

    public static Texture2D? GetWordmark(string key) => LoadTexture($"{WordmarksDir}{key}.png");

    public static Texture2D? GetUiSprite(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return LoadTexture($"{UiDir}{key}.png", generateMipmaps: true);
    }

    public static Texture2D? LoadTexture(string resPath, bool generateMipmaps = false)
    {
        if (Cache.TryGetValue(resPath, out var cached))
        {
            return cached;
        }

        Texture2D? texture = null;

        // 0. Exported standalone builds: prefer Godot's packed/imported texture resource (.ctex inside .pck).
        if (OS.HasFeature("standalone") && ResourceLoader.Exists(resPath))
        {
            texture = ResourceLoader.Load<Texture2D>(resPath);
        }

        // 1. Direct filesystem PNG load when loose file exists (cleanest for dev & headless CLI, avoids stale/missing .ctex errors).
        if (texture is null)
        {
            var globalPath = ProjectSettings.GlobalizePath(resPath);
            texture = TryLoadImageTextureFromDisk(globalPath, generateMipmaps);
        }

        // 2. Fallback relative to executable base directory.
        if (texture is null && resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
            var localPath = Path.Combine(AppContext.BaseDirectory, rel);
            texture = TryLoadImageTextureFromDisk(localPath, generateMipmaps);
        }

        // 3. Packed/exported build fallback via Godot ResourceLoader.
        if (texture is null && ResourceLoader.Exists(resPath))
        {
            texture = ResourceLoader.Load<Texture2D>(resPath);
        }

        Cache[resPath] = texture;
        return texture;
    }

#if DEBUG
    internal static (int Loaded, int Expected) VerifyAllGameAssets(GameDataRepository data)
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

        foreach (var counterProp in new[] { "counter_props_left", "counter_props_right" })
        {
            expected++;
            if (GetCounterProp(counterProp) is not null) loaded++;
        }

        foreach (var menuArt in new[]
                 {
                     "desk", "book_body",
                     "bookmark_1", "bookmark_2", "bookmark_3",
                     "book_flip_1", "book_flip_2", "book_flip_3"
                 })
        {
            expected++;
            if (LoadTexture($"res://assets/sprites/main_menu_book/{menuArt}.png") is not null) loaded++;
        }

        foreach (var uiSprite in new[] { "commission_alert" })
        {
            expected++;
            if (GetUiSprite(uiSprite) is not null) loaded++;
        }

        return (loaded, expected);
    }
#endif

    private static Texture2D? TryLoadImageTextureFromDisk(string filePath, bool generateMipmaps = false)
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

            if (generateMipmaps && !image.HasMipmaps())
            {
                image.GenerateMipmaps();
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
