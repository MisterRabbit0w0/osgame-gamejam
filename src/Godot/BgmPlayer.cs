using Godot;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI;

public enum BgmMood
{
    None,
    Title,
    Day,
    Night,
    Somber,
    GoodEnding,
    QuietNight
}

/// <summary>
/// Seamless looping BGM + day/night shop ambience controller on the BGM audio bus.
/// Supports true parallel crossfades when switching tracks, click-free volume ramps
/// when transitioning between moods sharing the same track, and QOA/PCM-safe looping
/// across both loose-file dev runs and exported .pck builds.
/// </summary>
public static class BgmPlayer
{
    private readonly record struct MoodProfile(
        string BgmKey,
        string AmbKey,
        float BgmDb,
        float AmbDb,
        float FadeSeconds);

    private readonly record struct CachedLoop(AudioStreamWav? Stream, bool OwnedByCache);

    private const string Dir = "res://assets/audio/bgm/";
    private const float SilentDb = -52.0f;
    private const float DialogueDuckDb = -3.0f;
    private const float DialogueDuckSeconds = 0.45f;

    // Calibrated against mastered WAVs (BGM ~ -16.5 LUFS, Ambience ~ -24.0 LUFS)
    // and default 80% BGM bus (-1.94 dB), sitting comfortably beneath SFX (-22 to -33 LUFS).
    private static readonly IReadOnlyDictionary<BgmMood, MoodProfile> MoodProfiles = new Dictionary<BgmMood, MoodProfile>
    {
        [BgmMood.Title] = new("bgm_night", "ambience_night", -11.0f, -15.5f, 1.10f),
        [BgmMood.Day] = new("bgm_day", "ambience_day", -9.5f, -13.0f, 1.35f),
        [BgmMood.Night] = new("bgm_night", "ambience_night", -9.5f, -13.0f, 1.35f),
        [BgmMood.Somber] = new("bgm_night", "ambience_night", -14.5f, -16.5f, 1.50f),
        [BgmMood.GoodEnding] = new("bgm_night", "ambience_night", -8.5f, -15.5f, 1.50f),
        [BgmMood.QuietNight] = new("bgm_night", "ambience_night", -18.5f, -15.0f, 1.60f),
    };

    private static readonly HashSet<string> SomberDialogueIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "sq1_day6",    // 纪秋兰报丧：纪仪离世
        "sq2_du_day3", // 杜子隐低落倾诉
    };

    private static Node? _root;
    private static AudioStreamPlayer? _bgmA;
    private static AudioStreamPlayer? _bgmB;
    private static AudioStreamPlayer? _ambA;
    private static AudioStreamPlayer? _ambB;
    private static AudioStreamPlayer? _activeBgm;
    private static AudioStreamPlayer? _inactiveBgm;
    private static AudioStreamPlayer? _activeAmb;
    private static AudioStreamPlayer? _inactiveAmb;
    private static string? _activeBgmKey;
    private static string? _activeAmbKey;
    private static BgmMood _currentMood = BgmMood.None;
    private static bool _dialogueDucked;
    private static Tween? _fadeTween;
    private static readonly Dictionary<string, CachedLoop> Cache = new(StringComparer.OrdinalIgnoreCase);

#if DEBUG
    internal readonly record struct BgmDebugSnapshot(
        BgmMood Mood,
        bool BgmAPlaying,
        float BgmADb,
        bool BgmBPlaying,
        float BgmBDb,
        bool AmbAPlaying,
        float AmbADb,
        bool AmbBPlaying,
        float AmbBDb,
        bool FadeRunning);

    internal static BgmMood CurrentMood => _currentMood;
    internal static bool IsDialogueDucked => _dialogueDucked;
    internal static bool IsFading => _fadeTween is not null && GodotObject.IsInstanceValid(_fadeTween) && _fadeTween.IsRunning();
    internal static float? FadeDurationOverride { get; set; }

    internal static BgmDebugSnapshot GetDebugSnapshot() => new(
        Mood: _currentMood,
        BgmAPlaying: _bgmA is not null && GodotObject.IsInstanceValid(_bgmA) && _bgmA.Playing,
        BgmADb: _bgmA is not null && GodotObject.IsInstanceValid(_bgmA) ? _bgmA.VolumeDb : SilentDb,
        BgmBPlaying: _bgmB is not null && GodotObject.IsInstanceValid(_bgmB) && _bgmB.Playing,
        BgmBDb: _bgmB is not null && GodotObject.IsInstanceValid(_bgmB) ? _bgmB.VolumeDb : SilentDb,
        AmbAPlaying: _ambA is not null && GodotObject.IsInstanceValid(_ambA) && _ambA.Playing,
        AmbADb: _ambA is not null && GodotObject.IsInstanceValid(_ambA) ? _ambA.VolumeDb : SilentDb,
        AmbBPlaying: _ambB is not null && GodotObject.IsInstanceValid(_ambB) && _ambB.Playing,
        AmbBDb: _ambB is not null && GodotObject.IsInstanceValid(_ambB) ? _ambB.VolumeDb : SilentDb,
        FadeRunning: IsFading);

    internal static (int Loaded, int Expected, List<string> Missing) VerifyAllBgmAssets()
    {
        var names = new[] { "bgm_day", "bgm_night", "ambience_day", "ambience_night" };
        int loaded = 0;
        var missing = new List<string>();
        foreach (var n in names)
        {
            var stream = GetOrLoadLoop(n);
            if (stream is not null &&
                stream.GetLength() > 1.0 &&
                stream.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
                stream.LoopEnd >= (int)Math.Round(stream.GetLength() * stream.MixRate) - 2)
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
        _activeBgm = _bgmA;
        _inactiveBgm = _bgmB;
        _activeAmb = _ambA;
        _inactiveAmb = _ambB;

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
        _activeBgm = null;
        _inactiveBgm = null;
        _activeAmb = null;
        _inactiveAmb = null;
        _activeBgmKey = null;
        _activeAmbKey = null;

        foreach (var entry in Cache.Values)
        {
            if (entry.OwnedByCache)
            {
                entry.Stream?.Dispose();
            }
        }
        Cache.Clear();
        _currentMood = BgmMood.None;
        _dialogueDucked = false;
#if DEBUG
        FadeDurationOverride = null;
#endif
        _root = null;
    }

    public static void SyncScene(GamePhase phase, DayPeriod period)
    {
        SetMood(ResolveMood(phase, period));
    }

    public static void SyncScene(GamePhase phase, DayPeriod period, string? activeDialogueId, string? activeExpression = null)
    {
        var target = ResolveMood(phase, period, activeDialogueId, activeExpression);
        bool shouldDuck = target != BgmMood.Somber &&
                          target != BgmMood.QuietNight &&
                          string.Equals(activeExpression?.Trim(), "somber", StringComparison.OrdinalIgnoreCase);

        if (target != _currentMood)
        {
            _dialogueDucked = shouldDuck;
            SetMood(target);
        }
        else if (shouldDuck != _dialogueDucked)
        {
            SetDialogueDucking(shouldDuck);
        }
    }

    public static BgmMood ResolveMood(GamePhase phase, DayPeriod period) => phase switch
    {
        GamePhase.Title => BgmMood.Title,
        GamePhase.Bankruptcy => BgmMood.QuietNight,
        GamePhase.GoodEnding => BgmMood.GoodEnding,
        GamePhase.ClosingSettlement or GamePhase.AfterHours => BgmMood.Night,
        _ => period is DayPeriod.Closing or DayPeriod.Night ? BgmMood.Night : BgmMood.Day
    };

    public static BgmMood ResolveMood(GamePhase phase, DayPeriod period, string? activeDialogueId, string? activeExpression = null)
    {
        if (phase is GamePhase.Title or GamePhase.Bankruptcy or GamePhase.GoodEnding)
        {
            return ResolveMood(phase, period);
        }

        if (!string.IsNullOrWhiteSpace(activeDialogueId) && SomberDialogueIds.Contains(activeDialogueId.Trim()))
        {
            return BgmMood.Somber;
        }

        return ResolveMood(phase, period);
    }

    public static void SetDialogueDucking(bool ducked)
    {
        if (_dialogueDucked == ducked)
        {
            return;
        }

        _dialogueDucked = ducked;
        if (_currentMood == BgmMood.None || !MoodProfiles.TryGetValue(_currentMood, out var profile))
        {
            return;
        }

        if (_root is null || !GodotObject.IsInstanceValid(_root) ||
            _activeBgm is null || _activeAmb is null)
        {
            return;
        }

        float duration = DialogueDuckSeconds;
#if DEBUG
        if (FadeDurationOverride is { } overrideSec)
        {
            duration = Math.Max(0.01f, overrideSec);
        }
#endif
        ApplyMoodTransition(profile, duration, forceCrossfade: false);
    }

    public static void SetMood(BgmMood mood)
    {
        if (mood == _currentMood || mood == BgmMood.None)
        {
            return;
        }

        if (!MoodProfiles.TryGetValue(mood, out var profile))
        {
            return;
        }

        bool firstStart = _currentMood == BgmMood.None;
        _currentMood = mood;

        if (_root is null || !GodotObject.IsInstanceValid(_root) ||
            _activeBgm is null || _inactiveBgm is null ||
            _activeAmb is null || _inactiveAmb is null)
        {
            return;
        }

        float duration = firstStart ? 0.80f : profile.FadeSeconds;
#if DEBUG
        if (FadeDurationOverride is { } overrideSec)
        {
            duration = Math.Max(0.01f, overrideSec);
        }
#endif
        ApplyMoodTransition(profile, duration, forceCrossfade: false);
    }

    private static void ApplyMoodTransition(MoodProfile profile, float duration, bool forceCrossfade)
    {
        if (_root is null || !GodotObject.IsInstanceValid(_root) ||
            _activeBgm is null || _inactiveBgm is null ||
            _activeAmb is null || _inactiveAmb is null)
        {
            return;
        }

        float targetBgmDb = profile.BgmDb + (_dialogueDucked ? DialogueDuckDb : 0f);
        float targetAmbDb = profile.AmbDb;

        var bgmStream = GetOrLoadLoop(profile.BgmKey);
        var ambStream = GetOrLoadLoop(profile.AmbKey);

        _fadeTween?.Kill();
        _fadeTween = _root.CreateTween();
        _fadeTween.SetParallel(true);

        var stopAfterFade = new List<AudioStreamPlayer>(2);

        // Track 1: BGM (ramp in-place if same stream is already playing; crossfade only when stream key changes)
        if (bgmStream is not null)
        {
            bool sameBgmPlaying = !forceCrossfade &&
                                  _activeBgm.Playing &&
                                  string.Equals(_activeBgmKey, profile.BgmKey, StringComparison.OrdinalIgnoreCase);

            if (sameBgmPlaying)
            {
                _fadeTween.TweenProperty(_activeBgm, "volume_db", targetBgmDb, duration)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.InOut);

                if (_inactiveBgm.Playing)
                {
                    _fadeTween.TweenProperty(_inactiveBgm, "volume_db", SilentDb, duration)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.In);
                    stopAfterFade.Add(_inactiveBgm);
                }
            }
            else
            {
                var outBgm = _activeBgm;
                var inBgm = _inactiveBgm;
                _activeBgm = inBgm;
                _inactiveBgm = outBgm;
                _activeBgmKey = profile.BgmKey;

                inBgm.Stop();
                inBgm.Stream = bgmStream;
                inBgm.VolumeDb = SilentDb;
                inBgm.Play();
                _fadeTween.TweenProperty(inBgm, "volume_db", targetBgmDb, duration)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.Out);

                if (outBgm.Playing)
                {
                    _fadeTween.TweenProperty(outBgm, "volume_db", SilentDb, duration)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.In);
                    stopAfterFade.Add(outBgm);
                }
            }
        }

        // Track 2: Ambience (truly parallel with Track 1 — NO intermediate .Chain() before all tweens are queued!)
        if (ambStream is not null)
        {
            bool sameAmbPlaying = !forceCrossfade &&
                                  _activeAmb.Playing &&
                                  string.Equals(_activeAmbKey, profile.AmbKey, StringComparison.OrdinalIgnoreCase);

            if (sameAmbPlaying)
            {
                _fadeTween.TweenProperty(_activeAmb, "volume_db", targetAmbDb, duration)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.InOut);

                if (_inactiveAmb.Playing)
                {
                    _fadeTween.TweenProperty(_inactiveAmb, "volume_db", SilentDb, duration)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.In);
                    stopAfterFade.Add(_inactiveAmb);
                }
            }
            else
            {
                var outAmb = _activeAmb;
                var inAmb = _inactiveAmb;
                _activeAmb = inAmb;
                _inactiveAmb = outAmb;
                _activeAmbKey = profile.AmbKey;

                inAmb.Stop();
                inAmb.Stream = ambStream;
                inAmb.VolumeDb = SilentDb;
                inAmb.Play();
                _fadeTween.TweenProperty(inAmb, "volume_db", targetAmbDb, duration)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.Out);

                if (outAmb.Playing)
                {
                    _fadeTween.TweenProperty(outAmb, "volume_db", SilentDb, duration)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.In);
                    stopAfterFade.Add(outAmb);
                }
            }
        }

        // Single chained completion callback AFTER all parallel BGM + Ambience tweens finish simultaneously.
        if (stopAfterFade.Count > 0)
        {
            _fadeTween.Chain().TweenCallback(Callable.From(() =>
            {
                foreach (var player in stopAfterFade)
                {
                    if (GodotObject.IsInstanceValid(player) &&
                        player != _activeBgm &&
                        player != _activeAmb)
                    {
                        player.Stop();
                    }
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
            return cached.Stream;
        }

        var loaded = LoadLoopWav($"{Dir}{name}.wav");
        Cache[name] = loaded;
        return loaded.Stream;
    }

    private static CachedLoop LoadLoopWav(string resPath)
    {
        AudioStreamWav? wav = null;
        bool owned = false;

        // Exported standalone builds: prefer Godot's packed .sample resource (QOA compressed, native loop_mode=Forward).
        if (OS.HasFeature("standalone") && ResourceLoader.Exists(resPath))
        {
            wav = ResourceLoader.Load<AudioStreamWav>(resPath);
        }

        if (wav is null)
        {
            var globalPath = ProjectSettings.GlobalizePath(resPath);
            if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
            {
                wav = AudioStreamWav.LoadFromFile(globalPath);
                owned = wav is not null;
            }
            else if (resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
            {
                var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
                var localPath = Path.Combine(AppContext.BaseDirectory, rel);
                if (File.Exists(localPath))
                {
                    wav = AudioStreamWav.LoadFromFile(localPath);
                    owned = wav is not null;
                }
            }
        }

        if (wav is null && ResourceLoader.Exists(resPath))
        {
            wav = ResourceLoader.Load<AudioStreamWav>(resPath);
        }

        if (wav is not null)
        {
            ConfigureForwardLoop(wav);
        }

        return new CachedLoop(wav, owned);
    }

    private static void ConfigureForwardLoop(AudioStreamWav wav)
    {
        int expectedFrames = ResolveFrameCount(wav);
        if (wav.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
            wav.LoopBegin == 0 &&
            wav.LoopEnd >= expectedFrames - 2 &&
            wav.LoopEnd <= expectedFrames)
        {
            return;
        }

        wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        wav.LoopBegin = 0;
        wav.LoopEnd = Math.Max(0, expectedFrames - 1);
    }

    private static int ResolveFrameCount(AudioStreamWav wav)
    {
        if (wav.Format is AudioStreamWav.FormatEnum.Format16Bits or AudioStreamWav.FormatEnum.Format8Bits)
        {
            int bytesPerSample = wav.Format == AudioStreamWav.FormatEnum.Format16Bits ? 2 : 1;
            int channels = wav.Stereo ? 2 : 1;
            return wav.Data.Length / Math.Max(1, bytesPerSample * channels);
        }

        // Compressed WAV formats (QOA, IMA ADPCM): wav.Data holds compressed bytes, not PCM samples.
        return Math.Max(0, (int)Math.Round(wav.GetLength() * wav.MixRate));
    }
}
