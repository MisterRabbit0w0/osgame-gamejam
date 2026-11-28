using Godot;

namespace Shopkeeper.GodotUI;

/// <summary>
/// Tiny fire-and-forget SFX pool on the SFX bus.
/// Loads loose WAV files directly from disk when .godot/imported samples are absent,
/// with ResourceLoader fallback for exported builds.
/// </summary>
public static class Sfx
{
    private const string Dir = "res://assets/audio/sfx/";
    private static readonly Dictionary<string, AudioStream?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<AudioStreamPlayer> Pool = new();
    private static Node? _root;
    private static int _next;

    public static void Init(Node root)
    {
        if (_root is not null) return;
        _root = root;
        for (int i = 0; i < 6; i++)
        {
            var player = new AudioStreamPlayer
            {
                Bus = GameSettingsService.SfxBusName,
                VolumeDb = -5f
            };
            root.AddChild(player);
            Pool.Add(player);
        }
    }

    public static void Play(string name, float volumeDb = 0f)
    {
        if (_root is null || Pool.Count == 0) return;
        if (!Cache.TryGetValue(name, out var stream))
        {
            stream = LoadWav($"{Dir}{name}.wav");
            Cache[name] = stream;
        }
        if (stream is null) return;

        var player = Pool[_next++ % Pool.Count];
        player.Stop();
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.Play();
    }

    private static AudioStream? LoadWav(string resPath)
    {
        var globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
        {
            var direct = AudioStreamWav.LoadFromFile(globalPath);
            if (direct is not null) return direct;
        }

        if (resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
            var localPath = Path.Combine(AppContext.BaseDirectory, rel);
            if (File.Exists(localPath))
            {
                var local = AudioStreamWav.LoadFromFile(localPath);
                if (local is not null) return local;
            }
        }

        return ResourceLoader.Exists(resPath) ? ResourceLoader.Load<AudioStream>(resPath) : null;
    }
}
