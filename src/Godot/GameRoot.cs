using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI;

public partial class GameRoot : Control
{
    private const string SaveUserPath = "user://save.json";

    private GameSession _session = null!;
    private TitleView _titleView = null!;
    private ShopView _shopView = null!;
    private OverlaysView _overlaysView = null!;
    private EndingView _endingView = null!;
    private int _lastAutoSavedDay;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        Theme = ShopTheme.BuildTheme();

        var data = DataLoader.LoadGameData();
        _session = new GameSession(data);
        _session.StateChanged += OnStateChanged;

        _titleView = new TitleView();
        _titleView.StartNewRequested += () => _session.StartNewGame();
        _titleView.ContinueRequested += LoadSavedGame;
        _titleView.QuitRequested += () => GetTree().Quit();
        AddChild(_titleView);

        _shopView = new ShopView { Visible = false };
        _shopView.Bind(_session);
        _shopView.OpenInventoryRequested += () => _overlaysView.Open(OverlayMode.Inventory);
        _shopView.OpenCommissionsRequested += () => _overlaysView.Open(OverlayMode.Commissions);
        _shopView.OpenPaperMailRequested += () => _overlaysView.Open(OverlayMode.PaperAndMail);
        _shopView.SaveRequested += SaveCurrentGame;
        AddChild(_shopView);

        _endingView = new EndingView { Visible = false };
        _endingView.ReturnToTitleRequested += ShowTitle;
        AddChild(_endingView);

        _overlaysView = new OverlaysView();
        _overlaysView.Bind(_session);
        AddChild(_overlaysView);

        ShowTitle();

        // Headless/CLI smoke test hook for automated verification via Godot runtime
        var allArgs = OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()).ToArray();
        if (allArgs.Contains("--smoke-test"))
        {
            RunSmokeTestAndQuit();
            return;
        }

        var captureArg = allArgs.FirstOrDefault(a => a.StartsWith("--capture-screenshots=", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(captureArg))
        {
            var outDir = captureArg["--capture-screenshots=".Length..];
            _ = CaptureScreenshotsAndQuit(outDir);
        }
    }

    private void ShowTitle()
    {
        _overlaysView.Close();
        _titleView.Visible = true;
        _shopView.Visible = false;
        _endingView.Visible = false;
        _titleView.SetCanContinue(File.Exists(ProjectSettings.GlobalizePath(SaveUserPath)));
    }

    private void OnStateChanged()
    {
        var phase = _session.State.Phase;

        if (phase == GamePhase.MorningBriefing && _session.State.Day != _lastAutoSavedDay)
        {
            _lastAutoSavedDay = _session.State.Day;
            SaveCurrentGame();
        }

        switch (phase)
        {
            case GamePhase.Title:
                ShowTitle();
                break;

            case GamePhase.MorningBriefing:
            case GamePhase.CustomerServe:
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh();
                _overlaysView.Refresh();
                break;

            case GamePhase.ClosingSettlement:
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh();
                _overlaysView.Open(OverlayMode.Settlement);
                break;

            case GamePhase.Bankruptcy:
            case GamePhase.GoodEnding:
                _titleView.Visible = false;
                _shopView.Visible = false;
                _overlaysView.Close();
                _endingView.Visible = true;
                _endingView.ShowEnding(_session);
                break;
        }
    }

    private void SaveCurrentGame()
    {
        try
        {
            SaveManager.SaveToFile(_session.State, ProjectSettings.GlobalizePath(SaveUserPath));
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Failed to save game: {ex.Message}");
        }
    }

    private void LoadSavedGame()
    {
        var loaded = SaveManager.LoadFromFile(ProjectSettings.GlobalizePath(SaveUserPath));
        if (loaded is not null)
        {
            _lastAutoSavedDay = loaded.Day;
            _session.LoadState(loaded);
        }
    }

    private void RunSmokeTestAndQuit()
    {
        GD.Print("[SmokeTest] Starting new game inside Godot runtime...");
        var (assetsLoaded, assetsExpected) = AssetCatalog.VerifyAllGameAssets(_session.Data);
        _session.StartNewGame(1995);
        _session.ReadTodayPaper();
        _overlaysView.Open(OverlayMode.Inventory);
        _overlaysView.Open(OverlayMode.Commissions);
        _overlaysView.Open(OverlayMode.PaperAndMail);
        _overlaysView.Close();
        _session.OpenShopForToday();
        GD.Print($"[SmokeTest] Day={_session.State.Day}, Cash={_session.State.Cash}, Queue={_session.State.TodayQueue.Count}, ItemsLoaded={_session.Data.Items.Count}, AssetsLoaded={assetsLoaded}/{assetsExpected}");
        GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task CaptureScreenshotsAndQuit(string outDir)
    {
        Directory.CreateDirectory(outDir);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01_title.png"));

        _session.StartNewGame(1995);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02_morning.png"));

        _session.ReadTodayPaper();
        _session.OpenShopForToday();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "03_customer.png"));

        _overlaysView.Open(OverlayMode.Commissions);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04_commissions.png"));

        GD.Print($"[Capture] Saved 4 screenshots to {outDir}");
        GetTree().Quit(0);
    }
}
