using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI;

public sealed class GameSettingsService
{
    public const string SettingsUserPath = "user://settings.json";
    public const string MasterBusName = "Master";
    public const string BgmBusName = "BGM";
    public const string SfxBusName = "SFX";

    private GameSettings _current = GameSettings.CreateDefault();
    private WindowDisplayMode? _lastAppliedDisplayMode;
    private Vector2I? _lastAppliedWindowSize;

    public GameSettings Current => _current;
#if DEBUG
    internal bool SuppressPersistence { get; set; }
    internal bool SuppressWindowChanges { get; set; }
#endif

    public event Action<GameSettings>? SettingsChanged;

    public void Initialize()
    {
        EnsureAudioBuses();
#if DEBUG
        _current = SuppressPersistence
            ? GameSettings.CreateDefault()
            : SettingsManager.LoadFromFile(ProjectSettings.GlobalizePath(SettingsUserPath));
#else
        _current = SettingsManager.LoadFromFile(ProjectSettings.GlobalizePath(SettingsUserPath));
#endif

        ApplyAudio(_current);
        ApplyDisplayIfNeeded(_current, isStartup: true);
        SettingsChanged?.Invoke(_current);
    }

    public void Update(Action<GameSettings> mutate)
    {
        var next = _current.Clone();
        mutate(next);
        next.Normalize();
        ApplyAndSave(next);
    }

    public void ResetToDefaults()
    {
        ApplyAndSave(GameSettings.CreateDefault());
    }

    private void ApplyAndSave(GameSettings next)
    {
        _current = next;
        ApplyAudio(_current);
        ApplyDisplayIfNeeded(_current, isStartup: false);

#if DEBUG
        if (!SuppressPersistence)
#endif
        {
            try
            {
                SettingsManager.SaveToFile(_current, ProjectSettings.GlobalizePath(SettingsUserPath));
            }
            catch (Exception ex)
            {
                GD.PushWarning($"Failed to save settings: {ex.Message}");
            }
        }

        SettingsChanged?.Invoke(_current);
    }

    public static void EnsureAudioBuses()
    {
        EnsureBusExists(BgmBusName);
        EnsureBusExists(SfxBusName);
    }

    private static void EnsureBusExists(string busName)
    {
        if (AudioServer.GetBusIndex(busName) >= 0) return;

        int idx = AudioServer.BusCount;
        AudioServer.AddBus(idx);
        AudioServer.SetBusName(idx, busName);
        AudioServer.SetBusSend(idx, MasterBusName);
    }

    private static void ApplyAudio(GameSettings settings)
    {
        EnsureAudioBuses();
        ApplyBusVolume(MasterBusName, settings.MasterVolume);
        ApplyBusVolume(BgmBusName, settings.BgmVolume);
        ApplyBusVolume(SfxBusName, settings.SfxVolume);
    }

    private static void ApplyBusVolume(string busName, int volumePercent)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx < 0) return;

        int clamped = Math.Clamp(volumePercent, 0, 100);
        if (clamped <= 0)
        {
            AudioServer.SetBusMute(idx, true);
            AudioServer.SetBusVolumeDb(idx, -80f);
            return;
        }

        AudioServer.SetBusMute(idx, false);
        AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(clamped / 100f));
    }

    private void ApplyDisplayIfNeeded(GameSettings settings, bool isStartup)
    {
        var targetSize = new Vector2I(settings.WindowWidth, settings.WindowHeight);
        bool displayChanged = _lastAppliedDisplayMode != settings.DisplayMode ||
                              _lastAppliedWindowSize != targetSize;
        _lastAppliedDisplayMode = settings.DisplayMode;
        _lastAppliedWindowSize = targetSize;

#if DEBUG
        if (SuppressWindowChanges || DisplayServer.GetName() == "headless")
#else
        if (DisplayServer.GetName() == "headless")
#endif
        {
            return;
        }

        if (!displayChanged && !isStartup)
        {
            return;
        }

        var currentMode = DisplayServer.WindowGetMode();
        if (settings.DisplayMode == WindowDisplayMode.Fullscreen)
        {
            if (currentMode != DisplayServer.WindowMode.Fullscreen &&
                currentMode != DisplayServer.WindowMode.ExclusiveFullscreen)
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            }
            return;
        }

        // On startup, avoid nudging a fresh default 1280x720 window that already matches saved defaults.
        if (isStartup &&
            currentMode == DisplayServer.WindowMode.Windowed &&
            DisplayServer.WindowGetSize() == targetSize)
        {
            return;
        }

        if (currentMode != DisplayServer.WindowMode.Windowed)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        }

        DisplayServer.WindowSetSize(targetSize);
        CenterWindowOnCurrentScreen();
    }

    private static void CenterWindowOnCurrentScreen()
    {
        int screen = DisplayServer.WindowGetCurrentScreen();
        var usable = DisplayServer.ScreenGetUsableRect(screen);
        if (usable.Size.X <= 0 || usable.Size.Y <= 0) return;

        var actual = DisplayServer.WindowGetSize();
        var pos = usable.Position + (usable.Size - actual) / 2;
        pos.X = Math.Max(usable.Position.X, pos.X);
        pos.Y = Math.Max(usable.Position.Y, pos.Y);
        DisplayServer.WindowSetPosition(pos);
    }
}
