using Godot;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI;

public enum BgmMood
{
    None,
    Day,
    Night,
    QuietNight
}

/// <summary>
/// Seamless looping BGM + day/night shop ambience controller on the BGM audio bus.
/// Supports smooth crossfades between daytime small-town warmth and lamp-lit evening calm.
/// </summary>
public static class BgmPlayer
{
    private const string Dir = "res://assets/audio/bgm/";
    private const float BgmBaseDb = -9.5f;
    private const float BgmQuietDb = -16.0f;
    private const float AmbienceBaseDb = -13.5f;
    private const float AmbienceQuietDb = -18.5f;
    private const float SilentDb = -52.0f;

    private static Node? _root;
    private static AudioStreamPlayer? _bgmA;
    private static AudioStreamPlayer? _bgmB;
    private static AudioStreamPlayer? _ambA;
    private static AudioStreamPlayer? _ambB;
    private static bool _useSlotA = true;
    private static BgmMood _currentMood = BgmMood.None;
    private static Tween? _fadeTween;
    private static readonly Dictionary<string, AudioStreamWav?> Cache = new(StringComparer.OrdinalIgnoreCase);

#if DEBUG
    internal static BgmMood CurrentMood => _currentMood;

    internal static (int Loaded, int Expected, List<string> Missing) VerifyAllBgmAssets()
    {
        var names = new[] { "bgm_day", "bgm_night", "ambience_day", "ambience_night" };
        int loaded = 0;
        var missing = new List<string>();
        foreach (var n in names)
        {
            var stream = GetOrLoadLoop(n);
            if (stream is not null && stream.GetLength() > 1.0)
            {
                loaded++;
            }
            else
            {
                missing.Add(n);
            }
        }
        return (loaded, names.Length, missing);
    }
#endif

    public static void Init(Node root)
    {
        if (_root is not null && GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        Shutdown();
        _root = root;

        _bgmA = CreateLoopPlayer(root, "BgmSlotA");
        _bgmB = CreateLoopPlayer(root, "BgmSlotB");
        _ambA = CreateLoopPlayer(root, "AmbienceSlotA");
        _ambB = CreateLoopPlayer(root, "AmbienceSlotB");

        _ = GetOrLoadLoop("bgm_day");
        _ = GetOrLoadLoop("bgm_night");
        _ = GetOrLoadLoop("ambience_day");
        _ = GetOrLoadLoop("ambience_night");
    }

    public static void Shutdown()
    {
        _fadeTween?.Kill();
        _fadeTween = null;

        StopAndClear(ref _bgmA);
        StopAndClear(ref _bgmB);
        StopAndClear(ref _ambA);
        StopAndClear(ref _ambB);

        foreach (var stream in Cache.Values)
        {
            stream?.Dispose();
        }
        Cache.Clear();
        _currentMood = BgmMood.None;
        _useSlotA = true;
        _root = null;
    }

    public static void SyncScene(GamePhase phase, DayPeriod period)
    {
        var target = ResolveMood(phase, period);
        SetMood(target);
    }

    public static BgmMood ResolveMood(GamePhase phase, DayPeriod period) => phase switch
    {
        GamePhase.Bankruptcy => BgmMood.QuietNight,
        GamePhase.GoodEnding => BgmMood.Night,
        GamePhase.ClosingSettlement or GamePhase.AfterHours => BgmMood.Night,
        _ => period is DayPeriod.Closing or DayPeriod.Night ? BgmMood.Night : BgmMood.Day
    };

    public static void SetMood(BgmMood mood)
    {
        if (mood == _currentMood || mood == BgmMood.None)
        {
            return;
        }

        if (_root is null || !GodotObject.IsInstanceValid(_root) ||
            _bgmA is null || _bgmB is null || _ambA is null || _ambB is null)
        {
            _currentMood = mood;
            return;
        }

        string bgmKey = mood == BgmMood.Day ? "bgm_day" : "bgm_night";
        string ambKey = mood == BgmMood.Day ? "ambience_day" : "ambience_night";
        float targetBgmDb = mood == BgmMood.QuietNight ? BgmQuietDb : BgmBaseDb;
        float targetAmbDb = mood == BgmMood.QuietNight ? AmbienceQuietDb : AmbienceBaseDb;

        var bgmStream = GetOrLoadLoop(bgmKey);
        var ambStream = GetOrLoadLoop(ambKey);

        bool firstStart = _currentMood == BgmMood.None;
        _currentMood = mood;

        var inBgm = _useSlotA ? _bgmA : _bgmB;
        var outBgm = _useSlotA ? _bgmB : _bgmA;
        var inAmb = _useSlotA ? _ambA : _ambB;
        var outAmb = _useSlotA ? _ambB : _ambA;
        _useSlotA = !_useSlotA;

        _fadeTween?.Kill();
        _fadeTween = _root.CreateTween();
        _fadeTween.SetParallel(true);
        float duration = firstStart ? 0.8f : 1.35f;

        if (bgmStream is not null)
        {
            inBgm.Stream = bgmStream;
            inBgm.VolumeDb = SilentDb;
            inBgm.Play();
            _fadeTween.TweenProperty(inBgm, "volume_db", targetBgmDb, duration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.Out);
        }

        if (ambStream is not null)
        {
            inAmb.Stream = ambStream;
            inAmb.VolumeDb = SilentDb;
            inAmb.Play();
            _fadeTween.TweenProperty(inAmb, "volume_db", targetAmbDb, duration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.Out);
        }

        if (outBgm.Playing)
        {
            var captured = outBgm;
            _fadeTween.TweenProperty(captured, "volume_db", SilentDb, duration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.In);
            _fadeTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(captured) && captured.VolumeDb <= SilentDb + 1f)
                {
                    captured.Stop();
                }
            }));
        }

        if (outAmb.Playing)
        {
            var captured = outAmb;
            _fadeTween.TweenProperty(captured, "volume_db", SilentDb, duration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.In);
            _fadeTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(captured) && captured.VolumeDb <= SilentDb + 1f)
                {
                    captured.Stop();
                }
            }));
        }
    }

    private static AudioStreamPlayer CreateLoopPlayer(Node root, string name)
    {
        var player = new AudioStreamPlayer
        {
            Name = name,
            Bus = GameSettingsService.BgmBusName,
            VolumeDb = SilentDb
        };
        root.AddChild(player);
        return player;
    }

    private static void StopAndClear(ref AudioStreamPlayer? player)
    {
        if (player is not null && GodotObject.IsInstanceValid(player))
        {
            player.Stop();
            player.Stream = null;
        }
        player = null;
    }

    private static AudioStreamWav? GetOrLoadLoop(string name)
    {
        if (Cache.TryGetValue(name, out var cached))
        {
            return cached;
        }

        var stream = LoadLoopWav($"{Dir}{name}.wav");
        Cache[name] = stream;
        return stream;
    }

    private static AudioStreamWav? LoadLoopWav(string resPath)
    {
        AudioStreamWav? wav = null;
        var globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
        {
            wav = AudioStreamWav.LoadFromFile(globalPath);
        }
        else if (resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
            var localPath = Path.Combine(AppContext.BaseDirectory, rel);
            if (File.Exists(localPath))
            {
                wav = AudioStreamWav.LoadFromFile(localPath);
            }
        }

        if (wav is null && ResourceLoader.Exists(resPath))
        {
            wav = ResourceLoader.Load<AudioStreamWav>(resPath);
        }

        if (wav is not null)
        {
            int bytesPerSample = wav.Format == AudioStreamWav.FormatEnum.Format16Bits ? 2 : 1;
            int channels = wav.Stereo ? 2 : 1;
            int frameCount = wav.Data.Length / Math.Max(1, bytesPerSample * channels);
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = Math.Max(0, frameCount);
        }

        return wav;
    }
}
