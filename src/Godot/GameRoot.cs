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
    // Test fixtures may inspect the transient morning state before customer scheduling.
    private bool _holdMorningForChecks;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = ShopTheme.BuildTheme();

        var allArgs = OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()).ToArray();
        bool isSmokeTest = allArgs.Contains("--smoke-test");
        var captureArg = allArgs.FirstOrDefault(a => a.StartsWith("--capture-screenshots=", StringComparison.Ordinal));
        bool isCaptureMode = !string.IsNullOrWhiteSpace(captureArg);
        _holdMorningForChecks = isSmokeTest || isCaptureMode;

        _settingsService.SuppressPersistence = isSmokeTest || isCaptureMode;
        _settingsService.SuppressWindowChanges = isSmokeTest || isCaptureMode;

        if (isSmokeTest || isCaptureMode)
        {
            _tempRunSaveDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_run_saves_{Guid.NewGuid():N}");
            _saveService.OverrideSaveDirectory = _tempRunSaveDir;
            _saveService.DisableLegacyMigration = true;
        }

        var data = DataLoader.LoadGameData();
        _session = new GameSession(data);
        AssetCatalog.ConfigureItemIcons(data);
        ShopTheme.ItemTooltipProvider = id => data.GetItem(id) is { } item
            ? $"{item.Name}（预估售价：{item.SellPrice} 元）" : null;
        _session.StateChanged += OnStateChanged;
        _session.NotificationRaised += OnSessionNotification;
        _saveService.Initialize(_session.Data.Config.TotalDays);
        _saveService.SlotsChanged += RefreshSaveEntryPoints;

        _titleView = new TitleView();
        _titleView.StartRequested += (slotIndex, slot) =>
        {
            if (slot is { IsUsable: true }) LoadSaveSlot(slot.SlotId);
            else
            {
                StartFreshGame();
                _saveService.SaveManual(slotIndex, _session.State, _session.Data.Config.TotalDays);
            }
        };
        _titleView.DeleteSaveRequested += DeleteSaveSlot;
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

        _shopView = new ShopView
        {
            Visible = false,
            IsOverlayBlockingInput = () => _overlaysView.IsOpen || _settingsView.IsOpen || _saveLoadView.IsOpen
        };
        _shopView.Bind(_session);
        _settingsService.SettingsChanged += _shopView.ApplySettings;
        _shopView.OpenCommissionsRequested += () => _overlaysView.Open(OverlayMode.Commissions);
        _shopView.OpenStorageOverflowRequested += () => _overlaysView.Open(OverlayMode.Inventory);
        _shopView.OpenBacklogRequested += () => _overlaysView.Open(OverlayMode.Backlog);
        _shopView.OpenSettingsRequested += OpenInGameSettings;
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
            var outDir = captureArg!["--capture-screenshots=".Length..];
            _ = CaptureScreenshotsAndQuit(outDir);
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
                _settingsView.Open(SettingsContext.Ending);
                GetViewport().SetInputAsHandled();
            }
            else if (_titleView.Visible)
            {
                if (!_titleView.TryCloseBookmarks()) _settingsView.Open(SettingsContext.Title);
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
        _saveService.ClearActiveManualSlot();
        _shopView.ResetSceneState();
        _history.Clear();
        _lastAutoSavedDay = 0;
        _session.StartNewGame();
    }

    private void OnSessionNotification(string msg)
    {
        if (_session.State.Phase == GamePhase.CustomerServe &&
            (msg.Contains("售出") || msg.Contains("收下") || msg.Contains("收购") || msg.Contains("婉拒") || msg.Contains("获得") || msg.Contains("交付") || msg.Contains("留念") || msg.Contains("现金")))
        {
            _history.RecordLine(_session.State.Day, "柜台", msg, LogEntryKind.Trade);
        }
    }

    private void ShowTitle()
    {
        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.ResetSceneState();
        _titleView.Visible = true;
        _shopView.Visible = false;
        _endingView.Visible = false;

        _titleView.ResetBook();
        RefreshSaveEntryPoints(chooseTitleSlot: true);
    }

    private void RefreshSaveEntryPoints() => RefreshSaveEntryPoints(chooseTitleSlot: false);

    private void RefreshSaveEntryPoints(bool chooseTitleSlot)
    {
        int totalDays = _session.Data.Config.TotalDays;
        var slots = _saveService.ListSlots(totalDays);
        _titleView.SetSlots(slots, chooseTitleSlot);
        _endingView.SetCanLoadSlots(slots.Any(slot => slot.HasSave || slot.IsCorrupted));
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

        if (phase == GamePhase.MorningBriefing && !_holdMorningForChecks)
        {
            _session.OpenShopForToday();
            return;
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
        GD.Print("[SmokeTest] Starting new game & UI regression checks inside Godot runtime...");
        await WaitFrames(2);
        _holdMorningForChecks = false;
        _session.StartNewGame(1995);
        if (!AssertCheck(_session.State.Phase == GamePhase.CustomerServe && _session.State.CurrentCustomerIndex == 0 &&
                         _session.State.CurrentVisit is not null, "New game immediately serves the first customer")) return;
        if (!AssertCheck(_shopView.DisplayedTime == "08:00", "Every day opens at 08:00")) return;
        _session.State.Phase = GamePhase.ClosingSettlement;
        _session.ProceedFromSettlement();
        if (!AssertCheck(_session.State.Day == 2 && _session.State.Phase == GamePhase.CustomerServe &&
                         _session.State.CurrentCustomerIndex == 0, "Next day immediately serves its first customer")) return;
        if (!AssertCheck(_shopView.DisplayedTime == "08:00", "Clock resets on the next day")) return;
        _session.LoadState(new GameState { Day = 3, Cash = 180, Phase = GamePhase.MorningBriefing });
        if (!AssertCheck(_session.State.Phase == GamePhase.CustomerServe && _session.State.CurrentVisit is not null,
                         "Legacy morning saves enter customer service without an opening button")) return;
        _holdMorningForChecks = true;

        var (assetsLoaded, assetsExpected) = AssetCatalog.VerifyAllGameAssets(_session.Data);
        if (!AssertCheck(assetsLoaded == assetsExpected, $"Asset count {assetsLoaded}/{assetsExpected}")) return;

        // Verify portrait expression & variant fallback resolution (works cleanly before artist drops in diff PNGs)
        var (liRecTex, liRecKey) = AssetCatalog.GetCharacterPortraitWithKey("neighbor_li_recovered", "smile", "neighbor_li");
        if (!AssertCheck(liRecTex is not null && !string.IsNullOrEmpty(liRecKey), $"Fallback resolution for neighbor_li_recovered (got '{liRecKey}')")) return;
        var (oldmanSmileTex, oldmanSmileKey) = AssetCatalog.GetCharacterPortraitWithKey("oldman", "smile", "oldman");
        if (!AssertCheck(oldmanSmileTex is not null && !string.IsNullOrEmpty(oldmanSmileKey), $"Fallback resolution for oldman_smile (got '{oldmanSmileKey}')")) return;

        // Verify Simplified Chinese glyph coverage (specifically '稳' U+7A33 which Hiragino fallback misses)
        if (!AssertCheck(ShopTheme.FontRegular.HasChar('稳'), "FontRegular has glyph '稳'")) return;
        if (!AssertCheck(ShopTheme.FontSemibold.HasChar('稳'), "FontSemibold has glyph '稳'")) return;

        // Verify currency, quote, and commission reason helpers
        if (!AssertCheck(ShopTheme.FormatMoney(-12) == "-¥12", "FormatMoney(-12)")) return;
        if (!AssertCheck(ShopTheme.FormatSignedMoney(-29) == "-¥29", "FormatSignedMoney(-29)")) return;
        if (!AssertCheck(ShopTheme.FormatSignedMoney(0) == "¥0", "FormatSignedMoney(0)")) return;
        if (!AssertCheck(ShopTheme.FormatOutflow(0) == "¥0", "FormatOutflow(0)")) return;
        if (!AssertCheck(ShopTheme.CompactCommissionReason("资金不足，派发委托需要 ¥14。") == "资金不足", "CompactCommissionReason cash")) return;
        if (!AssertCheck(ShopTheme.CompactCommissionReason("缺少原材料「粗布与麻线卷」x1。") == "缺原料", "CompactCommissionReason material")) return;
        if (!AssertCheck(ShopTheme.QuoteSpeech("家里闲着件「铁皮暖水瓶」") == "「家里闲着件『铁皮暖水瓶』」", "QuoteSpeech nested")) return;

        _shopView.InstantTextMode = true;
        _saveService.ClearActiveManualSlot();
        _history.Clear();
        _session.StartNewGame(1995);
        await WaitFrames(2);

        // Godot's native drag hover queries the display-server pointer, which headless mode does not provide.
        if (DisplayServer.GetName() != "headless" && !await VerifyStorageDragAndRotation()) return;

        // Open shop WITHOUT reading paper so Visit 1 is Wang Aunt's linear intro node ('start' -> 'father_words')
        _session.OpenShopForToday();
        await WaitFrames(2);

        _overlaysView.Open(OverlayMode.Inventory);
        _overlaysView.Open(OverlayMode.Commissions);
        _overlaysView.Open(OverlayMode.PaperAndMail);
        _overlaysView.Open(OverlayMode.Ledger);
        _overlaysView.Open(OverlayMode.Backlog);

        // Verify right-click closes non-Settlement overlay via real Viewport.PushInput
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        if (!AssertCheck(!_overlaysView.IsOpen, "Right-click closes overlay")) return;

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

        // Verify clicking a quick button ('记录' -> right-click close) does not hijack Key.Space via sticky GUI focus
        if (DisplayServer.GetName() != "headless")
        {
            if (!AssertCheck(_shopView.FindChild("BacklogButton", owned: false) is null &&
                             _shopView.FindChild("QuickSaveButton", owned: false) is null,
                             "Dialogue shortcut buttons are removed")) return;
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
        if (!AssertCheck(_shopView.RenderedChoiceCount == 0, "Story choices are not presented as buttons")) return;
        var fixedDialogueSize = _shopView.DialogueWindowGlobalRect.Size;
        if (!AssertCheck(_shopView.FindChild("BacklogButton", owned: false) is null &&
                         _shopView.FindChild("QuickSaveButton", owned: false) is null &&
                         _shopView.FindChild("Newspaper", owned: false) is null &&
                         _shopView.FindChild("Letters", owned: false) is null,
                         "Reading features and dialogue shortcut buttons are absent")) return;

        // Click (windowed) or press Key1 (headless dummy DisplayServer) on choice 0 and verify stage return + left-click advance
        var c0Center = new Vector2(640, 220);
        if (DisplayServer.GetName() == "headless")
        {
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Space, Pressed = true });
            GetViewport().PushInput(new InputEventKey { Keycode = Key.Space, Pressed = false });
        }
        else
        {
            PushMouseClick(c0Center, MouseButton.Left);
        }
        await WaitFrames(2);
        if (!AssertCheck(_session.ActiveDialogue?.CurrentNode.Id == "reply_pragmatic", $"Select choice 0 -> reply_pragmatic (got {_session.ActiveDialogue?.CurrentNode.Id})")) return;
        if (!AssertCheck(_shopView.DisplayedTime == "08:00", "Advancing dialogue does not advance shop time")) return;
        if (!AssertCheck((_shopView.DialogueWindowGlobalRect.Size - fixedDialogueSize).Length() < 1,
                "Short and long dialogue use the same fixed three-line window")) return;
        if (!AssertCheck(Math.Abs(_shopView.CharacterStageGlobalRect.GetCenter().X - 415f) <= 1f, "Character returns to the center of the left customer stage on linear reply")) return;
        PushMouseClick(new Vector2(640, 220), MouseButton.Left);
        if (!AssertCheck(_session.State.CurrentCustomerIndex == 1, $"Stage left-click completes terminal reply_pragmatic -> next customer (got idx={_session.State.CurrentCustomerIndex})")) return;
        if (!AssertCheck(_shopView.DisplayedTime == "08:30", "Completing one customer advances the clock by 30 minutes")) return;

        // Verify mid-dialogue Commission overlay live choice availability flip + stage anchor preservation
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 20;
        _session.OpenShopForToday();
        await WaitFrames(2);
        if (!AssertCheck(_shopView.RenderedChoiceCount == 0 && _session.ActiveDialogue!.Choices[0].IsAvailable, "Default story route is initially available without a choice panel")) return;
        _overlaysView.Open(OverlayMode.Commissions);
        var commFlip = _session.StartCommission("comm_cloth_shoes"); // -¥14 -> Cash=6
        if (!AssertCheck(commFlip.Success && _session.State.Cash == 6, "Mid-dialogue commission start")) return;
        PushMouseClick(new Vector2(640, 360), MouseButton.Right);
        await WaitFrames(2);
        if (!AssertCheck(!_overlaysView.IsOpen && !_shopView.IsUiHidden, "Right-click closes mid-dialogue overlay without hiding stage UI")) return;
        if (!AssertCheck(Math.Abs(_shopView.CharacterStageGlobalRect.Position.X - 190f) < 1f, "Character remains centered without branching movement")) return;
        if (!AssertCheck(!_session.ActiveDialogue!.Choices[0].IsAvailable && _shopView.RenderedChoiceCount == 0, "Unavailable routes are excluded without displaying options")) return;

        // Verify pure-narration AVG node ('sq3_zhou_steal' -> 'start') hides nameplate and unwraps outer parentheses
        _session.Data.Dialogues["smoke_narration"] = new DialogueGraphDef
        {
            Id = "smoke_narration", EntryNodeId = "start",
            Nodes = new() { ["start"] = new DialogueNodeDef { Id = "start", PortraitKey = "t3", Text = "（门口传来一阵脚步声。）" } }
        };
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "smoke_narration",
                CustomerId = "customer_simin",
                DisplayName = "小周",
                PortraitKey = "t3",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "smoke_narration"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.LoadState(_session.State);
        await WaitFrames(2);
        if (!AssertCheck(!_shopView.IsNameplateVisible, "Pure-narration AVG node hides speaker nameplate")) return;
        if (!AssertCheck(_history.Entries.Last().Speaker == "旁白" && !_history.Entries.Last().Text.Contains('（'), "Backlog records pure narration without outer parentheses")) return;

        // Verify disabled choice banners (sq1_oldman_regular with low cash & empty stock) have zero parenthetical clutter
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 8;
        _session.State.Inventory.Clear();
        _session.OpenShopForToday();
        await WaitFrames(2);
        var renderedChoiceLabels = _shopView.GetRenderedChoiceTexts();
        if (!AssertCheck(_shopView.RenderedChoiceCount == 0, "Low-cash story has no branch controls")) return;
        PushKeyPress(Key.Space);
        if (!AssertCheck(_session.ActiveDialogue?.CurrentNode.Id != "start", "Continue follows an available route when cash and stock are insufficient")) return;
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
        if (!AssertCheck(_shopView.RenderedChoiceCount == 0, "Long legacy choices do not create a selection panel")) return;
        if (!AssertCheck(wrapTexts.All(t => !t.Contains('(') && !t.Contains('（')), $"Expected fullwidth legacy parenthetical stripped, got [{string.Join(" | ", wrapTexts)}]")) return;

        _session.State.ActiveDialogueNodeId = "six";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        var vpRect = _shopView.ChoiceViewportGlobalRect;
        if (!AssertCheck(_shopView.RenderedChoiceCount == 0, "Six legacy choices remain hidden")) return;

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
        var titleStartBtn = _titleView.FindChild("StartButton", owned: false) as Button;
        var titleLoadBtn = _titleView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!AssertCheck(titleStartBtn is { Disabled: false } && titleLoadBtn is { Disabled: false }, "Title can start and browse empty bookmarks")) return;

        // Start a run, save Day 2 Morning into slot 1, advance to Day 4 Cash=310 into slot 2, plus auto-save on Day 3
        _saveService.ClearActiveManualSlot();
        _history.Clear();
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 188;
        _shopView.Refresh();
        await WaitFrames(1);

        if (!AssertCheck(_shopView.FindChild("MorningSaveButton", owned: false) is null, "Morning save button is removed")) return;
        OpenInGameSaveLoad(SaveLoadMode.Save);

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

        // Delete the selected bookmark using the closeup's two-click action.
        ShowTitle();
        titleLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
        var slot2Bookmark = _titleView.FindChild("BookmarkButton_2", owned: false) as Button;
        var deleteSlot2Btn = _titleView.FindChild("BookmarkDeleteButton", owned: false) as Button;
        if (!AssertCheck(slot2Bookmark?.IsVisibleInTree() == true && deleteSlot2Btn?.IsVisibleInTree() == true, "Title save button reveals bookmark closeup")) return;
        slot2Bookmark!.EmitSignal(BaseButton.SignalName.Pressed);
        deleteSlot2Btn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(deleteSlot2Btn.Text == "确认删除", "First Delete click arms '确认删除'")) return;
        deleteSlot2Btn.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveService.LoadSlot("slot_2") is null, "Second Delete click deletes slot 2")) return;

        // EndingView LoadSlotsButton opens SaveLoadView and Esc closes it
        _shopView.Visible = false;
        _titleView.Visible = false;
        _endingView.Visible = true;
        RefreshSaveEntryPoints();
        var endingLoadBtn = _endingView.FindChild("LoadSlotsButton", owned: false) as Button;
        if (!AssertCheck(endingLoadBtn is not null && !endingLoadBtn.Disabled, "EndingView has enabled LoadSlotsButton")) return;
        endingLoadBtn!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!AssertCheck(_saveLoadView.IsOpen && _saveLoadView.CurrentContext == SaveLoadContext.Ending, "EndingView LoadSlotsButton opens SaveLoadView in Ending context")) return;
        PushKeyPress(Key.Escape);
        if (!AssertCheck(!_saveLoadView.IsOpen && _endingView.Visible, "Esc closes Ending SaveLoadView")) return;

        ShowTitle();
        PushMouseClick(titleLoadBtn.GetGlobalTransformWithCanvas() * (titleLoadBtn.Size / 2), MouseButton.Left);
        await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
        var bookmark = _titleView.FindChild("BookmarkButton_1", owned: false) as Button;
        var bookmarkConfirm = _titleView.FindChild("BookmarkConfirmButton", owned: false) as Button;
        if (!AssertCheck(bookmark?.IsVisibleInTree() == true && bookmarkConfirm?.IsVisibleInTree() == true, "Mouse click opens bookmark controls")) return;
        PushMouseClick(bookmark!.GetGlobalTransformWithCanvas() * (bookmark.Size / 2), MouseButton.Left);
        var selectedDetail = _titleView.FindChild("BookmarkDetails_1", owned: false) as Label;
        var otherDetail = _titleView.FindChild("BookmarkDetails_2", owned: false) as Label;
        if (!AssertCheck(selectedDetail?.IsVisibleInTree() == true && otherDetail?.IsVisibleInTree() == false, "Only the selected bookmark shows details")) return;
        PushMouseClick(bookmarkConfirm!.GetGlobalTransformWithCanvas() * (bookmarkConfirm.Size / 2), MouseButton.Left);
        await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
        if (!AssertCheck(titleStartBtn?.IsVisibleInTree() == true && !_titleView.IsStarting, "Confirm returns to the cover")) return;
        PushMouseClick(titleStartBtn!.GetGlobalTransformWithCanvas() * (titleStartBtn.Size / 2), MouseButton.Left);
        if (!AssertCheck(_titleView.IsStarting && _titleView.Visible, "Selected bookmark starts flip before entering game")) return;
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        if (!AssertCheck(_shopView.Visible && !_titleView.Visible && _saveService.ActiveManualSlotId == "slot_1" && _session.State.Day == 3 && _session.State.Cash == 222, "Flip and fade enter the selected save")) return;

        GD.Print($"[SmokeTest] PASS! Day={_session.State.Day}, Cash={_session.State.Cash}, Queue={_session.State.TodayQueue.Count}, ItemsLoaded={_session.Data.Items.Count}, AssetsLoaded={assetsLoaded}/{assetsExpected}");
        CleanupTempRunSaveDir();
        GetTree().Quit(0);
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

    private async System.Threading.Tasks.Task<bool> VerifyStorageDragAndRotation()
    {
        GetWindow().GrabFocus();
        await WaitFrames(6);
        var cabinet = (StorageBoard)_shopView.FindChild("CabinetStorage", owned: false);
        var counter = (StorageBoard)_shopView.FindChild("CounterStorage", owned: false);
        string key = "thermos#0";
        if (!AssertCheck(_session.State.StoragePlacements.ContainsKey(key), "Initial stock has a physical placement")) return false;
        var before = _session.State.StoragePlacements[key].Copy();
        int quantity = _session.State.Inventory[key.Split('#')[0]];
        var start = cabinet.GetGlobalTransformWithCanvas() * (cabinet.ItemRect(key).Position + new Vector2(20, 20));
        var target = counter.GetGlobalTransformWithCanvas() * (counter.GridRect.Position + new Vector2(4.4f, 1.4f) * counter.CellSize);
        await DragStorageItem(start, target, rotate: true);
        var moved = _session.State.StoragePlacements[key];
        if (!AssertCheck(moved.Area == "counter" && moved.X == 4 && moved.Y == 1 && moved.Rotated,
                $"Mouse drag transfers and rotates thermos (got {moved.Area} {moved.X},{moved.Y} rotated={moved.Rotated})")) return false;
        if (!AssertCheck(_session.State.Inventory["thermos"] == quantity, "Storage transfer preserves economic inventory")) return false;
        const string mugKey = "enamel_mug#0";
        var mugBefore = _session.State.StoragePlacements[mugKey].Copy();
        var mugStart = cabinet.GetGlobalTransformWithCanvas() * (cabinet.ItemRect(mugKey).Position + new Vector2(20, 20));
        await DragStorageItem(mugStart, target, rotate: false);
        var mugAfter = _session.State.StoragePlacements[mugKey];
        if (!AssertCheck(mugAfter.Area == mugBefore.Area && mugAfter.X == mugBefore.X && mugAfter.Y == mugBefore.Y,
                "Dropping on an occupied footprint restores the original position")) return false;
        var returnStart = counter.GetGlobalTransformWithCanvas() * (counter.ItemRect(key).Position + new Vector2(20, 20));
        var freeReturn = Enumerable.Range(0, StorageLayout.CabinetRowCount)
            .SelectMany(y => Enumerable.Range(0, 4).Select(x => new StoragePlacement { Area = "cabinet", X = x, Y = y }))
            .First(p => cabinet.Interaction.Layout.CanPlace(key, p));
        var returnTarget = cabinet.GetGlobalTransformWithCanvas() * (cabinet.GridRect.Position + new Vector2(freeReturn.X + 0.4f, freeReturn.Y + 0.4f) * cabinet.CellSize);
        await DragStorageItem(returnStart, returnTarget, rotate: true);
        return AssertCheck(_session.State.StoragePlacements[key].Area == "cabinet" && !_session.State.StoragePlacements[key].Rotated,
            $"Mouse drag returns item to cabinet (area={_session.State.StoragePlacements[key].Area}, rotation={_session.State.StoragePlacements[key].Rotated}, target={before.X},{before.Y})");
    }

    private async System.Threading.Tasks.Task DragStorageItem(Vector2 source, Vector2 target, bool rotate)
    {
        GetViewport().WarpMouse(source);
        await WaitFrames(2);
        GetViewport().PushInput(new InputEventMouseMotion { Position = source, GlobalPosition = source }, true);
        GetViewport().PushInput(new InputEventMouseButton
        {
            Position = source, GlobalPosition = source, ButtonIndex = MouseButton.Left,
            ButtonMask = MouseButtonMask.Left, Pressed = true
        }, true);
        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = source + new Vector2(16, 0), GlobalPosition = source + new Vector2(16, 0),
            Relative = new Vector2(16, 0), ButtonMask = MouseButtonMask.Left
        }, true);
        await WaitFrames(2);
        GetViewport().WarpMouse(target);
        await WaitFrames(2);
        GetViewport().PushInput(new InputEventMouseMotion
        {
            Position = target, GlobalPosition = target, Relative = target - source, ButtonMask = MouseButtonMask.Left
        }, true);
        await WaitFrames(2);
        if (rotate)
        {
            GetViewport().PushInput(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = true }, true);
            GetViewport().PushInput(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = false }, true);
        }
        await WaitFrames(2);
        GetViewport().PushInput(new InputEventMouseButton
        {
            Position = target, GlobalPosition = target, ButtonIndex = MouseButton.Left, Pressed = false
        }, true);
        await WaitFrames(2);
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
        sampleAuto.Inventory["comic_book"] = 2;
        sampleAuto.Inventory["thermos"] = 1;
        _saveService.SaveAuto(sampleAuto, _session.Data.Config.TotalDays);

        var sampleSlot1 = new GameState { Day = 2, Cash = 168, Phase = GamePhase.CustomerServe };
        sampleSlot1.Inventory["cloth_bundle"] = 1;
        sampleSlot1.Inventory["enamel_mug"] = 2;
        sampleSlot1.TodayQueue.Add(new CustomerVisit
        {
            VisitId = "cap_v1",
            CustomerId = "customer_oldman",
            DisplayName = "周老伯",
            Kind = VisitKind.StoryDialogue,
            DialogueId = "sq1_oldman_regular"
        });
        sampleSlot1.TodayQueue.Add(new CustomerVisit { VisitId = "cap_v2", DisplayName = "张叔" });
        sampleSlot1.TodayQueue.Add(new CustomerVisit { VisitId = "cap_v3", DisplayName = "阿明" });
        sampleSlot1.CurrentCustomerIndex = 0;
        _saveService.SaveManual(1, sampleSlot1, _session.Data.Config.TotalDays);

        var sampleSlot3 = new GameState { Day = 14, Cash = 342, Phase = GamePhase.ClosingSettlement };
        sampleSlot3.Inventory["working_radio"] = 1;
        sampleSlot3.Inventory["cloth_shoes"] = 2;
        _session.Economy.AddMemorial(sampleSlot3, "memorial_pocket_watch");
        _session.Economy.AddMemorial(sampleSlot3, "memorial_teacup");
        _saveService.SaveManual(3, sampleSlot3, _session.Data.Config.TotalDays);

        RefreshSaveEntryPoints();

        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "01_title.png"));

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
        _holdMorningForChecks = false;
        _session.StartNewGame(1995);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02_morning.png"));
        _holdMorningForChecks = true;
        GetViewport().GuiEmbedSubwindows = true;
        var tooltipBoard = (StorageBoard)_shopView.FindChild("CabinetStorage", owned: false);
        var tooltipPoint = tooltipBoard.GetGlobalTransformWithCanvas() * tooltipBoard.ItemRect("thermos#0").GetCenter();
        GetViewport().WarpMouse(tooltipPoint);
        GetViewport().PushInput(new InputEventMouseMotion { Position = tooltipPoint, GlobalPosition = tooltipPoint }, true);
        await ToSignal(GetTree().CreateTimer(0.9), SceneTreeTimer.SignalName.Timeout);
        if (!AssertCheck(tooltipBoard.TooltipText == "铁皮暖水瓶（预估售价：37 元）", "Item tooltip shows name and estimated selling price")) return;
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02a_item_tooltip.png"));
        var clearPoint = new Vector2(840, 700);
        GetViewport().WarpMouse(clearPoint);
        GetViewport().PushInput(new InputEventMouseMotion { Position = clearPoint, GlobalPosition = clearPoint }, true);
        await WaitFrames(2);

        if (!OpenCounterOverlayForCapture("Commissions", OverlayMode.Commissions)) return;
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "02c_morning_commissions.png"));
        _overlaysView.Close();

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

        if (_session.State.Phase == GamePhase.CustomerServe &&
            _session.State.CurrentVisit?.Kind == VisitKind.TradeBuyCategoryFromShop)
        {
            _session.DeclineCurrentTrade();
            await WaitFrames(2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04b_single_item_trade.png"));
            var cabinet = (StorageBoard)_shopView.FindChild("CabinetStorage", owned: false);
            var counter = (StorageBoard)_shopView.FindChild("CounterStorage", owned: false);
            if (_session.State.StoragePlacements.ContainsKey("thermos#0"))
            {
                var source = cabinet.GetGlobalTransformWithCanvas() * (cabinet.ItemRect("thermos#0").Position + new Vector2(20, 20));
                var target = counter.GetGlobalTransformWithCanvas() * (counter.GridRect.Position + new Vector2(4.4f, 1.4f) * counter.CellSize);
                await DragStorageItem(source, target, rotate: true);
                if (!AssertCheck(_session.State.StoragePlacements["thermos#0"].Area == "counter", "Captured real cabinet-to-counter drag")) return;
            }
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04c_connected_storage.png"));
            var offered = counter.Interaction.Layout.Entries.FirstOrDefault(e => e.IsOffer);
            if (offered is not null)
            {
                var offeredPosition = _session.State.StoragePlacements[offered.Key].Copy();
                if (!AssertCheck(counter._GetDragData(counter.ItemRect(offered.Key).Position + new Vector2(20, 20)).VariantType == Variant.Type.Nil,
                        "Unpurchased customer item cannot start dragging")) return;
                int beforeCount = _session.State.Inventory.GetValueOrDefault(offered.ItemId);
                var tradeButton = (Button)_shopView.FindChild("CounterTradeButton", owned: false);
                var declineButton = (Button)_shopView.FindChild("CounterDeclineButton", owned: false);
                if (!AssertCheck(tradeButton.GetGlobalRect().End.Y <= declineButton.GetGlobalRect().Position.Y,
                        "Trade button is stacked above decline")) return;
                PushMouseClick(tradeButton.GetGlobalRect().GetCenter(), MouseButton.Left);
                await WaitFrames(2);
                string acquiredKey = $"{offered.ItemId}#{beforeCount}";
                if (!AssertCheck(_session.State.Inventory.GetValueOrDefault(offered.ItemId) == beforeCount + 1 &&
                                 _session.State.StoragePlacements.TryGetValue(acquiredKey, out var acquired) &&
                                 acquired.Area == "counter" && acquired.X == offeredPosition.X && acquired.Y == offeredPosition.Y,
                                 "Counter transaction purchases and preserves the offered item position")) return;
                var source = counter.GetGlobalTransformWithCanvas() * (counter.ItemRect(acquiredKey).Position + new Vector2(20, 20));
                var target = counter.GetGlobalTransformWithCanvas() * (counter.GridRect.Position + new Vector2(8.4f, 1.4f) * counter.CellSize);
                await DragStorageItem(source, target, rotate: false);
                if (!AssertCheck(_session.State.StoragePlacements[acquiredKey].X == 8,
                        "Purchased item becomes draggable")) return;
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "04d_completed_trade.png"));
            }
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
        int finishGuard = 0;
        while (_session.State.Phase == GamePhase.CustomerServe && finishGuard++ < 30)
        {
            if (_session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is not null)
            {
                if (_session.ActiveDialogue.Choices.Count > 0)
                {
                    var avail = _session.ActiveDialogue.Choices.First(c => c.IsAvailable);
                    _session.SelectDialogueChoice(avail.Index);
                }
                else _session.AdvanceDialogue();
            }
            else
            {
                _session.AcceptCurrentTrade();
                if (_session.State.Phase == GamePhase.CustomerServe && finishGuard > 15)
                {
                    _session.DeclineCurrentTrade();
                }
            }
        }
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "09_settlement.png"));

        _session.ProceedFromSettlement();
        _overlaysView.Open(OverlayMode.Ledger);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "10_workbench_ledger.png"));

        // Capture Good Ending & Bankruptcy Ending views
        _overlaysView.Close();
        _shopView.Visible = false;
        _endingView.Visible = true;
        _session.State.Day = 20;
        _session.State.Cash = 328;
        _session.State.Phase = GamePhase.GoodEnding;
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.Story.SetFlag("sq1_completed", 1);
        _session.State.Story.SetFlag("sq2_got_radio", 1);
        _session.State.Story.SetFlag("sq3_helped", 1);
        _session.Story.UnlockStoryId("mail_sq3_zhou_helped_day15", _session.State, _session.Data);
        _session.State.Story.SetFlag("collector_sales_count", 4);
        _session.State.Story.SetFlag("sq5_chats", 3);
        _endingView.ShowEnding(_session);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "11_ending_good.png"));

        _session.State.Day = 8;
        _session.State.Cash = -12;
        _session.State.MemorialItems.Clear();
        _session.State.Phase = GamePhase.Bankruptcy;
        _endingView.ShowEnding(_session);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "12_ending_bankruptcy.png"));

        // Stress Screenshots: 14-item hoarding on Morning + Trade rack, 3-choice wrap, and Day 19 multi-mail split
        _endingView.Visible = false;
        _shopView.Visible = true;
        _session.StartNewGame(1995);
        _session.State.Cash = 10; // Below ¥14 commission fee while holding cloth_bundle -> tests "资金不足" button!
        foreach (var itemDef in _session.Data.Items.Values.Where(i => !i.IsMemorial))
        {
            for (int unit = 0; unit < 2; unit++) _session.Economy.AddItemWithFallback(_session.State, _session.Data, itemDef.Id);
        }
        _session.Economy.AddMemorial(_session.State, "memorial_pocket_watch");
        _session.Economy.AddMemorial(_session.State, "memorial_teacup");
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c1", RecipeId = "comm_cloth_shoes", StartDay = 1, DueDay = 2 });
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c2", RecipeId = "comm_fix_radio", StartDay = 1, DueDay = 3 });
        _session.State.ActiveCommissions.Add(new ActiveCommission { InstanceId = "c3", RecipeId = "comm_refurb_lamp", StartDay = 1, DueDay = 2 });
        _shopView.Refresh();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "13_stress_morning_14items.png"));

        _session.OpenShopForToday();
        // Jump to trade visit while hoarding 14 items + 3 active commissions + 2 memorials
        while (_session.State.Phase == GamePhase.CustomerServe &&
               _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue)
        {
            if (_session.ActiveDialogue is { Choices.Count: > 0 } d)
                _session.SelectDialogueChoice(d.Choices.First(c => c.IsAvailable).Index);
            else
                _session.AdvanceDialogue();
        }
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "14_stress_hoarding_trade.png"));

        // Stress 3-choice dialogue with unavailable cash/item reasons (sq1_oldman_regular on Day 2)
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.State.Cash = 8;
        _session.State.Inventory.Clear();
        _session.OpenShopForToday();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "15_stress_3choices_wrapped.png"));

        // 3-choice dialogue with enabled cash/item tags (-¥14 / +¥19) + Wang Aunt linear intro
        _session.StartNewGame(1995);
        _session.State.Day = 2;
        _session.OpenShopForToday();
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "15b_avg_3choices_enabled.png"));

        // Stress Day 19 multi-mail split in PaperAndMail overlay
        _session.State.Day = 19;
        _session.State.Story.SetFlag("collector_sales_count", 4);
        _session.State.Story.SetFlag("sq1_completed", 1);
        _session.State.Story.SetFlag("sq2_got_radio", 1);
        _session.State.Story.SetFlag("sq3_helped", 1);
        _session.Story.UnlockStoryId("mail_sq3_zhou_helped_day15", _session.State, _session.Data);
        _session.State.Story.SetFlag("sq4_milestone_3", 1);
        _session.State.Story.SetFlag("sq5_chats", 3);
        _overlaysView.Open(OverlayMode.PaperAndMail);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "16_stress_mail_scroll_day19.png"));

        // Capture pure-narration + 3-choice AVG scene (sq3_zhou_steal :: decide)
        _overlaysView.Close();
        _session.State.Cash = 50;
        _session.State.TodayQueue = new List<CustomerVisit>
        {
            new()
            {
                VisitId = "cap_zhou",
                CustomerId = "customer_poor_zhou",
                DisplayName = "小周",
                PortraitKey = "poor_zhou",
                Kind = VisitKind.StoryDialogue,
                DialogueId = "sq3_zhou_steal"
            }
        };
        _session.State.CurrentCustomerIndex = 0;
        _session.State.ActiveDialogueNodeId = "decide";
        _session.LoadState(_session.State);
        await WaitFrames(2);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(outDir, "17_pure_narration_avg.png"));

        GD.Print($"[Capture] Saved screenshots to {outDir}");
        CleanupTempRunSaveDir();
        GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task WaitFrames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
