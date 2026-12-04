using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI;

public static class DataLoader
{
    public static GameDataRepository LoadGameData()
    {
        var repo = new GameDataRepository();
        var loadedDirs = new HashSet<string>(StringComparer.Ordinal);

        // 1. Base game data:
        //    - Exported standalone builds: ALWAYS load packed res://data inside .pck first so partial external
        //      override folders (e.g. a sibling data/ with only one edited dialogue) never shadow the base tables.
        //    - Editor / unpacked dev runs: load filesystem res://data first, falling back to packed or executable-relative data/.
        bool loadedPackedBase = false;
        if (OS.HasFeature("standalone") && DirAccess.DirExistsAbsolute("res://data"))
        {
            ApplyPackedResOverlay(repo, "res://data");
            loadedPackedBase = true;
        }

        if (!loadedPackedBase)
        {
            var globalResData = NormalizePath(ProjectSettings.GlobalizePath("res://data"));
            if (!string.IsNullOrEmpty(globalResData) && Directory.Exists(globalResData))
            {
                repo.ApplyDirectoryOverlay(globalResData);
                loadedDirs.Add(globalResData);
            }
            else if (DirAccess.DirExistsAbsolute("res://data"))
            {
                ApplyPackedResOverlay(repo, "res://data");
            }
            else
            {
                var baseFallback = NormalizePath(Path.Combine(AppContext.BaseDirectory, "data"));
                if (!string.IsNullOrEmpty(baseFallback) && Directory.Exists(baseFallback))
                {
                    repo.ApplyDirectoryOverlay(baseFallback);
                    loadedDirs.Add(baseFallback);
                }
            }
        }

        // 2. External hot-override directories (higher priority than packaged res://data)
        foreach (var candidate in GetExternalOverrideCandidates())
        {
            var normalized = NormalizePath(candidate);
            if (string.IsNullOrEmpty(normalized) || !loadedDirs.Add(normalized) || !Directory.Exists(normalized))
            {
                continue;
            }
            repo.ApplyDirectoryOverlay(normalized);
        }

        repo.EnsureRequiredTablesLoaded("res://data");
        return repo;
    }

    private static IEnumerable<string> GetExternalOverrideCandidates()
    {
        if (!OS.HasFeature("editor"))
        {
            var exePath = OS.GetExecutablePath();
            var exeDir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrWhiteSpace(exeDir))
            {
                yield return Path.Combine(exeDir, "data");

                // On macOS exported .app bundles (.../Shopkeeper.app/Contents/MacOS/Shopkeeper),
                // also support a sibling data/ folder beside the .app bundle.
                var contentsDir = Directory.GetParent(exeDir);
                var appBundleDir = contentsDir?.Parent;
                var bundleParent = appBundleDir?.Parent;
                if (appBundleDir is not null &&
                    appBundleDir.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) &&
                    bundleParent is not null)
                {
                    yield return Path.Combine(bundleParent.FullName, "data");
                }
            }
        }

        var userDataDir = ProjectSettings.GlobalizePath("user://data");
        if (!string.IsNullOrWhiteSpace(userDataDir))
        {
            yield return userDataDir;
        }

        var envOverride = System.Environment.GetEnvironmentVariable("SHOPKEEPER_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envOverride))
        {
            yield return envOverride;
        }
    }

    private static void ApplyPackedResOverlay(GameDataRepository repo, string resDataRoot)
    {
        foreach (var fileName in GameDataRepository.TableFileNames)
        {
            var resPath = $"{resDataRoot}/{fileName}";
            if (Godot.FileAccess.FileExists(resPath))
            {
                repo.ApplyTableFileContent(fileName, Godot.FileAccess.GetFileAsString(resPath));
            }
        }

        var dialoguesResDir = $"{resDataRoot}/dialogues";
        using var dir = DirAccess.Open(dialoguesResDir);
        if (dir is null) return;

        var files = dir.GetFiles().OrderBy(f => f, StringComparer.Ordinal).ToArray();
        foreach (var file in files.Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            repo.ApplyDialogueJson(Godot.FileAccess.GetFileAsString($"{dialoguesResDir}/{file}"));
        }
        foreach (var file in files.Where(f => f.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
        {
            repo.ApplyDialogueMarkdown(
                Godot.FileAccess.GetFileAsString($"{dialoguesResDir}/{file}"),
                Path.GetFileNameWithoutExtension(file));
        }
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return string.Empty;
        }
    }
}
