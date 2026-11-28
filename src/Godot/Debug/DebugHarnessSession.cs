#if DEBUG
using Godot;
using Shopkeeper.Core;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI.Debug;

internal sealed class DebugHarnessSession
{
    private readonly bool _isSmokeTest;
    private readonly string? _captureDir;
    private string? _tempRunSaveDir;

    public bool SuppressAutoSave { get; private set; }

    private DebugHarnessSession(bool isSmokeTest, string? captureDir, string tempRunSaveDir)
    {
        _isSmokeTest = isSmokeTest;
        _captureDir = captureDir;
        _tempRunSaveDir = tempRunSaveDir;
    }

    public static DebugHarnessSession? TryPrepareFromArgs(
        GameSettingsService settingsService,
        GameSaveService saveService)
    {
        var allArgs = OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()).ToArray();
        bool isSmokeTest = allArgs.Contains("--smoke-test");
        string? captureDir = null;
        for (int i = 0; i < allArgs.Length; i++)
        {
            if (allArgs[i].StartsWith("--capture-screenshots=", StringComparison.Ordinal))
            {
                captureDir = allArgs[i]["--capture-screenshots=".Length..];
                break;
            }
            if (allArgs[i] == "--capture-screenshots" && i + 1 < allArgs.Length)
            {
                captureDir = allArgs[i + 1];
                break;
            }
        }

        bool isCaptureMode = !string.IsNullOrWhiteSpace(captureDir);
        if (!isSmokeTest && !isCaptureMode)
        {
            return null;
        }

        settingsService.SuppressPersistence = true;
        settingsService.SuppressWindowChanges = true;
        DebugHarnessContext.MuteMasterBus();

        var tempRunSaveDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_run_saves_{Guid.NewGuid():N}");
        saveService.OverrideSaveDirectory = tempRunSaveDir;
        return new DebugHarnessSession(isSmokeTest, isCaptureMode ? captureDir : null, tempRunSaveDir);
    }

    public void OnAfterSettingsInitialized()
    {
        DebugHarnessContext.MuteMasterBus();
    }

    public void Start(DebugHarnessContext context)
    {
        if (_isSmokeTest)
        {
            SuppressAutoSave = true;
            _ = new SmokeTestRunner(context).RunAndQuitAsync();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_captureDir))
        {
            SuppressAutoSave = true;
            _ = new ScreenshotCaptureRunner(context).CaptureAndQuitAsync(_captureDir!);
        }
    }

    public void CleanupTempRunSaveDir()
    {
        if (string.IsNullOrWhiteSpace(_tempRunSaveDir)) return;
        try
        {
            if (Directory.Exists(_tempRunSaveDir))
            {
                Directory.Delete(_tempRunSaveDir, recursive: true);
            }
        }
        catch (IOException)
        {
            // Ignore best-effort cleanup errors.
        }
        _tempRunSaveDir = null;
    }
}

internal sealed class DebugHarnessContext
{
    public Control Host { get; }
    public GameSession Session { get; }
    public DialogueHistory History { get; }
    public GameSettingsService SettingsService { get; }
    public GameSaveService SaveService { get; }
    public TitleView TitleView { get; }
    public ShopView ShopView { get; }
    public OverlaysView OverlaysView { get; }
    public EndingView EndingView { get; }
    public SettingsView SettingsView { get; }
    public SaveLoadView SaveLoadView { get; }
    public Action ShowTitle { get; }
    public Action RefreshSaveEntryPoints { get; }
    public Action OpenInGameSettings { get; }
    public Action<SaveLoadMode> OpenInGameSaveLoad { get; }
    public Action CleanupTempRunSaveDir { get; }

    public DebugHarnessContext(
        Control host,
        GameSession session,
        DialogueHistory history,
        GameSettingsService settingsService,
        GameSaveService saveService,
        TitleView titleView,
        ShopView shopView,
        OverlaysView overlaysView,
        EndingView endingView,
        SettingsView settingsView,
        SaveLoadView saveLoadView,
        Action showTitle,
        Action refreshSaveEntryPoints,
        Action openInGameSettings,
        Action<SaveLoadMode> openInGameSaveLoad,
        Action cleanupTempRunSaveDir)
    {
        Host = host;
        Session = session;
        History = history;
        SettingsService = settingsService;
        SaveService = saveService;
        TitleView = titleView;
        ShopView = shopView;
        OverlaysView = overlaysView;
        EndingView = endingView;
        SettingsView = settingsView;
        SaveLoadView = saveLoadView;
        ShowTitle = showTitle;
        RefreshSaveEntryPoints = refreshSaveEntryPoints;
        OpenInGameSettings = openInGameSettings;
        OpenInGameSaveLoad = openInGameSaveLoad;
        CleanupTempRunSaveDir = cleanupTempRunSaveDir;
    }

    public static void MuteMasterBus()
    {
        int masterBus = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        if (masterBus >= 0)
        {
            AudioServer.SetBusMute(masterBus, true);
        }
    }

    public bool AssertCheck(bool condition, string label)
    {
        if (!condition)
        {
            GD.PrintErr($"[SmokeTest] Assertion failed: {label}");
            CleanupTempRunSaveDir();
            Host.GetTree().Quit(1);
            return false;
        }
        return true;
    }

    public void PushMouseDrag(Vector2 from, Vector2 to)
    {
        var viewport = Host.GetViewport();
        viewport.PushInput(new InputEventMouseMotion { Position = from, GlobalPosition = from }, true);
        viewport.PushInput(new InputEventMouseButton
        {
            Position = from,
            GlobalPosition = from,
            ButtonIndex = MouseButton.Left,
            Pressed = true
        }, true);

        const int steps = 5;
        for (int i = 1; i <= steps; i++)
        {
            var p = from.Lerp(to, i / (float)steps);
            viewport.PushInput(new InputEventMouseMotion
            {
                Position = p,
                GlobalPosition = p,
                ButtonMask = MouseButtonMask.Left
            }, true);
        }

        viewport.PushInput(new InputEventMouseButton
        {
            Position = to,
            GlobalPosition = to,
            ButtonIndex = MouseButton.Left,
            Pressed = false
        }, true);
    }

    public void PushKeyPress(Key key)
    {
        var viewport = Host.GetViewport();
        viewport.PushInput(new InputEventKey { Keycode = key, Pressed = true });
        viewport.PushInput(new InputEventKey { Keycode = key, Pressed = false });
    }

    public void PushMouseClick(Vector2 pos, MouseButton button)
    {
        var viewport = Host.GetViewport();
        var motion = new InputEventMouseMotion
        {
            Position = pos,
            GlobalPosition = pos
        };
        viewport.PushInput(motion, true);

        var press = new InputEventMouseButton
        {
            Position = pos,
            GlobalPosition = pos,
            ButtonIndex = button,
            Pressed = true
        };
        viewport.PushInput(press, true);

        var release = new InputEventMouseButton
        {
            Position = pos,
            GlobalPosition = pos,
            ButtonIndex = button,
            Pressed = false
        };
        viewport.PushInput(release, true);
    }

    public async System.Threading.Tasks.Task WaitFrames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await Host.ToSignal(Host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (DisplayServer.GetName() != "headless")
        {
            RenderingServer.ForceDraw(false);
        }
    }
}
#endif
