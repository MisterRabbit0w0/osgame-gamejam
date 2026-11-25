using Godot;
using System.Collections.Generic;

namespace Shopkeeper.GodotUI;

/// <summary>
/// Tiny fire-and-forget SFX pool on the SFX bus.
/// Assets live in assets/audio/sfx; nothing is preloaded so a missing file is a no-op.
/// </summary>
public static class Sfx
{
    private const string Dir = "res://assets/audio/sfx/";
    private static readonly Dictionary<string, AudioStream> Cache = new();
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
            stream = GD.Load<AudioStream>(Dir + name + ".wav");
            if (stream is null) return;
            Cache[name] = stream;
        }

        var player = Pool[_next++ % Pool.Count];
        player.Stop();
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.Play();
    }
}
