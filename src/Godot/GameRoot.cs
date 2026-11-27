using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI;

public partial class GameRoot : Control
{
    private GameSession _session = null!;
    private readonly DialogueHistory _history = new();
    private readonly GameSettingsService _settingsService = new();
    private readonly GameSaveService _saveService = new();
    private TitleView _titleView = null!;
    private ShopView _shopView = null!;
    private OverlaysView _overlaysView = null!;
    private EndingView _endingView = null!;
    private SettingsView _settingsView = null!;
    private SaveLoadView _saveLoadView = null!;
    private string? _tempRunSaveDir;
    private int _lastAutoSavedDay;
    private bool _suppressAutoSave;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = ShopTheme.BuildTheme();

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

        _settingsService.SuppressPersistence = isSmokeTest || isCaptureMode;
        _settingsService.SuppressWindowChanges = isSmokeTest || isCaptureMode;

        if (isSmokeTest || isCaptureMode)
        {
            MuteMasterBus();
            _tempRunSaveDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_run_saves_{Guid.NewGuid():N}");
            _saveService.OverrideSaveDirectory = _tempRunSaveDir;
            _saveService.DisableLegacyMigration = true;
        }

        var data = DataLoader.LoadGameData();
        AssetCatalog.ConfigureItemIcons(data);
        _session = new GameSession(data);
        _session.StateChanged += OnStateChanged;
        _session.NotificationRaised += OnSessionNotification;
        _saveService.Initialize(_session.Data.Config.TotalDays);
        _saveService.SlotsChanged += RefreshSaveEntryPoints;

        _titleView = new TitleView();
        _titleView.StartNewRequested += StartFreshGame;
        _titleView.ContinueRequested += LoadMostRecentSavedGame;
        _titleView.OpenLoadSlotsRequested += () => _saveLoadView.Open(SaveLoadContext.Title, SaveLoadMode.Load);
        _titleView.OpenSettingsRequested += () => _settingsView.Open(SettingsContext.Title);
        _titleView.QuitRequested += () => GetTree().Quit();
        AddChild(_titleView);

        _settingsView = new SettingsView();
        _settingsView.Bind(_settingsService);
        _settingsView.SaveRequested += () => OpenInGameSaveLoad(SaveLoadMode.Save);
        _settingsView.LoadRequested += () => OpenInGameSaveLoad(SaveLoadMode.Load);
        _settingsView.ReturnToTitleRequested += ShowTitle;
        _settingsView.QuitRequested += () => GetTree().Quit();

        _saveLoadView = new SaveLoadView();
        _saveLoadView.Bind(_saveService, _session);
        _saveLoadView.SaveToManualSlotRequested += SaveToManualSlot;
        _saveLoadView.LoadFromSlotRequested += LoadSaveSlot;
        _saveLoadView.DeleteSlotRequested += DeleteSaveSlot;

        _overlaysView = new OverlaysView
        {
            IsBlockedByTopModal = () => _settingsView.IsOpen || _saveLoadView.IsOpen
        };
        _overlaysView.Bind(_session, _history);
        _overlaysView.Opened += () => _shopView.SetActiveOverlay(_overlaysView.CurrentMode);
        _overlaysView.Closed += () => _shopView.SetActiveOverlay(OverlayMode.None);

        _shopView = new ShopView
        {
            Visible = false,
            IsOverlayBlockingInput = () => _overlaysView.IsOpen || _settingsView.IsOpen || _saveLoadView.IsOpen
        };
        _shopView.Bind(_session);
        _settingsService.SettingsChanged += _shopView.ApplySettings;
        _shopView.OpenInventoryRequested += () => OpenOverlay(OverlayMode.Inventory);
        _shopView.OpenCommissionsRequested += () => OpenOverlay(OverlayMode.Commissions);
        _shopView.OpenPaperMailRequested += () => OpenOverlay(OverlayMode.PaperAndMail);
        _shopView.OpenNewspaperRequested += () => OpenOverlay(OverlayMode.Newspaper);
        _shopView.OpenLettersRequested += () => OpenOverlay(OverlayMode.Letters);
        _shopView.OpenLedgerRequested += () => OpenOverlay(OverlayMode.Ledger);
        _shopView.OpenBacklogRequested += () => OpenOverlay(OverlayMode.Backlog);
        _shopView.OpenSettingsRequested += OpenInGameSettings;
        _shopView.SaveRequested += () => OpenInGameSaveLoad(SaveLoadMode.Save);
        _shopView.ChoiceSelectedForLog += text =>
            _history.RecordLine(_session.State.Day, "阿林", text, LogEntryKind.Choice);
        AddChild(_shopView);

        _endingView = new EndingView { Visible = false };
        _endingView.ReturnToTitleRequested += ShowTitle;
        _endingView.OpenSettingsRequested += () => _settingsView.Open(SettingsContext.Ending);
        _endingView.OpenLoadSlotsRequested += () => _saveLoadView.Open(SaveLoadContext.Ending, SaveLoadMode.Load);
        AddChild(_endingView);

        AddChild(_overlaysView);
        AddChild(_settingsView);
        AddChild(_saveLoadView);

        _settingsService.Initialize();
        if (isSmokeTest || isCaptureMode)
        {
            MuteMasterBus();
        }
        Sfx.Init(this);
        ShowTitle();

        // Headless/CLI smoke test hook for automated verification via Godot runtime
        if (isSmokeTest)
        {
            _suppressAutoSave = true;
            _ = RunSmokeTestAndQuit();
            return;
        }

        if (isCaptureMode)
        {
            _suppressAutoSave = true;
            _ = CaptureScreenshotsAndQuit(captureDir!);
        }
    }

    public override void _ExitTree()
    {
        _saveService.SlotsChanged -= RefreshSaveEntryPoints;
        CleanupTempRunSaveDir();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (_settingsView.IsOpen || _saveLoadView.IsOpen)
            {
                return;
            }

            if (_shopView.Visible)
            {
                OpenInGameSettings();
                GetViewport().SetInputAsHandled();
            }
            else if (_endingView.Visible)
            {
                if (_endingView.TryCollapseDrawers())
                {
                    GetViewport().SetInputAsHandled();
                    return;
                }
                _settingsView.Open(SettingsContext.Ending);
                GetViewport().SetInputAsHandled();
            }
            else if (_titleView.Visible)
            {
                if (_titleView.TryCollapseDetails())
                {
                    GetViewport().SetInputAsHandled();
                    return;
                }
                _settingsView.Open(SettingsContext.Title);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private bool CanSaveCurrentPhase() =>
        _session.State.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement;

    private void OpenInGameSettings()
    {
        _shopView.ResetPlaybackModes();
        bool canSave = CanSaveCurrentPhase();
        bool canLoad = _saveService.HasAnySlotEntry(_session.Data.Config.TotalDays);
        _settingsView.Open(SettingsContext.InGame, canSave, canLoad);
    }

    private void OpenInGameSaveLoad(SaveLoadMode mode)
    {
        _shopView.ResetPlaybackModes();
        _settingsView.Close();
        _saveLoadView.Open(SaveLoadContext.InGame, mode, canSave: CanSaveCurrentPhase());
    }

    private void StartFreshGame()
    {
        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _saveService.ClearActiveManualSlot();
        _shopView.ResetSceneState();
        _history.Clear();
        _lastAutoSavedDay = 0;
        _session.StartNewGame();
    }

    private void OnSessionNotification(string msg)
    {
        if (_session.State.Phase == GamePhase.CustomerServe &&
            (msg.Contains("售出") || msg.Contains("收下") || msg.Contains("收购") || msg.Contains("婉拒") || msg.Contains("获得") || msg.Contains("交付") || msg.Contains("留念") || msg.Contains("现金") || msg.Contains("丢弃")))
        {
            _history.RecordLine(_session.State.Day, "柜台", msg, LogEntryKind.Trade);
        }
    }

    private void OpenOverlay(OverlayMode mode)
    {
        Sfx.Play("paper", -8f);
        _overlaysView.Open(mode);
        _shopView.SetActiveOverlay(_overlaysView.IsOpen ? _overlaysView.CurrentMode : OverlayMode.None);
    }

    private void ShowTitle()
    {
        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _shopView.ResetSceneState();
        _titleView.Visible = true;
        _shopView.Visible = false;
        _endingView.Visible = false;

        RefreshSaveEntryPoints();
    }

    private void RefreshSaveEntryPoints()
    {
        int totalDays = _session.Data.Config.TotalDays;
        var latest = _saveService.GetMostRecentSlot(totalDays);
        bool canOpenLoad = _saveService.HasAnySlotEntry(totalDays);
        int usableCount = _saveService.GetUsableSaveCount(totalDays);
        string? summary = latest?.Metadata is not null ? $"第 {latest.Metadata.Day} 日" : null;
        string? detailPrimary = latest?.Metadata is not null
            ? $"{GameSaveService.FormatSlotTitle(latest)} · 第 {latest.Metadata.Day} / {latest.Metadata.TotalDays} 日 · {GameSaveService.FormatPhaseLabel(latest.Metadata)}"
            : null;
        string? detailSecondary = latest?.Metadata is not null
            ? $"{ShopTheme.FormatMoney(latest.Metadata.Cash)} · 仓库 {latest.Metadata.StockCount} · 留念 {latest.Metadata.MemorialCount} · {GameSaveService.FormatTimestamp(latest.Metadata.SavedAtUtc)}"
            : null;

        _titleView.SetSaveState(latest is not null, summary, canOpenLoad, usableCount, detailPrimary, detailSecondary);
        _endingView.SetCanLoadSlots(canOpenLoad);
    }

    private void OnStateChanged()
    {
        var phase = _session.State.Phase;

        if (!_suppressAutoSave &&
            _settingsService.Current.AutoSaveDaily &&
            phase == GamePhase.MorningBriefing &&
            _session.State.Day != _lastAutoSavedDay)
        {
            _lastAutoSavedDay = _session.State.Day;
            SaveAutoGame();
        }

        _history.SyncFromSession(_session);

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
                _saveLoadView.Close();
                _titleView.Visible = false;
                _shopView.Visible = false;
                _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
                _endingView.Visible = true;
                _endingView.ShowEnding(_session);
                RefreshSaveEntryPoints();
                break;
        }
    }

    private void SaveAutoGame()
    {
        _saveService.SaveAuto(_session.State, _session.Data.Config.TotalDays);
    }

    private void SaveToManualSlot(int slotIndex)
    {
        if (!CanSaveCurrentPhase()) return;
        var saved = _saveService.SaveManual(slotIndex, _session.State, _session.Data.Config.TotalDays);
        if (saved is not null)
        {
            _saveLoadView.NotifySlotSaved(saved.SlotId);
        }
    }

    private void LoadMostRecentSavedGame()
    {
        var latest = _saveService.GetMostRecentSlot(_session.Data.Config.TotalDays);
        if (latest is not null)
        {
            LoadSaveSlot(latest.SlotId);
        }
    }

    private void LoadSaveSlot(string slotId)
    {
        var loaded = _saveService.LoadSlot(slotId);
        if (loaded is null)
        {
            _saveLoadView.Refresh();
            RefreshSaveEntryPoints();
            return;
        }

        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _shopView.ResetSceneState();
        _history.Clear();
        _lastAutoSavedDay = loaded.Day;
        _session.LoadState(loaded);
    }

    private void DeleteSaveSlot(string slotId)
    {
        _saveService.DeleteSlot(slotId);
        _saveLoadView.Refresh();
    }

    private void CleanupTempRunSaveDir()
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

    private async System.Threading.Tasks.Task RunSmokeTestAndQuit()
    {
        try
        {
            await RunSmokeTestInner();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[SmokeTest] Unhandled exception: {ex}");
            CleanupTempRunSaveDir();
            GetTree().Quit(1);
        }
    }

    private async System.Threading.Tasks.Task RunSmokeTestInner()
    {
        GD.Print("[SmokeTest] Starting new game & UI regression checks inside Godot runtime...");
        await WaitFrames(2);

        int smokeMasterBus = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        if (!AssertCheck(smokeMasterBus >= 0 && AudioServer.IsBusMute(smokeMasterBus), "Master audio bus is muted in smoke mode")) return;

        var (assetsLoaded, assetsExpected) = AssetCatalog.VerifyAllGameAssets(_session.Data);
        if (!AssertCheck(assetsLoaded == assetsExpected, $"Asset count {assetsLoaded}/{assetsExpected}")) return;
        foreach (var expression in new[] { "neutral", "smile", "nervous", "somber", "serious", "surprised" })
        {
            var (texture, key) = AssetCatalog.GetCharacterPortraitWithKey("t3", expression);
            if (!AssertCheck(texture is not null && key == $"t3_{expression}", $"Simin portrait: {expression}")) return;
        }
        var (siminDefault, siminDefaultKey) = AssetCatalog.GetCharacterPortraitWithKey("t3", null);
        if (!AssertCheck(siminDefault is not null && siminDefaultKey == "t3_neutral", "Simin default portrait uses t3_neutral")) return;

        // Verify portrait expression & variant fallback resolution (works cleanly before artist drops in diff PNGs)
        var (liRecTex, liRecKey) = AssetCatalog.GetCharacterPortraitWithKey("neighbor_li_recovered", "smile", "neighbor_li");
        if (!AssertCheck(liRecTex is not null && !string.IsNullOrEmpty(liRecKey), $"Fallback resolution for neighbor_li_recovered (got '{liRecKey}')")) return;
        var (oldmanSmileTex, oldmanSmileKey) = AssetCatalog.GetCharacterPortraitWithKey("oldman", "smile", "oldman");
        if (!AssertCheck(oldmanSmileTex is not null && !string.IsNullOrEmpty(oldmanSmileKey), $"Fallback resolution for oldman_smile (got '{oldmanSmileKey}')")) return;
        foreach (var yyExpr in new[] { "smile", "nervous", "neutral", "serious", "surprised" })
        {
            var (yyTex, yyKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", yyExpr, "t4");
            if (!AssertCheck(yyTex is not null && yyKey == $"t4_{yyExpr}", $"Portrait resolution for t4_{yyExpr} (got '{yyKey}')")) return;
        }
        var (yyDefaultTex, yyDefaultKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", null, "t4");
        if (!AssertCheck(yyDefaultTex is not null && yyDefaultKey == "t4_neutral", $"Default portrait resolution for t4 (got '{yyDefaultKey}')")) return;
        var (yyMissingTex, yyMissingKey) = AssetCatalog.GetCharacterPortraitWithKey("t4", "somber", "t4");
        if (!AssertCheck(yyMissingTex is not null && yyMissingKey == "t4_neutral", $"Missing expression fallback for t4_somber (got '{yyMissingKey}')")) return;

        // Verify Simplified Chinese glyph coverage (specifically '稳' U+7A33 which Hiragino fallback misses)
        if (!AssertCheck(ShopTheme.FontRegular.HasChar('稳'), "FontRegular has glyph '稳'")) return;
        if (!AssertCheck(ShopTheme.FontSemibold.HasChar('稳'), "FontSemibold has glyph '稳'")) return;

        // Verify currency, quote, and commission reason helpers
        if (!AssertCheck(ShopTheme.FormatMoney(-12) == "-¥12", "FormatMoney(-12)")) return;
        if (!AssertCheck(ShopTheme.FormatSignedMoney(-29) == "-¥29", "FormatSignedMoney(-29)")) return;
        if (!AssertCheck(ShopTheme.FormatSignedMoney(0) == "¥0", "FormatSignedMoney(0)")) return;
        if (!AssertCheck(ShopTheme.FormatOutflow(0) == "¥0", "FormatOutflow(0)")) return;
        if (!AssertCheck(ShopTheme.CompactCommissionReason("资金不足，派发委托需要 ¥14。") == "资金不足", "CompactCommissionReason cash")) return;
        if (!AssertCheck(ShopTheme.CompactCommissionReason("缺少原材料「粗布与麻线卷」×1。") == "缺原料", "CompactCommissionReason material")) return;
        if (!AssertCheck(ShopTheme.QuoteSpeech("家里闲着件「铁皮暖水瓶」") == "「家里闲着件『铁皮暖水瓶』」", "QuoteSpeech nested")) return;

        _shopView.InstantTextMode = true;
        _saveService.ClearActiveManualSlot();
        _history.Clear();
        _session.StartNewGame(1995);
        await WaitFrames(2);

        // Open shop WITHOUT reading paper so Visit 1 is Wang Aunt's linear intro node ('start' -> 'father_words')
        _session.OpenShopForToday();
        await WaitFrames(2);

        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(1);
        var overlayCloseBtn = _overlaysView.FindChild("OverlayCloseButton", owned: false) as Button;
        if (!AssertCheck(
                overlayCloseBtn is not null &&
                overlayCloseBtn.TooltipText == "关闭" &&
                overlayCloseBtn.Size.X >= 36f &&
                overlayCloseBtn.Size.Y >= 32f,
                $"OverlaysView has >=36x32 OverlayCloseButton (got {overlayCloseBtn?.Size})")) return;
        _overlaysView.Open(OverlayMode.Commissions);
        _overlaysView.Open(OverlayMode.PaperAndMail);
        _overlaysView.Open(OverlayMode.Ledger);
        _overlaysView.Open(OverlayMode.Backlog);

        // Verify right-click closes non-Settlement overlay via real Viewport.PushInput
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!AssertCheck(!_overlaysView.IsOpen, "Right-click closes overlay")) return;

        // Verify Top HUD & AVG quick icon buttons meet >= 36x32 hit-target and tooltip contracts
        foreach (var hudBtnName in new[] { "InventoryButton", "Commissions", "PaperMailButton", "LedgerButton", "SettingsButton" })
        {
            var hudBtn = _shopView.FindChild(hudBtnName, owned: false) as Button;
            if (!AssertCheck(
                    hudBtn is not null &&
                    !string.IsNullOrWhiteSpace(hudBtn.TooltipText) &&
                    hudBtn.Size.X >= 36f &&
                    hudBtn.Size.Y >= 32f,
                    $"Top HUD icon button {hudBtnName} has tooltip and >=36x32 size (got {hudBtn?.Size})")) return;
        }
        foreach (var quickBtnName in new[] { "QuickLogButton", "QuickAutoButton", "QuickFastButton", "QuickHideButton", "QuickSaveButton" })
        {
            var qBtn = _shopView.FindChild(quickBtnName, owned: false) as Button;
            if (!AssertCheck(
                    qBtn is not null &&
                    !string.IsNullOrWhiteSpace(qBtn.TooltipText) &&
                    qBtn.Size.X >= 36f &&
                    qBtn.Size.Y >= 32f,
                    $"AVG quick icon button {quickBtnName} has tooltip and >=36x32 size (got {qBtn?.Size})")) return;
        }

        // Verify Top HUD telemetry dropdown toggle, Esc collapse (without opening Settings), and click-outside close
        var hudTelemetryToggle = _shopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var hudTelemetryCard = _shopView.FindChild("HudTelemetryCard", owned: false) as Control;
        if (!AssertCheck(
                hudTelemetryToggle is not null &&
                hudTelemetryToggle.Size.X >= 36f &&
                hudTelemetryToggle.Size.Y >= 32f &&
                hudTelemetryCard is not null &&
                !hudTelemetryCard.Visible,
                $"HudTelemetryToggle >=36x32 and HudTelemetryCard initially collapsed (size={hudTelemetryToggle?.Size})")) return;
        hudTelemetryToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(hudTelemetryCard!.Visible, "HudTelemetryToggle opens HudTelemetryCard")) return;
        PushKeyPress(Key.Escape);
        await WaitFrames(1);
        if (!AssertCheck(!hudTelemetryCard.Visible && !_settingsView.IsOpen, "Esc closes HudTelemetryCard without opening Settings")) return;
        hudTelemetryToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(hudTelemetryCard.Visible, "HudTelemetryToggle re-opens HudTelemetryCard")) return;
        PushMouseClick(new Vector2(640, 360), MouseButton.Left);
        await WaitFrames(1);
        if (!AssertCheck(!hudTelemetryCard.Visible, "Click-outside closes HudTelemetryCard")) return;

        // Verify AVG stage right-click HIDE pauses Skip auto-advance while hidden, and left-click restores UI
        if (!AssertCheck(!_shopView.IsUiHidden, "UI initially visible")) return;
        _shopView.SetSkipForTest(true);
        PushMouseClick(new Vector2(640, 220), MouseButton.Right);
        if (!AssertCheck(_shopView.IsUiHidden, "Right-click on stage hides UI")) return;
        await WaitFrames(12);
        if (!AssertCheck(_session.ActiveDialogue?.CurrentNode.Id == "start", "Skip mode must pause while UI is hidden")) return;
        _shopView.SetSkipForTest(false);
        PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!AssertCheck(!_shopView.IsUiHidden, "Left-click on stage restores hidden UI")) return;
        var storyAvgWin = _shopView.FindChild("AvgDialogueWindow", owned: false) as Control;
        if (!AssertCheck(storyAvgWin is not null && storyAvgWin.Visible, "StoryDialogue has visible AvgDialogueWindow")) return;
        PushMouseClick(_shopView.AvgWindowGlobalRect.GetCenter(), MouseButton.Right);
        if (!AssertCheck(_shopView.IsUiHidden, "Right-click on AvgDialogueWindow hides UI during StoryDialogue")) return;
        PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!AssertCheck(!_shopView.IsUiHidden, "Left-click restores hidden UI after AvgDialogueWindow right-click")) return;

        // Verify clicking a quick button ('QuickLogButton' -> right-click close) does not hijack Key.Space via sticky GUI focus
        var quickLogBtn = _shopView.FindChild("QuickLogButton", owned: false) as Button;
        if (!AssertCheck(quickLogBtn is not null, "ShopView has QuickLogButton")) return;
        if (DisplayServer.GetName() != "headless")
        {
            PushMouseClick(quickLogBtn!.GetGlobalRect().GetCenter(), MouseButton.Left);
            if (!AssertCheck(_overlaysView.IsOpen && _overlaysView.CurrentMode == OverlayMode.Backlog, "Click QuickLogButton opens Backlog")) return;
            PushMouseClick(new Vector2(640, 360), MouseButton.Right);
            if (!AssertCheck(!_overlaysView.IsOpen, "Right-click closes Backlog")) return;
        }
        var nodeBeforeSpace = _session.ActiveDialogue?.CurrentNode.Id;
        var exprBeforeSpace = _shopView.CurrentPortraitExpression;
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Space, Pressed = true });
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Space, Pressed = false });
        var nodeAfterSpace = _session.ActiveDialogue?.CurrentNode.Id;
        var exprAfterSpace = _shopView.CurrentPortraitExpression;
        if (!AssertCheck(nodeBeforeSpace == "start" && nodeAfterSpace == "father_words", $"Key.Space advances linear dialogue without sticky button focus ({nodeBeforeSpace} -> {nodeAfterSpace})")) return;
        if (!AssertCheck(exprBeforeSpace == "warm" && exprAfterSpace == "smile", $"Expression tracks dialogue nodes ({exprBeforeSpace} -> {exprAfterSpace})")) return;
        if (!AssertCheck(!_overlaysView.IsOpen, "Key.Space did not re-open Backlog")) return;

        // Verify mouse wheel up on stage opens Backlog, and right-click closes it
        PushMouseClick(new Vector2(640, 220), MouseButton.WheelUp);
        if (!AssertCheck(_overlaysView.IsOpen && _overlaysView.CurrentMode == OverlayMode.Backlog, "WheelUp on stage opens Backlog")) return;
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!AssertCheck(!_overlaysView.IsOpen, "Right-click closes Backlog")) return;

        // Verify branching choices step character to left stage (>=24px clear gap) and click-select cleanly
        await WaitFrames(2);
        var charRect = _shopView.CharacterStageGlobalRect;
        var choiceRect = _shopView.ChoiceOverlayGlobalRect;
        if (!AssertCheck(_shopView.RenderedChoiceCount == 2, $"Expected 2 choices on father_words, got {_shopView.RenderedChoiceCount}")) return;
        if (!AssertCheck(charRect.End.X + 20f <= choiceRect.Position.X, $"Expected >=20px stage/choice clearance, got {charRect.End.X} vs {choiceRect.Position.X}")) return;

        // Click (windowed) or press Key1 (headless dummy DisplayServer) on choice 0 and verify stage return + left-click advance
        var c0Center = _shopView.GetChoiceBannerCenter(0);
        if (DisplayServer.GetName() == "headless")
        {
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Key1, Pressed = true });
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Key1, Pressed = false });
        }
        else
        {
            PushMouseClick(c0Center, MouseButton.Left);
        }
        await WaitFrames(2);
        if (!AssertCheck(_session.ActiveDialogue?.CurrentNode.Id == "reply_pragmatic", $"Select choice 0 -> reply_pragmatic (got {_session.ActiveDialogue?.CurrentNode.Id})")) return;
        if (!AssertCheck(_shopView.CharacterStageGlobalRect.Position.X >= 400f, "Character returns to center stage on linear reply")) return;
        PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!AssertCheck(_session.State.CurrentCustomerIndex == 1, $"Stage left-click completes terminal reply_pragmatic -> next customer (got idx={_session.State.CurrentCustomerIndex})")) return;

        // Verify mid-dialogue Commission overlay live choice availability flip + stage anchor preservation
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 20;
        _session.OpenShopForToday();
        await WaitFrames(2);
        if (!AssertCheck(_shopView.GetRenderedChoiceTexts().Contains("-¥14"), "Choice 0 initially shows '-¥14' at Cash=20")) return;
        _overlaysView.Open(OverlayMode.Commissions);
        var commFlip = _session.StartCommission("comm_cloth_shoes"); // -¥14 -> Cash=6
        if (!AssertCheck(commFlip.Success && _session.State.Cash == 6, "Mid-dialogue commission start")) return;
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        await WaitFrames(2);
        if (!AssertCheck(!_overlaysView.IsOpen && !_shopView.IsUiHidden, "Right-click closes mid-dialogue overlay without hiding stage UI")) return;
        if (!AssertCheck(_shopView.CharacterStageGlobalRect.Position.X <= 145f, $"Character stays anchored on left stage ({_shopView.CharacterStageGlobalRect.Position.X})")) return;
        if (!AssertCheck(_shopView.GetRenderedChoiceTexts().Contains("需现金 ¥14"), "Choice 0 live-flips to '需现金 ¥14' after spending cash")) return;

        // Check the nameplate on Simin's first exchange, narration unwrap, and snack-order commission flow.
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "smoke_narration",
                CustomerId = "customer_simin",
                DisplayName = "余思敏",
                PortraitKey = "t3",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq3_simin_first"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.State.ActiveDialogueNodeId = "start";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        var nameplate = (PanelContainer)_shopView.FindChild("SpeakerNameplate", owned: false);
        var speakerName = (Label)nameplate.FindChild("SpeakerName", owned: false);
        var plateLuminance = ((StyleBoxFlat)nameplate.GetThemeStylebox("panel")).BgColor.SrgbToLinear().Luminance;
        bool CanReadSpeaker(string expected) =>
            speakerName.IsVisibleInTree() && speakerName.Text == expected &&
            (speakerName.GetThemeColor("font_color").SrgbToLinear().Luminance + 0.05f) / (plateLuminance + 0.05f) >= 4.5f;
        if (!AssertCheck(CanReadSpeaker("小女孩"), "Simin's first line shows the unnamed girl label with readable contrast")) return;
        _session.AdvanceDialogue();
        await WaitFrames(2);
        if (!AssertCheck(CanReadSpeaker("阿林"), "The reply switches to a readable protagonist name")) return;

        _session.State.TodayQueue[0].DialogueId = "sq3_simin_money";
        _session.State.ActiveDialogueNodeId = "banknote";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        if (!AssertCheck(_shopView.CurrentPortraitTextureKey == "t3_neutral", "Simin banknote scene resolves its authored pose")) return;
        if (!AssertCheck(!_shopView.IsNameplateVisible, "Pure-narration AVG node hides speaker nameplate")) return;
        if (!AssertCheck(_history.Entries.Last().Speaker == "旁白" && !_history.Entries.Last().Text.Contains('（'), "Backlog records pure narration without outer parentheses")) return;
        _session.AdvanceDialogue(); // silence
        _session.AdvanceDialogue(); // asks her name
        _session.AdvanceDialogue(); // she introduces herself
        await WaitFrames(2);
        if (!AssertCheck(CanReadSpeaker("余思敏"), "Simin's introduction restores the nameplate and displays her full name")) return;

        _session.State.Cash = 200;
        _session.State.TodayQueue[0].DialogueId = "sq3_simin_shop";
        _session.State.TodayQueue[0].ScheduledEventId = "sq3_simin_shop";
        _session.State.ActiveDialogueNodeId = "supplier";
        _session.LoadState(_session.State);
        _session.AdvanceDialogue();
        await WaitFrames(2);
        if (!AssertCheck(_shopView.GetRenderedChoiceTexts().Contains("-¥2"), "Snack order displays its commission fee")) return;
        if (DisplayServer.GetName() == "headless")
        {
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Key1, Pressed = true });
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Key1, Pressed = false });
        }
        else
        {
            PushMouseClick(_shopView.GetChoiceBannerCenter(0), MouseButton.Left);
        }
        await WaitFrames(2);
        if (!AssertCheck(_session.State.ActiveCommissions.Any(order =>
            order.RecipeId == "comm_snack_order" && order.DueDay == _session.State.Day + 1 && !order.Claimed),
            "Snack order button places a commission due the following morning")) return;
        if (!AssertCheck(_session.Economy.GetItemCount(_session.State, "lollipop") == 0, "Snack order does not grant immediate stock")) return;
        _session.ProceedFromSettlement();
        if (!AssertCheck(_session.Economy.GetItemCount(_session.State, "lollipop") == 2, "Snack order delivers before opening")) return;

        // Verify disabled choice banners (sq1_oldman_regular with low cash & empty stock) have zero parenthetical clutter
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 8;
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();
        _session.OpenShopForToday();
        await WaitFrames(2);
        var renderedChoiceLabels = _shopView.GetRenderedChoiceTexts();
        if (!AssertCheck(_shopView.RenderedChoiceCount == 3, $"Expected 3 choices on Day 2 oldman, got {_shopView.RenderedChoiceCount}")) return;
        if (!AssertCheck(renderedChoiceLabels.Contains("需现金 ¥14"), $"Expected '需现金 ¥14' tag, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;
        if (!AssertCheck(renderedChoiceLabels.Contains("无现货"), $"Expected '无现货' tag, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;
        if (!AssertCheck(renderedChoiceLabels.All(t => !t.Contains('(') && !t.Contains('（')), $"Expected zero parentheses in choice labels, got [{string.Join(" | ", renderedChoiceLabels)}]")) return;

        // Verify multi-line wrapped choice banner height (>58px), fullwidth legacy parenthetical stripping, and 6-choice scroll containment
        _session.Data.Dialogues["smoke_wrap_test"] = new Shopkeeper.Core.Models.DialogueGraphDef
        {
            Id = "smoke_wrap_test",
            EntryNodeId = "start",
            Nodes = new Dictionary<string, Shopkeeper.Core.Models.DialogueNodeDef>
            {
                ["start"] = new()
                {
                    Id = "start",
                    Speaker = "周老伯",
                    PortraitKey = "oldman",
                    Text = "多行选项高度自适应与溢出保护测试。",
                    Choices = new List<Shopkeeper.Core.Models.DialogueChoiceDef>
                    {
                        new()
                        {
                            Text = "先把老伯带来的旧版连环画收进柜台抽屉妥善保管，顺手再泡上一壶刚烧开的茉莉花茶请他慢慢歇脚叙旧 （花 ¥14）",
                            RequireMinCash = 14,
                            Actions = new List<Shopkeeper.Core.Models.DialogueActionDef>
                            {
                                new() { Type = Shopkeeper.Core.Models.DialogueActionType.AdjustCash, Amount = -14 }
                            }
                        }
                    }
                },
                ["six"] = new()
                {
                    Id = "six",
                    Speaker = "周老伯",
                    PortraitKey = "oldman",
                    Text = "六选项溢出滚动容器测试。",
                    Choices = Enumerable.Range(1, 6).Select(idx => new Shopkeeper.Core.Models.DialogueChoiceDef
                    {
                        Text = $"第{idx}项测试分支：先把老伯带来的旧物件仔细擦拭登记入库，再请他在柜台边喝杯热茶慢慢叙旧 (花 ¥14)"
                    }).ToList()
                }
            }
        };
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "smoke_wrap",
                CustomerId = "customer_oldman",
                DisplayName = "周老伯",
                PortraitKey = "oldman",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "smoke_wrap_test"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.LoadState(_session.State);
        await WaitFrames(2);
        var wrapTexts = _shopView.GetRenderedChoiceTexts();
        int bannerHeightPx = (int)Math.Round(_shopView.GetChoiceBannerRect(0).Size.Y);
        if (!AssertCheck(bannerHeightPx >= 58, $"Expected 2-line choice banner height >= 58px (1-line is 44px), got {bannerHeightPx}px")) return;
        if (!AssertCheck(wrapTexts.All(t => !t.Contains('(') && !t.Contains('（')), $"Expected fullwidth legacy parenthetical stripped, got [{string.Join(" | ", wrapTexts)}]")) return;

        _session.State.ActiveDialogueNodeId = "six";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        var vpRect = _shopView.ChoiceViewportGlobalRect;
        if (!AssertCheck(vpRect.Position.Y >= 100f && vpRect.End.Y <= 468f, $"Expected 6-choice viewport contained within Y=104..464, got {vpRect.Position.Y}..{vpRect.End.Y}")) return;

        // Verify Settings page: audio buses, entry points, Esc/right-click layering, live settings effects, and Return-to-Title confirmation
        if (!AssertCheck(AudioServer.GetBusIndex(GameSettingsService.BgmBusName) >= 0, "BGM audio bus registered")) return;
        if (!AssertCheck(AudioServer.GetBusIndex(GameSettingsService.SfxBusName) >= 0, "SFX audio bus registered")) return;

        var shopSettingsBtn = _shopView.FindChild("SettingsButton", owned: false) as Button;
        if (!AssertCheck(shopSettingsBtn is not null, "ShopView Top HUD has SettingsButton")) return;
        var titleSettingsBtn = _titleView.FindChild("SettingsButton", owned: false) as Button;
        if (!AssertCheck(titleSettingsBtn is not null, "TitleView has SettingsButton")) return;
        var endingSettingsBtn = _endingView.FindChild("SettingsButton", owned: false) as Button;
        if (!AssertCheck(endingSettingsBtn is not null, "EndingView has SettingsButton")) return;

        // Esc closes non-Settlement overlay first without opening Settings, then second Esc opens Settings
        _overlaysView.Open(OverlayMode.Inventory);
        PushKeyPress(Key.Escape);
        if (!AssertCheck(!_overlaysView.IsOpen && !_settingsView.IsOpen, "Esc closes Inventory overlay without opening Settings")) return;
        PushKeyPress(Key.Escape);
        if (!AssertCheck(_settingsView.IsOpen && _settingsView.CurrentContext == SettingsContext.InGame, "Esc in ShopView opens InGame Settings")) return;
        await WaitFrames(1);
        var settingsCloseBtn = _settingsView.FindChild("SettingsCloseButton", owned: false) as Button;
        if (!AssertCheck(
                settingsCloseBtn is not null &&
                settingsCloseBtn.TooltipText == "关闭" &&
                settingsCloseBtn.Size.X >= 36f &&
                settingsCloseBtn.Size.Y >= 32f,
                $"SettingsView has >=36x32 SettingsCloseButton (got {settingsCloseBtn?.Size})")) return;

        // Right-click closes Settings without hiding ShopView UI
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!AssertCheck(!_settingsView.IsOpen && !_shopView.IsUiHidden, "Right-click closes Settings without hiding stage UI")) return;

        // Live audio & dialogue settings application + ResetToDefaults
        _settingsService.Update(s =>
        {
            s.MasterVolume = 0;
            s.BgmVolume = 50;
            s.DialogueFontSize = DialogueFontSizePreset.Large;
            s.AutoSaveDaily = false;
        });
        int masterIdx = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        int bgmIdx = AudioServer.GetBusIndex(GameSettingsService.BgmBusName);
        if (!AssertCheck(AudioServer.IsBusMute(masterIdx), "MasterVolume=0 mutes Master bus")) return;
        if (!AssertCheck(!AudioServer.IsBusMute(bgmIdx) && AudioServer.GetBusVolumeDb(bgmIdx) < -5.5f, "BgmVolume=50 attenuates BGM bus dB")) return;
        if (!AssertCheck(_shopView.CurrentDialogueFontSizePx == 23, $"Large dialogue font size applied (got {_shopView.CurrentDialogueFontSizePx})")) return;
        _settingsService.ResetToDefaults();
        if (!AssertCheck(!AudioServer.IsBusMute(masterIdx) && _shopView.CurrentDialogueFontSizePx == 20 && _settingsService.Current.AutoSaveDaily, "ResetToDefaults restores audio, font size, and auto-save")) return;
        MuteMasterBus();

        // Esc opens Settings over ClosingSettlement, closes back to Settlement, and two-click ReturnToTitle returns cleanly to TitleView
        _overlaysView.Open(OverlayMode.Settlement);
        PushKeyPress(Key.Escape);
        if (!AssertCheck(_settingsView.IsOpen && _overlaysView.CurrentMode == OverlayMode.Settlement, "Esc opens Settings above Settlement")) return;
        var returnTitleBtn = _settingsView.FindChild("SettingsReturnTitleButton", owned: false) as Button;
        if (!AssertCheck(returnTitleBtn is not null, "SettingsView has SettingsReturnTitleButton")) return;
        returnTitleBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_settingsView.IsOpen && returnTitleBtn.Text == "确认返回" && !_titleView.Visible, "First ReturnToTitle click arms confirmation")) return;
        returnTitleBtn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(!_settingsView.IsOpen && !_overlaysView.IsOpen && _titleView.Visible && !_shopView.Visible, "Second ReturnToTitle click returns to Title and force-closes Settlement")) return;

        // TitleView settings entry point + Esc close
        titleSettingsBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_settingsView.IsOpen && _settingsView.CurrentContext == SettingsContext.Title, "TitleView SettingsButton opens Title Settings")) return;
        PushKeyPress(Key.Escape);
        if (!AssertCheck(!_settingsView.IsOpen && _titleView.Visible, "Esc closes Title Settings")) return;

        // EndingView settings entry point + Esc close
        _titleView.Visible = false;
        _endingView.Visible = true;
        endingSettingsBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_settingsView.IsOpen && _settingsView.CurrentContext == SettingsContext.Ending, "EndingView SettingsButton opens Ending Settings")) return;
        PushKeyPress(Key.Escape);
        if (!AssertCheck(!_settingsView.IsOpen && _endingView.Visible, "Esc closes Ending Settings")) return;

        // Verify Multi-Slot Save/Load UI, overwrite/delete confirmations, auto-save isolation, and cross-slot restore
        _endingView.Visible = false;
        ShowTitle();
        var titleContinueBtn = _titleView.FindChild("ContinueButton", owned: false) as Button;
        var titleLoadBtn = _titleView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!AssertCheck(titleContinueBtn is not null && titleContinueBtn.Disabled, "Title ContinueButton disabled when no saves exist")) return;
        if (!AssertCheck(titleLoadBtn is not null && titleLoadBtn.Disabled, "Title LoadSlotsButton disabled when no saves exist")) return;

        // Start a run, save Day 2 Morning into slot 1, advance to Day 4 Cash=310 into slot 2, plus auto-save on Day 3
        _saveService.ClearActiveManualSlot();
        _history.Clear();
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 188;
        _shopView.Refresh();
        await WaitFrames(1);

        var morningSaveBtn = _shopView.FindChild("MorningSaveButton", owned: false) as Button;
        if (!AssertCheck(morningSaveBtn is not null, "ShopView has MorningSaveButton")) return;
        morningSaveBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveLoadView.IsOpen && _saveLoadView.CurrentMode == SaveLoadMode.Save, "MorningSaveButton opens SaveLoadView in Save mode")) return;
        await WaitFrames(1);
        var saveLoadCloseBtn = _saveLoadView.FindChild("SaveLoadCloseButton", owned: false) as Button;
        if (!AssertCheck(
                saveLoadCloseBtn is not null &&
                saveLoadCloseBtn.TooltipText == "关闭" &&
                saveLoadCloseBtn.Size.X >= 36f &&
                saveLoadCloseBtn.Size.Y >= 32f,
                $"SaveLoadView has >=36x32 SaveLoadCloseButton (got {saveLoadCloseBtn?.Size})")) return;

        var slot1Action = _saveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!AssertCheck(slot1Action is not null && slot1Action.Text == "存入", "Empty manual slot 1 shows '存入'")) return;
        slot1Action!.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1AfterSave = _saveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!AssertCheck(slot1AfterSave is not null && slot1AfterSave.Text == "已存档", "Saving to empty slot 1 flashes '已存档'")) return;

        // Overwrite confirmation on occupied slot 1
        _session.State.Day = 3;
        _session.State.Cash = 222;
        slot1AfterSave!.EmitSignal(BaseButton.SignalName.Pressed);
        var slot1Armed = _saveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!AssertCheck(slot1Armed is not null && slot1Armed.Text == "确认覆盖", "First click on occupied slot arms '确认覆盖'")) return;
        slot1Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveService.LoadSlot("slot_1")?.Cash == 222, "Second click overwrites slot 1")) return;

        // Save distinct state into slot 2 and auto-save into auto slot
        _session.State.Day = 6;
        _session.State.Cash = 345;
        var slot2Action = _saveLoadView.FindChild("ManualSlotActionButton_2", owned: false) as Button;
        slot2Action!.EmitSignal(BaseButton.SignalName.Pressed);
        _saveService.SaveAuto(new GameState { Day = 4, Cash = 260, Phase = GamePhase.MorningBriefing }, _session.Data.Config.TotalDays);

        // Right-click closes SaveLoadView without hiding ShopView UI
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!AssertCheck(!_saveLoadView.IsOpen && !_shopView.IsUiHidden, "Right-click closes SaveLoadView without hiding ShopView")) return;

        // SettingsView InGame Save/Load buttons open SaveLoadView cleanly
        OpenInGameSettings();
        var settingsLoadBtn = _settingsView.FindChild("SettingsLoadButton", owned: false) as Button;
        if (!AssertCheck(settingsLoadBtn is not null && !settingsLoadBtn.Disabled, "SettingsView has enabled SettingsLoadButton")) return;
        settingsLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(!_settingsView.IsOpen && _saveLoadView.IsOpen && _saveLoadView.CurrentMode == SaveLoadMode.Load, "SettingsLoadButton switches cleanly to SaveLoadView Load mode")) return;

        // In-game load requires two-click confirmation and restores slot 1 state (Day 3, Cash 222)
        var loadSlot1Btn = _saveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!AssertCheck(loadSlot1Btn is not null && loadSlot1Btn.Text == "读取", "Occupied slot 1 in Load mode shows '读取'")) return;
        loadSlot1Btn!.EmitSignal(BaseButton.SignalName.Pressed);
        var loadSlot1Armed = _saveLoadView.FindChild("ManualSlotActionButton_1", owned: false) as Button;
        if (!AssertCheck(_saveLoadView.IsOpen && loadSlot1Armed is not null && loadSlot1Armed.Text == "确认读取", "In-game load arms '确认读取'")) return;
        loadSlot1Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(!_saveLoadView.IsOpen && _session.State.Day == 3 && _session.State.Cash == 222, $"Confirming in-game load restores slot 1 (got Day={_session.State.Day}, Cash={_session.State.Cash})")) return;

        // TitleView Continue & LoadSlots enabled, compact Continue tag + detail toggle, delete slot 2, and single-click load from Title
        ShowTitle();
        await WaitFrames(1);
        if (!AssertCheck(!titleContinueBtn!.Disabled && !titleLoadBtn!.Disabled, "Title Continue and LoadSlots enabled with saved slots")) return;
        var titleContinueMetaLbl = FindFirstLabel(titleContinueBtn, l => l.Text.StartsWith("第 ", StringComparison.Ordinal));
        if (!AssertCheck(titleContinueMetaLbl is not null, "Title ContinueButton has metadata label")) return;
        if (!await AssertHeldPointerReentryContrast(
                titleContinueBtn,
                () => titleContinueMetaLbl!.GetThemeColor("font_color"),
                Colors.White,
                ShopTheme.InkSecondary,
                "TitleView.ContinueButton")) return;
        var titleLoadMetaLbl = FindFirstLabel(titleLoadBtn!, l => int.TryParse(l.Text, out _));
        if (!AssertCheck(titleLoadMetaLbl is not null, "Title LoadSlotsButton has count label")) return;
        if (!await AssertHeldPointerReentryContrast(
                titleLoadBtn!,
                () => titleLoadMetaLbl!.GetThemeColor("font_color"),
                Colors.White,
                ShopTheme.InkSecondary,
                "TitleView.LoadSlotsButton")) return;
        var titleContinueLabels = CollectControlTexts(titleContinueBtn);
        if (!AssertCheck(!titleContinueLabels.Any(t => t.Contains('¥') || t.Contains("存档")),
                $"ContinueButton meta remains uncluttered (got [{string.Join(" | ", titleContinueLabels)}])")) return;
        var titleDetailToggle = _titleView.FindChild("TitleContinueDetailToggle", owned: false) as Button;
        var titleDetailBox = _titleView.FindChild("TitleContinueDetailBox", owned: false) as Control;
        if (!AssertCheck(
                titleDetailToggle is not null &&
                titleDetailToggle.Visible &&
                titleDetailToggle.Size.X >= 36f &&
                titleDetailToggle.Size.Y >= 32f &&
                titleDetailBox is not null &&
                !titleDetailBox.Visible,
                $"TitleContinueDetailToggle >=36x32 and TitleContinueDetailBox initially collapsed (size={titleDetailToggle?.Size})")) return;
        titleDetailToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(titleDetailBox!.Visible, "TitleContinueDetailToggle expands TitleContinueDetailBox")) return;
        PushKeyPress(Key.Escape);
        await WaitFrames(1);
        if (!AssertCheck(!titleDetailBox.Visible && !_settingsView.IsOpen, "Esc collapses TitleContinueDetailBox without opening Settings")) return;
        titleDetailToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(titleDetailBox.Visible, "TitleContinueDetailToggle re-expands TitleContinueDetailBox")) return;
        titleDetailToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(!titleDetailBox.Visible, "Re-clicking TitleContinueDetailToggle collapses TitleContinueDetailBox")) return;
        titleLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveLoadView.IsOpen && _saveLoadView.CurrentMode == SaveLoadMode.Load && _saveLoadView.CurrentContext == SaveLoadContext.Title, "Title LoadSlotsButton opens SaveLoadView in Title Load mode")) return;

        var deleteSlot2Btn = _saveLoadView.FindChild("ManualSlotDeleteButton_2", owned: false) as Button;
        if (!AssertCheck(deleteSlot2Btn is not null && deleteSlot2Btn.Text == "删除", "Slot 2 has Delete button")) return;
        deleteSlot2Btn!.EmitSignal(BaseButton.SignalName.Pressed);
        var deleteSlot2Armed = _saveLoadView.FindChild("ManualSlotDeleteButton_2", owned: false) as Button;
        if (!AssertCheck(deleteSlot2Armed is not null && deleteSlot2Armed.Text == "确认删除", "First Delete click arms '确认删除'")) return;
        deleteSlot2Armed!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveService.LoadSlot("slot_2") is null, "Second Delete click deletes slot 2")) return;

        // Single-click load Auto slot from Title
        var autoLoadBtn = _saveLoadView.FindChild("AutoSaveLoadButton", owned: false) as Button;
        if (!AssertCheck(autoLoadBtn is not null && autoLoadBtn.Text == "读取", "AutoSave slot shows Load button in Title Load mode")) return;
        autoLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(!_saveLoadView.IsOpen && _shopView.Visible && _session.State.Day == 4 && _session.State.Cash == 260, $"Single-click Title load restores auto slot (got Day={_session.State.Day}, Cash={_session.State.Cash})")) return;

        // EndingView LoadSlotsButton opens SaveLoadView and Esc closes it
        _shopView.Visible = false;
        _endingView.Visible = true;
        RefreshSaveEntryPoints();
        var endingLoadBtn = _endingView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!AssertCheck(endingLoadBtn is not null && !endingLoadBtn.Disabled, "EndingView has enabled LoadSlotsButton")) return;
        endingLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveLoadView.IsOpen && _saveLoadView.CurrentContext == SaveLoadContext.Ending, "EndingView LoadSlotsButton opens SaveLoadView in Ending context")) return;
        PushKeyPress(Key.Escape);
        if (!AssertCheck(!_saveLoadView.IsOpen && _endingView.Visible, "Esc closes Ending SaveLoadView")) return;

        // EndingView folded drawers (Epilogues + Memorials) and Esc collapse
        _session.StartNewGame(1995);
        _session.State.Day = 20;
        _session.State.Cash = 328;
        _session.State.Phase = GamePhase.GoodEnding;
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.Story.SetFlag("sq1_completed", 1);
        _session.State.Story.SetFlag("sq2_got_radio", 1);
        _session.State.Story.SetFlag("sq3_essay_received", 1);
        _session.State.Story.SetFlag("sq4_toy_sales", 4);
        _session.State.Story.SetFlag("sq4_completed", 1);
        _session.State.Story.SetFlag("sq5_chats", 3);
        _shopView.Visible = false;
        _endingView.Visible = true;
        _endingView.ShowEnding(_session);
        await WaitFrames(1);
        var endingEpilogueToggle = _endingView.FindChild("EndingEpilogueToggle", owned: false) as Button;
        var endingMemorialToggle = _endingView.FindChild("EndingMemorialToggle", owned: false) as Button;
        var endingEpilogueDrawer = _endingView.FindChild("EndingEpilogueDrawer", owned: false) as Control;
        var endingMemorialDrawer = _endingView.FindChild("EndingMemorialSection", owned: false) as Control;
        if (!AssertCheck(
                endingEpilogueToggle is not null && endingEpilogueToggle.Visible && endingEpilogueToggle.Size.Y >= 32f &&
                endingMemorialToggle is not null && endingMemorialToggle.Visible && endingMemorialToggle.Size.Y >= 32f &&
                endingEpilogueDrawer is not null && !endingEpilogueDrawer.Visible &&
                endingMemorialDrawer is not null && !endingMemorialDrawer.Visible,
                "Ending toggles >=32px and epilogue/memorial drawers collapsed by default")) return;
        endingEpilogueToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        endingMemorialToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(endingEpilogueDrawer!.Visible && endingMemorialDrawer!.Visible, "Ending toggles expand epilogue and memorial drawers")) return;
        PushKeyPress(Key.Escape);
        await WaitFrames(1);
        if (!AssertCheck(!endingEpilogueDrawer!.Visible && !endingMemorialDrawer!.Visible && !_settingsView.IsOpen, "Esc collapses Ending drawers without opening Settings")) return;

        // OverlaysView sibling folding: PaperAndMail read-letter accordion & Ledger inline daily breakdown
        _endingView.Visible = false;
        _shopView.Visible = true;
        _session.StartNewGame(1995);
        _session.State.Day = 5;
        _session.State.Story.ReadMailIds.Add("mail_father_day1");
        _session.State.Story.ClaimedMailAttachments.Add("mail_father_day1");
        _session.State.LedgerHistory.Add(new DailyLedger
        {
            Day = 1,
            StartingCash = 150,
            SalesIncome = 42,
            PurchaseExpense = 18,
            CommissionExpense = 14,
            UtilityCost = 25,
            OtherDelta = 0,
            EndingCash = 135,
            CustomersServed = 5,
            TradesCompleted = 3
        });
        _overlaysView.Open(OverlayMode.PaperAndMail);
        await WaitFrames(1);
        var pendingDay5Btn = _overlaysView.FindChild("MailActionButton_mail_father_day5", owned: false) as Button;
        var readDay1Header = _overlaysView.FindChild("MailAccordionHeader_mail_father_day1", owned: false) as Button;
        var readDay1Body = _overlaysView.FindChild("MailAccordionBody_mail_father_day1", owned: false) as Control;
        if (!AssertCheck(
                pendingDay5Btn is not null &&
                readDay1Header is not null && readDay1Header.Size.Y >= 32f &&
                readDay1Body is not null && !readDay1Body.Visible,
                "PaperAndMail keeps unread Day-5 letter expanded and collapses read Day-1 letter")) return;
        readDay1Header!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(readDay1Body!.Visible, "Clicking MailAccordionHeader expands read letter body")) return;
        readDay1Header.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(!readDay1Body.Visible, "Re-clicking MailAccordionHeader collapses read letter body")) return;

        _overlaysView.Open(OverlayMode.Ledger);
        await WaitFrames(1);
        var ledgerDay1Row = _overlaysView.FindChild("LedgerDayRow_1", owned: false) as Button;
        var ledgerDay1Detail = _overlaysView.FindChild("LedgerDayDetail_1", owned: false) as Control;
        if (!AssertCheck(
                ledgerDay1Row is not null && ledgerDay1Row.Size.Y >= 32f &&
                ledgerDay1Detail is not null && !ledgerDay1Detail.Visible,
                "LedgerDayRow_1 >=32px and LedgerDayDetail_1 initially collapsed")) return;
        var ledgerDay1DeltaLbl = FindFirstLabel(ledgerDay1Row!, l => l.Text == "-¥15");
        if (!AssertCheck(ledgerDay1DeltaLbl is not null, "LedgerDayRow_1 has negative delta label '-¥15'")) return;
        if (!await AssertHeldPointerReentryContrast(
                ledgerDay1Row!,
                () => ledgerDay1DeltaLbl!.GetThemeColor("font_color"),
                ShopTheme.Ink,
                ShopTheme.DangerInk,
                "OverlaysView.LedgerDayRow_1")) return;
        ledgerDay1Row!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(ledgerDay1Detail!.Visible, "Clicking LedgerDayRow_1 expands inline daily breakdown")) return;
        ledgerDay1Row.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(!ledgerDay1Detail.Visible, "Re-clicking LedgerDayRow_1 collapses inline daily breakdown")) return;
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        // Verify Finite Grid Warehouse, 1-Slot Counter, Two-Step Sell Consistency Check, Drag-and-Drop, and Trash Bin
        if (!await RunWarehouseAndCounterSmokeChecks()) return;

        GD.Print($"[SmokeTest] PASS! Day={_session.State.Day}, Cash={_session.State.Cash}, Queue={_session.State.TodayQueue.Count}, ItemsLoaded={_session.Data.Items.Count}, AssetsLoaded={assetsLoaded}/{assetsExpected}");
        CleanupTempRunSaveDir();
        GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task<bool> RunWarehouseAndCounterSmokeChecks()
    {
        _endingView.Visible = false;
        _titleView.Visible = false;
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _saveLoadView.Close();
        _settingsView.Close();
        _shopView.Visible = true;

        _session.StartNewGame(1995);
        _session.State.Story.SetFlag("main_opening_done", 1);
        _session.State.Cash = 200;
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();

        // Place all four footprints: 2x2, 1x2, 2x1, 1x1
        var add2x2 = _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "working_radio", out var radioItem, 0, 0);
        var add1x2 = _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "thermos", out var thermosItem, 3, 0);
        var add2x1 = _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "flashlight", out var flashItem, 0, 3);
        var add1x1 = _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "enamel_mug", out var mugItem, 4, 3);
        if (!AssertCheck(add2x2.Success && add1x2.Success && add2x1.Success && add1x1.Success, "Seed 2x2, 1x2, 2x1, 1x1 items into warehouse")) return false;
        if (!AssertCheck(radioItem!.Width == 2 && radioItem.Height == 2 &&
                         thermosItem!.Width == 1 && thermosItem.Height == 2 &&
                         flashItem!.Width == 2 && flashItem.Height == 1 &&
                         mugItem!.Width == 1 && mugItem.Height == 1, "All 4 footprints verified in GameState")) return false;

        // Visit 0: Customer sells milk_candy (1x1) -> player buys -> appears on Counter
        // Visit 1: Customer sells comic_book (1x1) -> counter occupied blocks buy until counter cleared
        // Visit 2: Customer buys thermos (1x2) -> 2-step drag + sell with mismatch rejection then match success
        _session.State.Phase = GamePhase.CustomerServe;
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "smoke_buy_1",
                CustomerId = "npc_male_001",
                DisplayName = "张叔",
                PortraitKey = "npc_male_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "milk_candy",
                Greeting = "这盒奶糖你收不收？"
            },
            new()
            {
                VisitId = "smoke_buy_2",
                CustomerId = "npc_female_001",
                DisplayName = "王婶",
                PortraitKey = "npc_female_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "comic_book",
                Greeting = "这本小人书拿来换点零钱。"
            },
            new()
            {
                VisitId = "smoke_sell_1",
                CustomerId = "npc_male_002",
                DisplayName = "赵哥",
                PortraitKey = "npc_male_002",
                Kind = VisitKind.TradeBuyFromShop,
                RequestItemId = "thermos",
                Greeting = "想买个铁皮暖水瓶。"
            },
            new()
            {
                VisitId = "smoke_tail",
                CustomerId = "npc_female_002",
                DisplayName = "李姐",
                PortraitKey = "npc_female_002",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "tin_frog",
                Greeting = "铁皮青蛙收吗？"
            },
            new()
            {
                VisitId = "smoke_tail_2",
                CustomerId = "npc_male_001",
                DisplayName = "张叔",
                PortraitKey = "npc_male_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "enamel_mug",
                Greeting = "这只搪瓷杯还要不？"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        _session.LoadState(_session.State);
        await WaitFrames(3);

        // Verify _wallRack commissions fold & _tradeTray detail drawer fold (plus mid-visit persistence and visit-change reset)
        var rackCommToggle = _shopView.FindChild("RackCommToggle", owned: false) as Button;
        var rackCommFlow = _shopView.FindChild("RackCommFlow", owned: false) as Control;
        if (!AssertCheck(
                rackCommToggle is not null && rackCommToggle.Size.Y >= 32f &&
                rackCommFlow is not null && !rackCommFlow.Visible,
                $"RackCommToggle >=32px and RackCommFlow initially collapsed (size={rackCommToggle?.Size})")) return false;
        rackCommToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(rackCommFlow!.Visible, "RackCommToggle expands RackCommFlow")) return false;
        rackCommToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(!rackCommFlow.Visible, "Re-clicking RackCommToggle collapses RackCommFlow")) return false;

        var tradeDetailToggle = _shopView.FindChild("TradeDetailToggle", owned: false) as Button;
        var tradeDetailDrawer = _shopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!AssertCheck(
                tradeDetailToggle is not null && tradeDetailToggle.Size.Y >= 32f &&
                tradeDetailDrawer is not null && !tradeDetailDrawer.Visible,
                $"TradeDetailToggle >=32px and TradeDetailDrawer initially collapsed (size={tradeDetailToggle?.Size})")) return false;
        tradeDetailToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(tradeDetailDrawer!.Visible, "TradeDetailToggle expands TradeDetailDrawer")) return false;

        // 1. Shift 2x2 item (working_radio) 1 cell right from (0,0) to (1,0) via real mouse drag (overlapping prior self cells!)
        var radioStart = _shopView.WarehouseGrid.GetItemCenterGlobal(radioItem.InstanceId);
        float pitch = _shopView.WarehouseGrid.CellSize + WarehouseGridControl.CellGap;
        PushMouseDrag(radioStart, radioStart + new Vector2(pitch, 0));
        await WaitFrames(2);
        var movedRadio = _session.Economy.GetWarehouseItem(_session.State, radioItem.InstanceId);
        if (!AssertCheck(movedRadio is not null && movedRadio.X == 1 && movedRadio.Y == 0,
                $"Drag 2x2 item 1 cell right onto self-overlapping cells (got {movedRadio?.X},{movedRadio?.Y})")) return false;
        var tradeDrawerAfterDrag = _shopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!AssertCheck(tradeDrawerAfterDrag is not null && tradeDrawerAfterDrag.Visible,
                "TradeDetailDrawer stays expanded across mid-visit warehouse drag")) return false;

        // 2. Click Buy on TradeSellToShop -> item lands on CounterItem (NOT directly into warehouse)
        int countBeforeBuy = _session.State.WarehouseItems.Count;
        var buyBtn = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(buyBtn is not null && !buyBtn.Disabled, "Buy button enabled when counter empty")) return false;
        buyBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem is { ItemId: "milk_candy" } &&
                         _session.State.WarehouseItems.Count == countBeforeBuy &&
                         _session.State.CurrentCustomerIndex == 1,
                "Buying places item on counter and advances customer")) return false;
        var tradeDrawerNextVisit = _shopView.FindChild("TradeDetailDrawer", owned: false) as Control;
        if (!AssertCheck(tradeDrawerNextVisit is not null && !tradeDrawerNextVisit.Visible,
                "TradeDetailDrawer resets to collapsed on next customer visit")) return false;

        // 3. Second TradeSellToShop while counter occupied -> primary button stores counter item into warehouse
        var buyBtn2 = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(buyBtn2 is not null && !buyBtn2.Disabled && buyBtn2.Text == "收进仓库",
                $"Primary button stores counter item when occupied (got '{buyBtn2?.Text}')")) return false;
        if (!AssertCheck(_session.BuyFromCurrentCustomer().ErrorCode == ActionErrorCode.CounterOccupied,
                "Core blocks buying when counter occupied")) return false;

        // 4. Drag bought milk_candy from Counter -> empty Warehouse cell (5, 0) -> counter clears & buy unlocks
        var counterCenter = _shopView.CounterSlot.GetGlobalRect().GetCenter();
        var freeCellPos = _shopView.WarehouseGrid.GetCellCenterGlobal(5, 0);
        PushMouseDrag(counterCenter, freeCellPos);
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem is null &&
                         _session.Economy.GetItemAtCell(_session.State, 5, 0)?.ItemId == "milk_candy",
                "Drag counter item to warehouse cell (5,0)")) return false;
        var buyBtn2Unlocked = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(buyBtn2Unlocked is not null && !buyBtn2Unlocked.Disabled, "Buy unlocks after clearing counter")) return false;

        // Decline visit 1 so we enter visit 2 (TradeBuyFromShop requesting thermos)
        _session.DeclineCurrentTrade();
        await WaitFrames(2);

        // 5. Two-step Sell consistency check: drag WRONG item (enamel_mug) to counter -> Sell fails with CounterItemMismatch
        var sellBtnEmpty = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(sellBtnEmpty is not null && sellBtnEmpty.Disabled, "Sell disabled while counter empty")) return false;

        var mugCenter = _shopView.WarehouseGrid.GetItemCenterGlobal(mugItem!.InstanceId);
        PushMouseDrag(mugCenter, _shopView.CounterSlot.GetGlobalRect().GetCenter());
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem?.ItemId == "enamel_mug" &&
                         _session.CheckCounterForCurrentVisit() == CounterMatchStatus.Mismatched,
                "Wrong item on counter reports Mismatched")) return false;

        int cashBeforeMismatch = _session.State.Cash;
        var sellBtnMismatch = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(sellBtnMismatch is not null && !sellBtnMismatch.Disabled, "Sell button triggers consistency check on mismatch")) return false;
        sellBtnMismatch!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
        if (!AssertCheck(_session.State.Cash == cashBeforeMismatch &&
                         _session.State.CounterItem?.ItemId == "enamel_mug" &&
                         _session.State.CurrentCustomerIndex == 2,
                "Mismatch sell does not mutate cash, counter, or advance customer")) return false;

        // 6. Drag Counter item (enamel_mug) -> Trash Bin -> destroys counter item!
        PushMouseDrag(_shopView.CounterSlot.GetGlobalRect().GetCenter(), _shopView.TrashBin.GetGlobalRect().GetCenter());
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem is null &&
                         _session.Economy.GetItemCount(_session.State, "enamel_mug") == 0,
                "Drag counter item onto TrashBin destroys it")) return false;

        // 7. Drag Warehouse item (flashlight) -> Trash Bin -> destroys warehouse item!
        var flashCenter = _shopView.WarehouseGrid.GetItemCenterGlobal(flashItem!.InstanceId);
        PushMouseDrag(flashCenter, _shopView.TrashBin.GetGlobalRect().GetCenter());
        await WaitFrames(2);
        if (!AssertCheck(_session.Economy.GetWarehouseItem(_session.State, flashItem.InstanceId) is null &&
                         _session.Economy.GetItemCount(_session.State, "flashlight") == 0,
                "Drag warehouse item onto TrashBin destroys it")) return false;

        // 8. Drag MATCHING item (thermos, 1x2) -> Counter -> click Sell -> completes sale!
        var thermosCenter = _shopView.WarehouseGrid.GetItemCenterGlobal(thermosItem!.InstanceId);
        PushMouseDrag(thermosCenter, _shopView.CounterSlot.GetGlobalRect().GetCenter());
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem?.ItemId == "thermos" &&
                         _session.CheckCounterForCurrentVisit() == CounterMatchStatus.Matched,
                "Matching item on counter reports Matched")) return false;

        int cashBeforeSell = _session.State.Cash;
        var sellBtnMatch = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (!AssertCheck(sellBtnMatch is not null && !sellBtnMatch.Disabled && sellBtnMatch.Text.Contains("出售"),
                $"Sell button ready for matched item (got '{sellBtnMatch?.Text}')")) return false;
        sellBtnMatch!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
        if (!AssertCheck(_session.State.CounterItem is null &&
                         _session.State.Cash == cashBeforeSell + 37,
                $"Matched sell clears counter and adds ¥37 (cash {cashBeforeSell} -> {_session.State.Cash})")) return false;

        // 8.5 Verify G-02: HudTelemetryCard during Trade does not overlap ShopWarehousePanel or ShopTradeTray
        var tradeHudToggle = _shopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var tradeHudCard = _shopView.FindChild("HudTelemetryCard", owned: false) as Control;
        var tradeRackPanel = _shopView.FindChild("ShopWarehousePanel", owned: false) as Control;
        var tradeTrayPanel = _shopView.FindChild("ShopTradeTray", owned: false) as Control;
        if (!AssertCheck(
                tradeHudToggle is not null && tradeHudCard is not null &&
                tradeRackPanel is not null && tradeRackPanel.Visible &&
                tradeTrayPanel is not null && tradeTrayPanel.Visible,
                "Trade state has HudTelemetryToggle, HudTelemetryCard, visible ShopWarehousePanel, and visible ShopTradeTray")) return false;
        tradeHudToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(
                tradeHudCard!.Visible &&
                !tradeHudCard.GetGlobalRect().Intersects(tradeRackPanel!.GetGlobalRect()) &&
                !tradeHudCard.GetGlobalRect().Intersects(tradeTrayPanel!.GetGlobalRect()),
                $"HudTelemetryCard clears ShopWarehousePanel and ShopTradeTray (card={tradeHudCard.GetGlobalRect()}, rack={tradeRackPanel!.GetGlobalRect()}, tray={tradeTrayPanel!.GetGlobalRect()})")) return false;
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(!tradeHudCard.Visible, "Re-clicking HudTelemetryToggle closes HudTelemetryCard cleanly")) return false;

        // 8.6 Verify Trade right-click / WheelUp on stage and AvgDialogueWindow do NOT hide UI or open Backlog
        var tradeAvgWin = _shopView.FindChild("AvgDialogueWindow", owned: false) as Control;
        if (!AssertCheck(tradeAvgWin is not null && tradeAvgWin.Visible, "Trade state has visible AvgDialogueWindow")) return false;
        PushMouseClick(new Vector2(600, 220), MouseButton.Right);
        await WaitFrames(1);
        if (!AssertCheck(!_shopView.IsUiHidden, "Right-click on Trade stage must not hide UI")) return false;
        PushMouseClick(_shopView.AvgWindowGlobalRect.GetCenter(), MouseButton.Right);
        await WaitFrames(1);
        if (!AssertCheck(!_shopView.IsUiHidden, "Right-click inside AvgDialogueWindow during Trade must not hide UI")) return false;
        PushMouseClick(new Vector2(600, 220), MouseButton.WheelUp);
        await WaitFrames(1);
        if (!AssertCheck(!_overlaysView.IsOpen, "WheelUp on Trade stage must not open Backlog")) return false;
        var avgCenterLocal = tradeAvgWin!.Size * 0.5f;
        var avgCenterGlobal = _shopView.AvgWindowGlobalRect.GetCenter();
        tradeAvgWin.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
        {
            Position = avgCenterLocal,
            GlobalPosition = avgCenterGlobal,
            ButtonIndex = MouseButton.Right,
            Pressed = true
        });
        tradeAvgWin.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
        {
            Position = avgCenterLocal,
            GlobalPosition = avgCenterGlobal,
            ButtonIndex = MouseButton.WheelUp,
            Pressed = true
        });
        await WaitFrames(1);
        if (!AssertCheck(!_shopView.IsUiHidden && !_overlaysView.IsOpen,
                "Direct AvgDialogueWindow GuiInput Right/WheelUp during Trade must not hide UI or open Backlog")) return false;

        // 8.7 Verify compact 960x540 HudTelemetryCard fallback clears _avgLayer and stays centered inside viewport
        var rootWindow = GetTree().Root;
        var prevContentScaleSize = rootWindow.ContentScaleSize;
        rootWindow.ContentScaleSize = new Vector2I(960, 540);
        await WaitFrames(2);
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        var compactCardRect = tradeHudCard.GetGlobalRect();
        var compactAvgRect = _shopView.AvgLayerGlobalRect;
        if (!AssertCheck(
                tradeHudCard.Visible &&
                compactCardRect.Position.X >= 0f &&
                compactCardRect.Position.Y >= 44f &&
                compactCardRect.End.X <= 960f &&
                compactCardRect.End.Y <= 540f &&
                !compactCardRect.Intersects(compactAvgRect) &&
                MathF.Abs(compactCardRect.GetCenter().X - 480f) <= 2f,
                $"Compact 960x540 HudTelemetryCard clears AvgLayer and centers cleanly inside viewport (card={compactCardRect}, avg={compactAvgRect})"))
        {
            rootWindow.ContentScaleSize = prevContentScaleSize;
            return false;
        }
        tradeHudToggle.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        rootWindow.ContentScaleSize = prevContentScaleSize;
        await WaitFrames(2);

        // 9. Verify Inventory Overlay renders grid, counter, and trash bin cleanly AND clears transient trade FX (G-01)
        if (!AssertCheck(
                _shopView.HasActiveTradeFx && _shopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "Matched sell spawns TradeFx at ZIndex < 40")) return false;
        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(2);
        if (!AssertCheck(
                !_shopView.HasActiveTradeFx && _shopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "Opening Inventory overlay clears transient TradeFx cleanly")) return false;
        if (!AssertCheck(_overlaysView.OverlayWarehouseGrid is not null &&
                         _overlaysView.OverlayCounterSlot is not null &&
                         _overlaysView.OverlayTrashBin is not null,
                "Inventory overlay mounts interactive WarehouseGrid, CounterSlot, and TrashBin")) return false;
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        // Trigger buy TradeFx on smoke_tail and verify ResetSceneState() clears it completely
        var tailBuyBtn = _shopView.FindChild("TradePrimaryButton", owned: false) as Button;
        if (tailBuyBtn is not null && !tailBuyBtn.Disabled)
        {
            tailBuyBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(1);
            if (!AssertCheck(
                    _shopView.HasActiveTradeFx && _shopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                    "Buy spawns TradeFx at ZIndex < 40")) return false;
        }
        _shopView.ResetSceneState();
        if (!AssertCheck(
                !_shopView.HasActiveTradeFx && _shopView.CountUiChildrenAtOrAboveZIndex(40) == 0,
                "ResetSceneState() clears all transient TradeFx nodes")) return false;

        // 10. Verify separate Memorial Vault: never occupies warehouse cells or counter (even when 6x5 warehouse is 100% full & counter occupied)
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();
        _session.State.MemorialItems.Clear();

        // Fill all 30 cells (6x5) with 1x1 enamel_mug and occupy CounterItem with milk_candy
        for (int i = 0; i < _session.State.WarehouseWidth * _session.State.WarehouseHeight; i++)
        {
            if (!_session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "enamel_mug", out _).Success)
            {
                return AssertCheck(false, $"Failed to fill full 6x5 warehouse at cell {i}");
            }
        }
        _session.State.CounterItem = new CounterItem
        {
            InstanceId = _session.Economy.NextInstanceId(_session.State),
            ItemId = "milk_candy",
            Width = 1,
            Height = 1
        };
        if (!AssertCheck(_session.Economy.GetOccupiedCellCount(_session.State) == 30 &&
                         _session.State.CounterItem?.ItemId == "milk_candy",
                "Setup full 30/30 warehouse and occupied counter")) return false;

        // Direct warehouse placement of memorial must be rejected
        var rejectMem = _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "memorial_pocket_watch", out _);
        if (!AssertCheck(!rejectMem.Success && rejectMem.ErrorCode == ActionErrorCode.ItemNotTradable,
                $"Direct warehouse placement of memorial rejected (got {rejectMem.ErrorCode})")) return false;

        // Receiving both memorials routes to MemorialVault without touching full warehouse or counter
        var locWatch = _session.Economy.AddItemWithFallback(_session.State, _session.Data, "memorial_pocket_watch");
        var locCup = _session.Economy.AddItemWithFallback(_session.State, _session.Data, "memorial_teacup");
        if (!AssertCheck(locWatch == ItemPlacementLocation.MemorialVault &&
                         locCup == ItemPlacementLocation.MemorialVault &&
                         _session.State.MemorialItems.Count == 2 &&
                         _session.Economy.GetOccupiedCellCount(_session.State) == 30 &&
                         _session.State.WarehouseItems.Count == 30 &&
                         _session.State.CounterItem?.ItemId == "milk_candy" &&
                         _session.State.PendingDeliveryItemIds.Count == 0,
                "Memorials route to MemorialVault even when 6x5 warehouse is 100% full and counter is occupied")) return false;

        // Empty warehouse + counter while keeping both memorials -> 0/30 cells occupied and dedicated UI section visible
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _shopView.Refresh();
        await WaitFrames(2);

        var shopMemSection = _shopView.FindChild("ShopMemorialSection", owned: false) as Control;
        var shopMemFlow = _shopView.FindChild("ShopMemorialFlow", owned: false) as Control;
        var rackMemToggle = _shopView.FindChild("RackMemorialToggle", owned: false) as Button;
        if (!AssertCheck(_session.Economy.GetOccupiedCellCount(_session.State) == 0 &&
                         _session.State.WarehouseItems.Count == 0 &&
                         _session.State.CounterItem is null &&
                         _session.State.TotalOwnedItemCount == 0 &&
                         _session.State.MemorialItems.Count == 2 &&
                         shopMemSection is not null && shopMemSection.Visible &&
                         rackMemToggle is not null && rackMemToggle.Size.Y >= 32f &&
                         shopMemFlow is not null && !shopMemFlow.Visible,
                "Memorials consume 0 warehouse cells and ShopMemorialFlow starts collapsed behind >=32px RackMemorialToggle")) return false;
        rackMemToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(1);
        if (!AssertCheck(shopMemFlow!.Visible && shopMemFlow.GetChildCount() == 2,
                "Clicking RackMemorialToggle reveals both memorial tiles")) return false;

        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(2);
        var overlayMemSection = _overlaysView.FindChild("OverlayMemorialSection", owned: false) as Control;
        var overlayMemFlow = _overlaysView.FindChild("OverlayMemorialFlow", owned: false) as Control;
        if (!AssertCheck(overlayMemSection is not null && overlayMemSection.Visible &&
                         overlayMemFlow is not null && overlayMemFlow.GetChildCount() == 2,
                "Memorials render in OverlaysView Inventory dedicated vault")) return false;
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        // 11. Worst-case _wallRack vertical budget check: 3 commissions + 2 memorials + pending delivery + inspector + both drawers expanded
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();
        _session.State.ActiveCommissions.Clear();
        _session.State.MemorialItems.Clear();
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "enamel_mug", out _, 0, 0);
        _session.State.PendingDeliveryItemIds.Add("milk_candy");
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_2", RecipeId = "comm_fix_radio", StartDay = 1, DueDay = 3 });
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "smoke_wc_3", RecipeId = "comm_refurb_lamp", StartDay = 1, DueDay = 2 });
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.Phase = GamePhase.CustomerServe;
        _session.State.CurrentCustomerIndex = 0;
        _shopView.ResetSceneState();
        _shopView.Refresh();
        await WaitFrames(2);

        PushMouseClick(_shopView.WarehouseGrid.GetCellCenterGlobal(0, 0), MouseButton.Left);
        await WaitFrames(1);
        var wallRackPanel = _shopView.FindChild("ShopWarehousePanel", owned: false) as Control;
        var rackInspector = _shopView.FindChild("WarehouseInspector", owned: false) as Control;
        var rackDrawerScroll = _shopView.FindChild("ShopRackDrawerScroll", owned: false) as ScrollContainer;
        var worstCommToggle = _shopView.FindChild("RackCommToggle", owned: false) as Button;
        var worstMemToggle = _shopView.FindChild("RackMemorialToggle", owned: false) as Button;
        var worstCommFlow = _shopView.FindChild("RackCommFlow", owned: false) as Control;
        var worstMemFlow = _shopView.FindChild("ShopMemorialFlow", owned: false) as Control;
        if (!AssertCheck(
                wallRackPanel is not null && wallRackPanel.Visible &&
                rackInspector is not null && rackInspector.Visible &&
                rackDrawerScroll is not null && rackDrawerScroll.VerticalScrollMode == ScrollContainer.ScrollMode.Disabled,
                $"Worst-case _wallRack starts collapsed without scrollbar (inspectVisible={rackInspector?.Visible})")) return false;

        worstCommToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        worstMemToggle!.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
        if (!AssertCheck(
                worstCommFlow is not null && worstCommFlow.Visible &&
                worstMemFlow is not null && worstMemFlow.Visible &&
                rackDrawerScroll!.VerticalScrollMode == ScrollContainer.ScrollMode.Auto &&
                wallRackPanel!.GetGlobalRect().End.Y < 596f,
                $"Worst-case expanded _wallRack clears AVG layer at Y=596 (got End.Y={wallRackPanel?.GetGlobalRect().End.Y}, scroll={rackDrawerScroll?.VerticalScrollMode})")) return false;
        return true;
    }

    private void PushMouseDrag(Vector2 from, Vector2 to)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = from, GlobalPosition = from }, true);
        GetViewport().PushInput(new InputEventMouseButton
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
            GetViewport().PushInput(new InputEventMouseMotion
            {
                Position = p,
                GlobalPosition = p,
                ButtonMask = MouseButtonMask.Left
            }, true);
        }

        GetViewport().PushInput(new InputEventMouseButton
        {
            Position = to,
            GlobalPosition = to,
            ButtonIndex = MouseButton.Left,
            Pressed = false
        }, true);
    }

    private void PushKeyPress(Key key)
    {
        GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = true });
        GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = false });
    }

    private void PushMouseClick(Vector2 pos, MouseButton button)
    {
        var motion = new InputEventMouseMotion
        {
            Position = pos,
            GlobalPosition = pos
        };
        GetViewport().PushInput(motion, true);

        var press = new InputEventMouseButton
        {
            Position = pos,
            GlobalPosition = pos,
            ButtonIndex = button,
            Pressed = true
        };
        GetViewport().PushInput(press, true);

        var release = new InputEventMouseButton
        {
            Position = pos,
            GlobalPosition = pos,
            ButtonIndex = button,
            Pressed = false
        };
        GetViewport().PushInput(release, true);
    }

    private bool OpenCounterOverlayForCapture(string buttonName, OverlayMode mode)
    {
        var button = _shopView.FindChild(buttonName, owned: false) as Button;
        if (!AssertCheck(button is not null, $"Missing counter button {buttonName}")) return false;
        PushMouseClick(button!.GetGlobalTransformWithCanvas() * (button.Size / 2), MouseButton.Left);
        return AssertCheck(_overlaysView.IsOpen && _overlaysView.CurrentMode == mode, $"Counter button opens {mode}");
    }

    private bool AssertCheck(bool condition, string label)
    {
        if (!condition)
        {
            GD.PrintErr($"[SmokeTest] Assertion failed: {label}");
            CleanupTempRunSaveDir();
            GetTree().Quit(1);
            return false;
        }
        return true;
    }

    private async System.Threading.Tasks.Task CaptureScreenshotsAndQuit(string outDir)
    {
        Directory.CreateDirectory(outDir);
        _shopView.InstantTextMode = true;

        // Seed realistic save slots in the isolated temp directory so Title & SaveLoad screenshots show rich data
        var sampleAuto = new GameState { Day = 5, Cash = 214, Phase = GamePhase.MorningBriefing };
        _session.Economy.TryAddItemToWarehouse(sampleAuto, _session.Data, "comic_book", out _);
        _session.Economy.TryAddItemToWarehouse(sampleAuto, _session.Data, "comic_book", out _);
        _session.Economy.TryAddItemToWarehouse(sampleAuto, _session.Data, "thermos", out _);
        _saveService.SaveAuto(sampleAuto, _session.Data.Config.TotalDays);

        var sampleSlot1 = new GameState { Day = 2, Cash = 168, Phase = GamePhase.CustomerServe };
        _session.Economy.TryAddItemToWarehouse(sampleSlot1, _session.Data, "cloth_bundle", out _);
        _session.Economy.TryAddItemToWarehouse(sampleSlot1, _session.Data, "enamel_mug", out _);
        _session.Economy.TryAddItemToWarehouse(sampleSlot1, _session.Data, "enamel_mug", out _);
        sampleSlot1.TodayQueue.Add(new CustomerVisit
        {
            VisitId = "cap_v1",
            CustomerId = "customer_oldman",
            DisplayName = "周老伯",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq1_oldman_regular"
        });
        sampleSlot1.TodayQueue.Add(new CustomerVisit { VisitId = "cap_v2", DisplayName = "张叔" });
        sampleSlot1.TodayQueue.Add(new CustomerVisit { VisitId = "cap_v3", DisplayName = "杨易" });
        sampleSlot1.CurrentCustomerIndex = 0;
        _saveService.SaveManual(1, sampleSlot1, _session.Data.Config.TotalDays);

        var sampleSlot3 = new GameState { Day = 14, Cash = 342, Phase = GamePhase.ClosingSettlement };
        _session.Economy.TryAddItemToWarehouse(sampleSlot3, _session.Data, "working_radio", out _);
        _session.Economy.TryAddItemToWarehouse(sampleSlot3, _session.Data, "cloth_shoes", out _);
        _session.Economy.TryAddItemToWarehouse(sampleSlot3, _session.Data, "cloth_shoes", out _);
        _session.Economy.AddMemorial(sampleSlot3, "memorial_pocket_watch");
        _session.Economy.AddMemorial(sampleSlot3, "memorial_teacup");
        _saveService.SaveManual(3, sampleSlot3, _session.Data.Config.TotalDays);

        RefreshSaveEntryPoints();

        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01_title.png"));

        if (_titleView.FindChild("TitleContinueDetailToggle", owned: false) is Button titleDetailBtn)
        {
            titleDetailBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01d_title_continue_detail.png"));
            _titleView.TryCollapseDetails();
            await WaitFrames(1);
        }

        _settingsView.Open(SettingsContext.Title);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01b_title_settings.png"));
        _settingsView.Close();

        _saveLoadView.Open(SaveLoadContext.Title, SaveLoadMode.Load);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01c_title_load_slots.png"));
        _saveLoadView.Close();

        _saveService.ClearActiveManualSlot();
        _history.Clear();
        _session.StartNewGame(1995);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02_morning.png"));

        if (_shopView.FindChild("HudTelemetryToggle", owned: false) is Button capHudTelemetryBtn)
        {
            capHudTelemetryBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02d_hud_telemetry_open.png"));
            PushKeyPress(Key.Escape);
            await WaitFrames(1);
        }

        if (!OpenCounterOverlayForCapture("Newspaper", OverlayMode.Newspaper)) return;
        if (!AssertCheck(_session.State.Story.ReadPaperDays.Contains(_session.State.Day), "Opening newspaper sets today's topics")) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02a_morning_newspaper.png"));
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        if (!OpenCounterOverlayForCapture("Letters", OverlayMode.Letters)) return;
        var letter = _session.PressAndMail.GetAvailableMails(_session.State, _session.Data).Single();
        if (!AssertCheck(_session.State.Story.ReadMailIds.Contains(letter.Id) &&
                         !_session.State.Story.ClaimedMailAttachments.Contains(letter.Id),
                         "Opening the letter marks it read and leaves the attachment unclaimed")) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02b_morning_letter.png"));
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        if (!OpenCounterOverlayForCapture("Commissions", OverlayMode.Commissions)) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02c_morning_commissions.png"));
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        _session.OpenShopForToday();
        // Day 1 Slot #1 is Wang Aunt's opening dialogue whose 'start' node is linear -> advance to its choice node
        // so 03_avg_dialogue.png captures the branching choice layout and 03b_avg_linear.png captures the linear reply.
        int choiceSeekGuard = 0;
        while (_session.ActiveDialogue is { Choices.Count: 0 } && choiceSeekGuard++ < 10)
        {
            _session.AdvanceDialogue();
        }
        if (!AssertCheck(_session.ActiveDialogue is { Choices.Count: > 0 }, "Expected branching choice node for 03_avg_dialogue.png")) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "03_avg_dialogue.png"));

        var firstDlg = _session.ActiveDialogue!;
        var firstChoice = firstDlg.Choices.First(c => c.IsAvailable);
        _history.RecordLine(_session.State.Day, "阿林", firstChoice.Definition.Text, LogEntryKind.Choice);
        _session.SelectDialogueChoice(firstChoice.Index);
        if (!AssertCheck(_session.ActiveDialogue is { Choices.Count: 0 }, "Expected linear reply node for 03b_avg_linear.png")) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "03b_avg_linear.png"));

        OpenInGameSettings();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "03c_ingame_settings.png"));
        _settingsView.Close();

        OpenInGameSaveLoad(SaveLoadMode.Save);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "03d_ingame_save_slots.png"));
        _saveLoadView.Close();

        // Advance through story dialogue to reach a trade visit
        int guard = 0;
        while (_session.State.Phase == GamePhase.CustomerServe &&
               _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue &&
               guard++ < 20)
        {
            if (_session.ActiveDialogue is { Choices.Count: > 0 } dlg)
            {
                var avail = dlg.Choices.FirstOrDefault(c => c.IsAvailable);
                if (avail is not null)
                {
                    _history.RecordLine(_session.State.Day, "阿林", avail.Definition.Text, LogEntryKind.Choice);
                    _session.SelectDialogueChoice(avail.Index);
                }
                else break;
            }
            else
            {
                _session.AdvanceDialogue();
            }
        }
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04_counter_trade.png"));

        if (_shopView.FindChild("TradeDetailToggle", owned: false) is Button capTradeDetail04)
        {
            capTradeDetail04.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04c_trade_expanded_drawers.png"));
            capTradeDetail04.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(1);
        }

        if (_session.State.Phase == GamePhase.CustomerServe &&
            _session.State.CurrentVisit?.Kind == VisitKind.TradeBuyCategoryFromShop)
        {
            _session.DeclineCurrentTrade();
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04b_single_item_trade.png"));
        }

        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "05_workbench_inventory.png"));

        _overlaysView.Open(OverlayMode.Commissions);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "06_workbench_commissions.png"));

        _overlaysView.Open(OverlayMode.Backlog);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "07_avg_backlog.png"));

        _overlaysView.Open(OverlayMode.PaperAndMail);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "08_workbench_paper_mail.png"));

        // Finish Day 1 to inspect Settlement + Day 2 Ledger with real history
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);
        int finishGuard = 0;
        while (_session.State.Phase == GamePhase.CustomerServe && finishGuard++ < 30)
        {
            var curVisit = _session.State.CurrentVisit;
            if (curVisit?.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is not null)
            {
                if (_session.ActiveDialogue.Choices.Count > 0)
                {
                    var avail = _session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                    _session.SelectDialogueChoice(avail.Index);
                }
                else _session.AdvanceDialogue();
            }
            else if (curVisit?.Kind == VisitKind.TradeSellToShop)
            {
                if (_session.State.CounterItem is not null) _session.TryStoreCounterItemInWarehouse();
                if (!_session.BuyFromCurrentCustomer().Success) _session.DeclineCurrentTrade();
            }
            else if (curVisit?.Kind == VisitKind.TradeBuyFromShop && curVisit.RequestItemId is not null)
            {
                var match = _session.State.WarehouseItems.FirstOrDefault(w => w.ItemId == curVisit.RequestItemId);
                if (match is not null)
                {
                    if (_session.State.CounterItem is not null) _session.TryStoreCounterItemInWarehouse();
                    _session.MoveWarehouseToCounter(match.InstanceId);
                }
                if (!_session.SellCounterItem().Success) _session.DeclineCurrentTrade();
            }
            else
            {
                _session.DeclineCurrentTrade();
            }
        }
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "09_settlement.png"));

        _session.ProceedFromSettlement();
        _overlaysView.Open(OverlayMode.Ledger);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "10_workbench_ledger.png"));
        if (_overlaysView.FindChild("LedgerDayRow_1", owned: false) is Button capLedgerRow1)
        {
            capLedgerRow1.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "10b_workbench_ledger_expanded.png"));
        }

        // Capture Good Ending & Bankruptcy Ending views
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _shopView.Visible = false;
        _endingView.Visible = true;
        _session.State.Day = 20;
        _session.State.Cash = 328;
        _session.State.Phase = GamePhase.GoodEnding;
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.Story.SetFlag("sq1_completed", 1);
        _session.State.Story.SetFlag("sq2_got_radio", 1);
        _session.State.Story.SetFlag("sq3_essay_received", 1);
        _session.State.Story.SetFlag("sq4_toy_sales", 4);
        _session.State.Story.SetFlag("sq4_completed", 1);
        _session.State.Story.SetFlag("sq5_chats", 3);
        _endingView.ShowEnding(_session);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "11_ending_good.png"));

        if (_endingView.FindChild("EndingEpilogueToggle", owned: false) is Button capEndEp &&
            _endingView.FindChild("EndingMemorialToggle", owned: false) is Button capEndMem)
        {
            capEndEp.EmitSignal(BaseButton.SignalName.Pressed);
            capEndMem.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "11b_ending_good_expanded.png"));
            _endingView.TryCollapseDrawers();
        }

        _session.State.Day = 8;
        _session.State.Cash = -12;
        _session.State.MemorialItems.Clear();
        _session.State.Phase = GamePhase.Bankruptcy;
        _endingView.ShowEnding(_session);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "12_ending_bankruptcy.png"));

        // Stress & Showcase Screenshots: Grid Warehouse (1x1/1x2/2x1/2x2), Buy onto Counter, Two-step Sell Match & Mismatch, Inventory Overlay
        _endingView.Visible = false;
        _shopView.Visible = true;
        _session.StartNewGame(1995);
        _session.State.Story.SetFlag("main_opening_done", 1);
        _session.State.Cash = 220;
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();

        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "working_radio", out _, 0, 0); // 2x2
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "thermos", out _, 2, 0);       // 1x2
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "kerosene_lamp", out _, 3, 0); // 1x2
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "flashlight", out _, 4, 0);    // 2x1
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "cloth_shoes", out _, 0, 2);   // 2x1
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "enamel_mug", out _, 2, 2);    // 1x1
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "milk_candy", out _, 3, 2);    // 1x1
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "comic_book", out _, 4, 1);    // 1x1
        _session.Economy.TryAddItemToWarehouse(_session.State, _session.Data, "stamp_album", out _, 4, 2);   // 2x2
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        _session.State.Phase = GamePhase.CustomerServe;
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "cap_trade_buy_from_npc",
                CustomerId = "npc_male_001",
                DisplayName = "张叔",
                RoleTitle = "镇上常客",
                PortraitKey = "npc_male_001",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "malted_milk",
                Greeting = "家里多出一罐麦乳精，老板看看收不收？"
            },
            new()
            {
                VisitId = "cap_trade_buy_blocked",
                CustomerId = "npc_male_002",
                DisplayName = "阿强",
                RoleTitle = "码头搬运工",
                PortraitKey = "npc_male_002",
                Kind = VisitKind.TradeSellToShop,
                OfferItemId = "broken_radio",
                Greeting = "收了台坏收音机，老板看能要不？"
            },
            new()
            {
                VisitId = "cap_trade_sell_to_npc",
                CustomerId = "npc_female_001",
                DisplayName = "王婶",
                RoleTitle = "街坊",
                PortraitKey = "npc_female_001",
                Kind = VisitKind.TradeBuyFromShop,
                RequestItemId = "thermos",
                Greeting = "家里暖水瓶胆碎了，想带个铁皮暖水瓶回去。"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.LoadState(_session.State);
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "13_grid_buy_empty_counter.png"));

        // Capture all folded drawers open simultaneously (HUD telemetry + RackComm + RackMemorial + TradeDetail)
        var capHud13 = _shopView.FindChild("HudTelemetryToggle", owned: false) as Button;
        var capComm13 = _shopView.FindChild("RackCommToggle", owned: false) as Button;
        var capMem13 = _shopView.FindChild("RackMemorialToggle", owned: false) as Button;
        var capTrade13 = _shopView.FindChild("TradeDetailToggle", owned: false) as Button;
        capHud13?.EmitSignal(BaseButton.SignalName.Pressed);
        capComm13?.EmitSignal(BaseButton.SignalName.Pressed);
        capMem13?.EmitSignal(BaseButton.SignalName.Pressed);
        capTrade13?.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "13c_trade_expanded_drawers.png"));

        PushKeyPress(Key.Escape);
        capComm13?.EmitSignal(BaseButton.SignalName.Pressed);
        capMem13?.EmitSignal(BaseButton.SignalName.Pressed);
        capTrade13?.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);

        if (DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetSize(new Vector2I(960, 540));
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "21_compact_960x540_trade.png"));
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            await WaitFrames(2);
        }

        // Buy malted_milk -> lands on Counter Slot! Visit 1 (TradeSellToShop) is now blocked ('柜台已满')!
        // Go through the real button so the transaction beat (seal + flying delta) is exercised.
        await PressTradePrimary();
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "13b_grid_buy_counter_occupied.png"));

        // Pass Visit 1 -> Visit 2 (Wang Shen wants thermos) has mismatched malted_milk on counter!
        _session.DeclineCurrentTrade();
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "14_grid_sell_mismatch_counter.png"));

        // Swap thermos (at 2,0) onto counter so Wang Shen sees matching thermos ready to sell!
        var capThermos = _session.Economy.GetItemAtCell(_session.State, 2, 0);
        if (capThermos is not null)
        {
            _session.SwapWarehouseAndCounter(capThermos.InstanceId);
        }
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "15_grid_sell_match_counter.png"));

        // Open Inventory workbench overlay showing Grid + Counter + Trash + Memorials
        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "16_overlay_grid_inventory.png"));
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        // Dedicated Separate Memorial Vault showcase: 0/30 warehouse cells used, Counter empty, 2 memorials in separate vault
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();
        _session.State.ActiveCommissions.Clear();
        _shopView.ResetSceneState();
        _shopView.Refresh();
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "16b_memorial_vault_zero_cells_trade.png"));

        _overlaysView.Open(OverlayMode.Inventory);
        await WaitFrames(3);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "16c_memorial_vault_zero_cells_overlay.png"));
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);

        // Stress 3-choice dialogue with unavailable cash/item reasons (sq1_oldman_regular on Day 2)
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 8;
        _session.State.WarehouseItems.Clear();
        _session.State.CounterItem = null;
        _session.State.PendingDeliveryItemIds.Clear();
        _session.OpenShopForToday();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "17_stress_3choices_wrapped.png"));

        // 3-choice dialogue with enabled cash/item tags (-¥14 / +¥19) + Wang Aunt linear intro
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.OpenShopForToday();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "18_avg_3choices_enabled.png"));

        // Stress Day 19 multi-mail split in PaperAndMail overlay: earlier letters read & claimed, Day 19 letter unread
        _session.State.Day = 19;
        _session.State.Story.SetFlag("sq4_toy_sales", 4);
        _session.State.Story.SetFlag("sq1_completed", 1);
        _session.State.Story.SetFlag("sq2_got_radio", 1);
        _session.State.Story.SetFlag("sq3_essay_received", 1);
        _session.State.Story.SetFlag("sq4_stage_5", 1, 13);
        _session.State.Story.SetFlag("sq4_stage_6", 1, 14);
        _session.State.Story.SetFlag("sq4_milestone_3", 1);
        _session.State.Story.SetFlag("sq5_chats", 3);
        foreach (var m in _session.PressAndMail.GetAvailableMails(_session.State, _session.Data))
        {
            if (m.Day < 19)
            {
                _session.State.Story.ReadMailIds.Add(m.Id);
                if (!string.IsNullOrWhiteSpace(m.AttachedItemId))
                {
                    _session.State.Story.ClaimedMailAttachments.Add(m.Id);
                }
            }
        }
        _overlaysView.Open(OverlayMode.PaperAndMail);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "19_stress_mail_scroll_day19.png"));
        if (FindFirstMailAccordionHeader(_overlaysView) is Button capMailHeader)
        {
            capMailHeader.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "19b_stress_mail_expanded.png"));
        }

        // Capture Simin handing over her composition book.
        _overlaysView.Close();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _session.State.Cash = 50;
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "cap_simin",
                CustomerId = "customer_simin",
                DisplayName = "余思敏",
                PortraitKey = "t3",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq3_simin_essay"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.State.ActiveDialogueNodeId = "notebook";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "20_pure_narration_avg.png"));

        GD.Print($"[Capture] Saved screenshots to {outDir}");
        CleanupTempRunSaveDir();
        GetTree().Quit(0);
    }

    private static void MuteMasterBus()
    {
        int masterBus = AudioServer.GetBusIndex(GameSettingsService.MasterBusName);
        if (masterBus >= 0)
        {
            AudioServer.SetBusMute(masterBus, true);
        }
    }

    private async System.Threading.Tasks.Task<bool> AssertHeldPointerReentryContrast(
        Button btn,
        Func<Color> readColor,
        Color expectedPressedColor,
        Color expectedUnpressedColor,
        string label)
    {
        var rect = btn.GetGlobalRect();
        var inside = rect.GetCenter();
        var outside = new Vector2(MathF.Max(2f, rect.Position.X - 16f), MathF.Max(2f, rect.Position.Y - 16f));

        GetViewport().PushInput(new InputEventMouseMotion { Position = inside, GlobalPosition = inside }, true);
        GetViewport().PushInput(new InputEventMouseButton
        {
            Position = inside,
            GlobalPosition = inside,
            ButtonIndex = MouseButton.Left,
            Pressed = true
        }, true);
        await WaitFrames(1);
        if (!AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Pressed &&
                readColor().IsEqualApprox(expectedPressedColor),
                $"{label} ButtonDown contrast ({readColor().ToHtml(false)} vs {expectedPressedColor.ToHtml(false)})"))
        {
            return false;
        }

        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        await WaitFrames(1);
        if (!AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Normal &&
                readColor().IsEqualApprox(expectedUnpressedColor),
                $"{label} MouseExited while held contrast ({readColor().ToHtml(false)} vs {expectedUnpressedColor.ToHtml(false)})"))
        {
            return false;
        }

        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = inside,
            GlobalPosition = inside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        await WaitFrames(1);
        if (!AssertCheck(
                btn.GetDrawMode() == BaseButton.DrawMode.Pressed &&
                readColor().IsEqualApprox(expectedPressedColor),
                $"{label} MouseEntered while held (drag-back-in) contrast ({readColor().ToHtml(false)} vs {expectedPressedColor.ToHtml(false)})"))
        {
            return false;
        }

        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonMask = MouseButtonMask.Left
        }, true);
        GetViewport().PushInput(new InputEventMouseButton
        {
            Position = outside,
            GlobalPosition = outside,
            ButtonIndex = MouseButton.Left,
            Pressed = false
        }, true);
        await WaitFrames(1);
        return AssertCheck(
            btn.GetDrawMode() == BaseButton.DrawMode.Normal &&
            readColor().IsEqualApprox(expectedUnpressedColor),
            $"{label} ButtonUp outside restores normal contrast ({readColor().ToHtml(false)} vs {expectedUnpressedColor.ToHtml(false)})");
    }

    private static Label? FindFirstLabel(Node root, Func<Label, bool> predicate)
    {
        if (root is Label lbl && predicate(lbl)) return lbl;
        for (int i = 0; i < root.GetChildCount(); i++)
        {
            var found = FindFirstLabel(root.GetChild(i), predicate);
            if (found is not null) return found;
        }
        return null;
    }

    private static Button? FindFirstMailAccordionHeader(Node root)
    {
        if (root is Button btn && btn.Name.ToString().StartsWith("MailAccordionHeader_", StringComparison.Ordinal))
        {
            return btn;
        }
        for (int i = 0; i < root.GetChildCount(); i++)
        {
            var found = FindFirstMailAccordionHeader(root.GetChild(i));
            if (found is not null) return found;
        }
        return null;
    }

    private static List<string> CollectControlTexts(Node root)
    {
        var list = new List<string>();
        CollectControlTextsInner(root, list);
        return list;
    }

    private static void CollectControlTextsInner(Node node, List<string> acc)
    {
        if (node is Label lbl && !string.IsNullOrWhiteSpace(lbl.Text))
        {
            acc.Add(lbl.Text);
        }
        for (int i = 0; i < node.GetChildCount(); i++)
        {
            CollectControlTextsInner(node.GetChild(i), acc);
        }
    }

    private async System.Threading.Tasks.Task PressTradePrimary()
    {
        if (_shopView.FindChild("TradePrimaryButton", recursive: true, owned: false) is not Button btn) return;
        if (btn.Disabled) return;
        btn.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFrames(2);
    }

    private async System.Threading.Tasks.Task WaitFrames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (DisplayServer.GetName() != "headless")
        {
            RenderingServer.ForceDraw(false);
        }
    }
}
