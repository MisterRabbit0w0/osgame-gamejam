using Godot;

namespace Shopkeeper.GodotUI;

public enum SfxId
{
    Coin,
    Paper,
    Stamp,
    TradeSell,
    TradeBuy,
    TradeDecline,
    MemorialGain,
    ItemPick,
    ItemPlace,
    ItemRotate,
    UiInvalid,
    ShutterOpen,
    ShutterClose,
    DayEnd,
    DoorEnter,
    DoorLeave,
    CommissionArrive,
    SettlementTally,
    BookFlip,
    UiClick,
    UiArm,
    DialogueAdvance,
    EndingGood,
    EndingBankruptcy
}

public enum SfxPriority
{
    Low = 0,
    Normal = 1,
    High = 2
}

/// <summary>
/// Priority-aware fire-and-forget SFX pool on the SFX bus.
/// Supports preloaded WAV streaming, calibrated per-sound gain, subtle pitch variation,
/// per-sound cooldown anti-stacking, and safe voice stealing.
/// </summary>
public static class Sfx
{
    private readonly record struct SfxProfile(
        string FileName,
        float BaseVolumeDb,
        float PitchJitter,
        ulong CooldownMs,
        SfxPriority Priority);

    private sealed class VoiceSlot
    {
        public required AudioStreamPlayer Player { get; init; }
        public SfxPriority Priority { get; set; }
        public ulong StartedAtMsec { get; set; }
    }

    private const string Dir = "res://assets/audio/sfx/";
    private const int PoolSize = 12;

    private static readonly IReadOnlyDictionary<SfxId, SfxProfile> Profiles = new Dictionary<SfxId, SfxProfile>
    {
        [SfxId.Coin] = new("coin", -2.0f, 0.03f, 80, SfxPriority.Normal),
        [SfxId.Paper] = new("paper", -3.0f, 0.04f, 60, SfxPriority.Normal),
        [SfxId.Stamp] = new("stamp", -2.5f, 0.02f, 100, SfxPriority.High),
        [SfxId.TradeSell] = new("trade_sell", -4.5f, 0.02f, 120, SfxPriority.High),
        [SfxId.TradeBuy] = new("trade_buy", -2.5f, 0.02f, 120, SfxPriority.High),
        [SfxId.TradeDecline] = new("trade_decline", -4.5f, 0.03f, 100, SfxPriority.Normal),
        [SfxId.MemorialGain] = new("memorial_gain", -2.5f, 0.0f, 300, SfxPriority.High),
        [SfxId.ItemPick] = new("item_pick", -3.5f, 0.05f, 45, SfxPriority.Normal),
        [SfxId.ItemPlace] = new("item_place", -3.5f, 0.05f, 45, SfxPriority.Normal),
        [SfxId.ItemRotate] = new("item_rotate", -4.0f, 0.04f, 45, SfxPriority.Normal),
        [SfxId.UiInvalid] = new("ui_invalid", -4.0f, 0.02f, 120, SfxPriority.Normal),
        [SfxId.ShutterOpen] = new("shutter_open", -2.5f, 0.0f, 400, SfxPriority.High),
        [SfxId.ShutterClose] = new("shutter_close", -3.0f, 0.0f, 400, SfxPriority.High),
        [SfxId.DayEnd] = new("day_end", -3.0f, 0.0f, 300, SfxPriority.High),
        [SfxId.DoorEnter] = new("door_enter", -5.5f, 0.0f, 250, SfxPriority.Normal),
        [SfxId.DoorLeave] = new("door_leave", -3.5f, 0.03f, 250, SfxPriority.Normal),
        [SfxId.CommissionArrive] = new("commission_arrive", -3.0f, 0.0f, 250, SfxPriority.High),
        [SfxId.SettlementTally] = new("settlement_tally", -2.5f, 0.0f, 300, SfxPriority.High),
        [SfxId.BookFlip] = new("book_flip", -2.5f, 0.02f, 200, SfxPriority.High),
        [SfxId.UiClick] = new("ui_click", -5.5f, 0.04f, 40, SfxPriority.Low),
        [SfxId.UiArm] = new("ui_arm", -4.0f, 0.02f, 60, SfxPriority.Normal),
        [SfxId.DialogueAdvance] = new("dialogue_advance", -5.0f, 0.04f, 50, SfxPriority.Low),
        [SfxId.EndingGood] = new("ending_good", -2.5f, 0.0f, 500, SfxPriority.High),
        [SfxId.EndingBankruptcy] = new("ending_bankruptcy", -3.0f, 0.0f, 500, SfxPriority.High),
    };

    private readonly record struct CachedStream(AudioStream? Stream, bool OwnedByCache);

    private static readonly Dictionary<string, CachedStream> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<VoiceSlot> Pool = new();
    private static readonly Dictionary<SfxId, ulong> LastPlayedMsec = new();
    private static readonly Random Rng = new(1995);
    private static Node? _root;

#if DEBUG
    private static readonly List<SfxId> _recentPlayed = new();
    internal static IReadOnlyList<SfxId> RecentPlayed => _recentPlayed;
    internal static void ClearRecentPlayed()
    {
        _recentPlayed.Clear();
        LastPlayedMsec.Clear();
    }

    internal static (int Loaded, int Expected, List<string> Missing) VerifyAllAudioAssets()
    {
        int loaded = 0;
        var missing = new List<string>();
        var all = Enum.GetValues<SfxId>();
        foreach (var id in all)
        {
            if (!Profiles.TryGetValue(id, out var profile))
            {
                missing.Add($"{id} (no profile)");
                continue;
            }
            var stream = GetOrLoadStream(profile.FileName);
            if (stream is not null && stream.GetLength() > 0.01)
            {
                loaded++;
            }
            else
            {
                missing.Add(profile.FileName);
            }
        }
        return (loaded, all.Length, missing);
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
        for (int i = 0; i < PoolSize; i++)
        {
            var player = new AudioStreamPlayer
            {
                Bus = GameSettingsService.SfxBusName
            };
            root.AddChild(player);
            Pool.Add(new VoiceSlot { Player = player });
        }

        PreloadAll();
    }

    public static void Shutdown()
    {
        foreach (var slot in Pool)
        {
            if (GodotObject.IsInstanceValid(slot.Player))
            {
                slot.Player.Stop();
                slot.Player.Stream = null;
            }
        }
        Pool.Clear();
        foreach (var entry in Cache.Values)
        {
            if (entry.OwnedByCache)
            {
                entry.Stream?.Dispose();
            }
        }
        Cache.Clear();
        LastPlayedMsec.Clear();
        _root = null;
    }

    public static void PreloadAll()
    {
        foreach (var profile in Profiles.Values)
        {
            _ = GetOrLoadStream(profile.FileName);
        }
    }

    public static bool WasPlayedWithin(SfxId id, ulong windowMs)
    {
        if (!LastPlayedMsec.TryGetValue(id, out ulong last))
        {
            return false;
        }
        ulong now = Time.GetTicksMsec();
        return now >= last && (now - last) <= windowMs;
    }

    public static void Play(SfxId id, float volumeOffsetDb = 0f, float pitchMultiplier = 1f)
    {
        if (!Profiles.TryGetValue(id, out var profile))
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        if (profile.CooldownMs > 0 &&
            LastPlayedMsec.TryGetValue(id, out ulong last) &&
            now >= last &&
            (now - last) < profile.CooldownMs)
        {
            return;
        }

        LastPlayedMsec[id] = now;
#if DEBUG
        _recentPlayed.Add(id);
        if (_recentPlayed.Count > 64)
        {
            _recentPlayed.RemoveAt(0);
        }
#endif

        if (_root is null || !GodotObject.IsInstanceValid(_root) || Pool.Count == 0)
        {
            return;
        }

        var stream = GetOrLoadStream(profile.FileName);
        if (stream is null)
        {
            return;
        }

        var slot = AcquireVoice(profile.Priority, now);
        if (slot is null)
        {
            return;
        }

        float jitter = profile.PitchJitter > 0f
            ? (float)((Rng.NextDouble() * 2.0 - 1.0) * profile.PitchJitter)
            : 0f;
        float pitch = Math.Clamp(pitchMultiplier * (1f + jitter), 0.65f, 1.50f);

        slot.Player.Stop();
        slot.Player.Stream = stream;
        slot.Player.VolumeDb = profile.BaseVolumeDb + volumeOffsetDb;
        slot.Player.PitchScale = pitch;
        slot.Priority = profile.Priority;
        slot.StartedAtMsec = now;
        slot.Player.Play();
    }

    /// <summary>Backwards-compatible string-based entry point.</summary>
    public static void Play(string name, float volumeDb = 0f)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        if (_root is null || !GodotObject.IsInstanceValid(_root) || Pool.Count == 0)
        {
            return;
        }

        var stream = GetOrLoadStream(name);
        if (stream is null)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        var slot = AcquireVoice(SfxPriority.Normal, now);
        if (slot is null)
        {
            return;
        }

        slot.Player.Stop();
        slot.Player.Stream = stream;
        slot.Player.VolumeDb = volumeDb;
        slot.Player.PitchScale = 1f;
        slot.Priority = SfxPriority.Normal;
        slot.StartedAtMsec = now;
        slot.Player.Play();
    }

    private static VoiceSlot? AcquireVoice(SfxPriority incomingPriority, ulong now)
    {
        VoiceSlot? stealCandidate = null;
        for (int i = 0; i < Pool.Count; i++)
        {
            var slot = Pool[i];
            if (!GodotObject.IsInstanceValid(slot.Player))
            {
                continue;
            }
            if (!slot.Player.Playing)
            {
                return slot;
            }
            if (slot.Priority <= incomingPriority)
            {
                if (stealCandidate is null ||
                    slot.Priority < stealCandidate.Priority ||
                    (slot.Priority == stealCandidate.Priority && slot.StartedAtMsec < stealCandidate.StartedAtMsec))
                {
                    stealCandidate = slot;
                }
            }
        }
        return stealCandidate;
    }

    private static AudioStream? GetOrLoadStream(string fileName)
    {
        if (Cache.TryGetValue(fileName, out var cached))
        {
            return cached.Stream;
        }

        var loaded = LoadWav($"{Dir}{fileName}.wav");
        Cache[fileName] = loaded;
        return loaded.Stream;
    }

    private static CachedStream LoadWav(string resPath)
    {
        if (OS.HasFeature("standalone") && ResourceLoader.Exists(resPath))
        {
            return new CachedStream(ResourceLoader.Load<AudioStream>(resPath), OwnedByCache: false);
        }

        var globalPath = ProjectSettings.GlobalizePath(resPath);
        if (!string.IsNullOrWhiteSpace(globalPath) && File.Exists(globalPath))
        {
            var direct = AudioStreamWav.LoadFromFile(globalPath);
            if (direct is not null)
            {
                return new CachedStream(direct, OwnedByCache: true);
            }
        }

        if (resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            var rel = resPath["res://".Length..].Replace('/', Path.DirectorySeparatorChar);
            var localPath = Path.Combine(AppContext.BaseDirectory, rel);
            if (File.Exists(localPath))
            {
                var local = AudioStreamWav.LoadFromFile(localPath);
                if (local is not null)
                {
                    return new CachedStream(local, OwnedByCache: true);
                }
            }
        }

        return ResourceLoader.Exists(resPath)
            ? new CachedStream(ResourceLoader.Load<AudioStream>(resPath), OwnedByCache: false)
            : new CachedStream(null, OwnedByCache: false);
    }
}
