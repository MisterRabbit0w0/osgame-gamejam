using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;
#if DEBUG
using Shopkeeper.GodotUI.Debug;
#endif
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI;

public partial class GameRoot : Control
{
    private const float QuickLoadConfirmSeconds = 3.0f;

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
    private ColorRect _sceneFade = null!;
    private Tween? _sceneFadeTween;
    private CenterContainer _systemToastHost = null!;
    private Tween? _systemToastTween;
    private int _lastAutoSavedDay;
    private bool _isLoadingSave;
    private bool _selectInitialTitleSlot;
    private string? _quickLoadArmedSlotId;
    private float _quickLoadArmedTimer;
    private string _lastQuickToastText = string.Empty;
#if DEBUG
    private DebugHarnessSession? _debugHarness;
    internal bool IsQuickLoadArmed => !string.IsNullOrEmpty(_quickLoadArmedSlotId);
    internal string LastQuickToastText => _lastQuickToastText;
    internal void SetSceneFadeOverlayAlphaForCapture(float alpha)
    {
        _sceneFadeTween?.Kill();
        if (_sceneFade is not null)
        {
            _sceneFade.Color = new Color(0f, 0f, 0f, Math.Clamp(alpha, 0f, 1f));
        }
    }
#endif

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = ShopTheme.BuildTheme();

#if DEBUG
        _debugHarness = DebugHarnessSession.TryPrepareFromArgs(_settingsService, _saveService);
#endif

        var data = DataLoader.LoadGameData();
        AssetCatalog.ConfigureItemIcons(data);
        ShopTheme.ItemTooltipProvider = id => data.GetItem(id) is { } item
            ? (item.IsNonSellableKeepsake ? item.Name : $"{item.Name}（预估售价：{item.SellPrice} 元）")
            : null;
        _session = new GameSession(data);
        _session.StateChanged += OnStateChanged;
        _session.NotificationRaised += OnSessionNotification;
        _saveService.Initialize(data.Config.TotalDays);
        _ = _saveService.RefreshSlotsAsync();
        _saveService.SlotsChanged += OnSaveSlotsChanged;
        _saveService.SlotWriteFailed += OnSlotWriteFailed;

        _titleView = new TitleView();
        _titleView.StartNewGameRequested += StartFreshGame;
        _titleView.LoadSaveRequested += (slotId, transition) => _ = LoadSaveSlotAsync(slotId, transition: transition);
        _titleView.DeleteSaveRequested += DeleteSaveSlot;
        _titleView.OpenSettingsRequested += () =>
        {
            Sfx.Play(SfxId.Paper);
            _settingsView.Open(SettingsContext.Title);
        };
        _titleView.QuitRequested += () => GetTree().Quit();
        AddChild(_titleView);

        _settingsView = new SettingsView();
        _settingsView.Bind(_settingsService);
        _settingsView.QuickSaveRequested += SaveQuickFromSettings;
        _settingsView.QuickLoadRequested += () => TryQuickLoad(requireConfirmInGame: false);
        _settingsView.SaveRequested += () => OpenInGameSaveLoad(SaveLoadMode.Save);
        _settingsView.LoadRequested += () => OpenInGameSaveLoad(SaveLoadMode.Load);
        _settingsView.ReturnToTitleRequested += ShowTitle;
        _settingsView.QuitRequested += () => GetTree().Quit();

        _saveLoadView = new SaveLoadView();
        _saveLoadView.Bind(_saveService, _session);
        _saveLoadView.QuickSaveRequested += SaveQuickFromModal;
        _saveLoadView.SaveToManualSlotRequested += SaveToManualSlot;
        _saveLoadView.LoadFromSlotRequested += slotId => _ = LoadSaveSlotAsync(slotId);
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
            IsOverlayBlockingInput = () => _isLoadingSave || _overlaysView.IsOpen || _settingsView.IsOpen || _saveLoadView.IsOpen
        };
        _shopView.Bind(_session);
        _settingsService.SettingsChanged += _shopView.ApplySettings;
        _shopView.OpenCommissionsRequested += () => OpenOverlay(OverlayMode.Commissions);
        _shopView.OpenBacklogRequested += () => OpenOverlay(OverlayMode.Backlog);
        _shopView.OpenSettingsRequested += OpenInGameSettings;
        _shopView.ConfirmCounterLeaveRequested += (confirmText, bodyContext, onConfirmed) =>
        {
            _overlaysView.OpenCounterLeaveConfirm(confirmText, bodyContext, onConfirmed);
            _shopView.SetActiveOverlay(_overlaysView.IsOpen ? _overlaysView.CurrentMode : OverlayMode.None);
        };
        _shopView.ChoiceSelectedForLog += text =>
            _history.RecordLine(_session.State.Day, "李霏", text, LogEntryKind.Choice);
        AddChild(_shopView);

        _endingView = new EndingView { Visible = false };
        _endingView.ReturnToTitleRequested += ShowTitle;
        _endingView.OpenSettingsRequested += () =>
        {
            Sfx.Play(SfxId.Paper);
            _settingsView.Open(SettingsContext.Ending);
        };
        _endingView.OpenLoadSlotsRequested += () =>
        {
            Sfx.Play(SfxId.Paper);
            _saveLoadView.Open(SaveLoadContext.Ending, SaveLoadMode.Load);
            _ = _saveService.RefreshSlotsAsync();
        };
        _endingView.QuickLoadRequested += () => TryQuickLoad(requireConfirmInGame: false);
        AddChild(_endingView);

        AddChild(_overlaysView);
        AddChild(_settingsView);
        AddChild(_saveLoadView);

        _sceneFade = new ColorRect
        {
            Name = "SceneFadeCurtain",
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_sceneFade);
        ShopTheme.FillParent(_sceneFade);

        _systemToastHost = new CenterContainer
        {
            Name = "SystemToastHost",
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetTop = 18,
            OffsetBottom = 56,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_systemToastHost);

        _settingsService.Initialize();
#if DEBUG
        _debugHarness?.OnAfterSettingsInitialized();
#endif
        Sfx.Init(this);
        BgmPlayer.Init(this);
        ShowTitle();

#if DEBUG
        if (_debugHarness is not null)
        {
            _debugHarness.Start(new DebugHarnessContext(
                host: this,
                session: _session,
                history: _history,
                settingsService: _settingsService,
                saveService: _saveService,
                titleView: _titleView,
                shopView: _shopView,
                overlaysView: _overlaysView,
                endingView: _endingView,
                settingsView: _settingsView,
                saveLoadView: _saveLoadView,
                showTitle: ShowTitle,
                refreshSaveEntryPoints: () => RefreshSaveEntryPoints(chooseTitleSlot: false),
                openInGameSettings: OpenInGameSettings,
                openInGameSaveLoad: OpenInGameSaveLoad,
                cleanupTempRunSaveDir: _debugHarness.CleanupTempRunSaveDir,
                isQuickLoadArmed: () => IsQuickLoadArmed,
                getLastQuickToastText: () => LastQuickToastText));
        }
#endif
    }

    public override void _ExitTree()
    {
        _saveService.SlotsChanged -= OnSaveSlotsChanged;
        _saveService.SlotWriteFailed -= OnSlotWriteFailed;
        _saveService.FlushPendingWrites();
        Sfx.Shutdown();
        BgmPlayer.Shutdown();
#if DEBUG
        _debugHarness?.CleanupTempRunSaveDir();
#endif
    }

    public override void _Process(double delta)
    {
        if (_quickLoadArmedTimer > 0f)
        {
            _quickLoadArmedTimer -= (float)delta;
            if (_quickLoadArmedTimer <= 0f)
            {
                ClearQuickLoadArmed();
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            if (keyEvent.Keycode == Key.Escape)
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
                    if (!_titleView.TryCloseBookmarks())
                    {
                        _settingsView.Open(SettingsContext.Title);
                    }
                    GetViewport().SetInputAsHandled();
                }
                return;
            }

            if (keyEvent.CtrlPressed || keyEvent.AltPressed || keyEvent.ShiftPressed || keyEvent.MetaPressed)
            {
                return;
            }

            if (_settingsView.IsOpen || _saveLoadView.IsOpen)
            {
                return;
            }

            if (keyEvent.Keycode == Key.F5)
            {
                if (_shopView.Visible &&
                    CanSaveCurrentPhase() &&
                    !_shopView.IsUiHidden &&
                    !GetViewport().GuiIsDragging())
                {
                    TryQuickSave();
                    GetViewport().SetInputAsHandled();
                }
                return;
            }

            if (keyEvent.Keycode == Key.F9)
            {
                if ((_titleView.Visible && _titleView.IsStarting) ||
                    (_shopView.Visible && (_shopView.IsUiHidden || GetViewport().GuiIsDragging())))
                {
                    return;
                }

                TryQuickLoad(requireConfirmInGame: true);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private bool CanSaveCurrentPhase() =>
        _session.State.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours;

    private bool ShouldAutoSaveToday(GamePhase phase)
    {
#if DEBUG
        if (_debugHarness?.SuppressAutoSave == true) return false;
#endif
        return _settingsService.Current.AutoSaveDaily &&
               phase == GamePhase.MorningBriefing &&
               _session.State.Day != _lastAutoSavedDay;
    }

    private string? GetQuickLoadDigest()
    {
        var quick = _saveService.GetQuickLoadTarget();
        return quick?.Metadata is { } meta ? GameSaveService.FormatDayPhaseDigest(meta) : null;
    }

    private void ClearQuickLoadArmed()
    {
        _quickLoadArmedSlotId = null;
        _quickLoadArmedTimer = 0f;
    }

    private void ClearSystemToast()
    {
        _systemToastTween?.Kill();
        _systemToastTween = null;
        ShopTheme.ClearChildrenImmediate(_systemToastHost);
    }

    private void ShowQuickToast(string text, SessionNotificationKind kind = SessionNotificationKind.Info)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _lastQuickToastText = text;

        if (_shopView.Visible && !_overlaysView.IsOpen && !_settingsView.IsOpen && !_saveLoadView.IsOpen)
        {
            ClearSystemToast();
            _shopView.ShowQuickStatusToast(text, kind);
            return;
        }

        if (_systemToastHost is null || !IsInsideTree()) return;
        ClearSystemToast();

        var accentColor = kind switch
        {
            SessionNotificationKind.Warning or SessionNotificationKind.CounterItemStolen => new Color("D86452"),
            SessionNotificationKind.TradeSold => new Color("7CC485"),
            _ => ShopTheme.StageInkBrass
        };
        var textColor = kind is SessionNotificationKind.Warning or SessionNotificationKind.CounterItemStolen
            ? new Color("F6CFC7")
            : ShopTheme.StageInk;

        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 14, 6, 6, 14, 1, ShopTheme.RadiusSmall);
        style.BorderWidthLeft = 3;
        style.BorderColor = accentColor;
        card.AddThemeStyleboxOverride("panel", style);

        var lbl = ShopTheme.MakeLabel(text, 13, textColor);
        lbl.MouseFilter = MouseFilterEnum.Ignore;
        card.AddChild(lbl);
        _systemToastHost.AddChild(card);

        _systemToastTween = CreateTween();
        _systemToastTween.TweenInterval(2.6f);
        _systemToastTween.TweenProperty(card, "modulate:a", 0f, 0.35f);
        _systemToastTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(card))
            {
                card.GetParent()?.RemoveChild(card);
                card.QueueFree();
            }
        }));
    }

    private void OpenInGameSettings()
    {
        ClearQuickLoadArmed();
        Sfx.Play(SfxId.Paper);
        bool canSave = CanSaveCurrentPhase();
        bool canLoad = _saveService.HasAnySlotEntry();
        _settingsView.Open(SettingsContext.InGame, canSave, canLoad, GetQuickLoadDigest());
        _ = _saveService.RefreshSlotsAsync();
    }

    private void OpenInGameSaveLoad(SaveLoadMode mode)
    {
        ClearQuickLoadArmed();
        Sfx.Play(SfxId.Paper);
        _settingsView.Close();
        _saveLoadView.Open(SaveLoadContext.InGame, mode, canSave: CanSaveCurrentPhase());
        _ = _saveService.RefreshSlotsAsync();
    }

    private void OpenOverlay(OverlayMode mode)
    {
        Sfx.Play(SfxId.Paper);
        _overlaysView.Open(mode);
        _shopView.SetActiveOverlay(_overlaysView.IsOpen ? _overlaysView.CurrentMode : OverlayMode.None);
    }

    private void StartFreshGame()
    {
        ClearQuickLoadArmed();
        ClearSystemToast();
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

    private void OnSessionNotification(SessionNotification notification)
    {
        if (_session.State.Phase is GamePhase.Title or GamePhase.Bankruptcy or GamePhase.GoodEnding) return;
        if (notification.Kind is SessionNotificationKind.TradeBought
            or SessionNotificationKind.TradeSold
            or SessionNotificationKind.TradeDeclined
            or SessionNotificationKind.ItemAcquired
            or SessionNotificationKind.ItemDelivered
            or SessionNotificationKind.ItemDiscarded
            or SessionNotificationKind.MemorialAcquired
            or SessionNotificationKind.CashAdjusted
            or SessionNotificationKind.CommissionStarted
            or SessionNotificationKind.CommissionClaimed)
        {
            _history.RecordLine(_session.State.Day, "柜台", notification.Text, LogEntryKind.Trade);
        }
        else if (notification.Kind is SessionNotificationKind.Milestone or SessionNotificationKind.CounterItemStolen)
        {
            _history.RecordLine(_session.State.Day, "小铺", notification.Text, LogEntryKind.Notice);
        }
    }

    private void PlaySceneFadeIn(float duration = 0.38f)
    {
        if (_sceneFade is null || !IsInsideTree()) return;
        _sceneFadeTween?.Kill();
#if DEBUG
        if (_shopView.InstantTextMode)
        {
            _sceneFade.Color = new Color(0f, 0f, 0f, 0f);
            return;
        }
#endif
        _sceneFade.Color = new Color(0f, 0f, 0f, 1f);
        _sceneFadeTween = CreateTween();
        _sceneFadeTween
            .TweenProperty(_sceneFade, "color:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
    }

    private void ShowTitle()
    {
        ClearQuickLoadArmed();
        ClearSystemToast();
        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _shopView.ResetSceneState();
        bool wasVisible = _titleView.Visible;
        _titleView.Visible = true;
        _shopView.Visible = false;
        _endingView.Visible = false;

        _titleView.ResetBook();
        if (!wasVisible) PlaySceneFadeIn(0.30f);
        SyncSceneBgm(GamePhase.Title, DayPeriod.Morning);
        _selectInitialTitleSlot = !_saveService.IsCatalogReady;
        RefreshSaveEntryPoints(chooseTitleSlot: true);
        _ = _saveService.RefreshSlotsAsync();
    }

    private void OnSaveSlotsChanged()
    {
        bool chooseTitleSlot = _selectInitialTitleSlot && _saveService.IsCatalogReady && _titleView.Visible;
        if (_saveService.IsCatalogReady) _selectInitialTitleSlot = false;
        RefreshSaveEntryPoints(chooseTitleSlot);
        if (_saveLoadView.IsOpen) _saveLoadView.Refresh();
        if (_settingsView.IsOpen && _shopView.Visible)
        {
            _settingsView.UpdateQuickState(CanSaveCurrentPhase(), GetQuickLoadDigest(), canLoad: _saveService.HasAnySlotEntry());
        }
    }

    private void OnSlotWriteFailed(string message)
    {
        Sfx.Play(SfxId.UiInvalid);
        ShowQuickToast(message, SessionNotificationKind.Warning);
    }

    private void RefreshSaveEntryPoints() => RefreshSaveEntryPoints(chooseTitleSlot: false);

    private void RefreshSaveEntryPoints(bool chooseTitleSlot)
    {
        bool needTitle = _titleView is not null && (_titleView.Visible || chooseTitleSlot);
        bool needEnding = _endingView is not null && _endingView.Visible;
        if (!needTitle && !needEnding) return;

        var slots = _saveService.ListSlots();
        if (needTitle)
        {
            _titleView!.SetSlots(slots, chooseTitleSlot);
        }
        if (needEnding)
        {
            var quick = SaveSlotStore.ResolveQuickLoadSlot(slots);
            string? quickTooltip = quick is not null ? GameSaveService.FormatSlotDigest(quick) : null;
            _endingView!.SetCanLoadSlots(slots.Any(slot => slot.HasSave || slot.IsCorrupted), quickTooltip);
        }
    }

    private void OnStateChanged(SessionChangeKind changes)
    {
        if (changes == SessionChangeKind.None) return;
        ClearQuickLoadArmed();
        var phase = _session.State.Phase;

        if (ShouldAutoSaveToday(phase))
        {
            _lastAutoSavedDay = _session.State.Day;
            SaveAutoGame();
        }

        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Customer | SessionChangeKind.Dialogue)) != 0)
        {
            _history.SyncFromSession(_session);
        }

        switch (phase)
        {
            case GamePhase.Title:
                ShowTitle();
                break;

            case GamePhase.MorningBriefing:
            case GamePhase.CustomerServe:
            case GamePhase.AfterHours:
            {
                SyncSceneBgm(phase, _session.State.Period);
                if (_overlaysView.CurrentMode == OverlayMode.Settlement)
                {
                    _overlaysView.ForceClose();
                    _shopView.SetActiveOverlay(OverlayMode.None);
                }
                bool becameVisible = !_shopView.Visible;
                bool fromTitle = _titleView.Visible;
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh(becameVisible ? SessionChangeKind.All : changes);
                if (becameVisible && fromTitle) PlaySceneFadeIn(0.38f);
                _overlaysView.Refresh();
                break;
            }

            case GamePhase.ClosingSettlement:
            {
                SyncSceneBgm(phase, _session.State.Period);
                bool becameVisible = !_shopView.Visible;
                bool fromTitle = _titleView.Visible;
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh(becameVisible ? SessionChangeKind.All : changes);
                if (becameVisible && fromTitle) PlaySceneFadeIn(0.38f);
                if (_session.State.CurrentVisit is not null || _session.ActiveDialogue is not null)
                {
                    if (_overlaysView.CurrentMode == OverlayMode.Settlement)
                    {
                        _overlaysView.ForceClose();
                        _shopView.SetActiveOverlay(OverlayMode.None);
                    }
                    _overlaysView.Refresh();
                }
                else
                {
                    _overlaysView.Open(OverlayMode.Settlement);
                }
                break;
            }

            case GamePhase.Bankruptcy:
            case GamePhase.GoodEnding:
                SyncSceneBgm(phase, _session.State.Period);
                bool enteringEnding = !_endingView.Visible;
                _saveLoadView.Close();
                _titleView.Visible = false;
                _shopView.Visible = false;
                _overlaysView.ForceClose();
                _shopView.SetActiveOverlay(OverlayMode.None);
                _endingView.Visible = true;
                _endingView.ShowEnding(_session);
                if (enteringEnding)
                {
                    PlaySceneFadeIn(0.45f);
                    Sfx.Play(phase == GamePhase.GoodEnding ? SfxId.EndingGood : SfxId.EndingBankruptcy);
                }
                RefreshSaveEntryPoints();
                break;
        }
    }

    private void SyncSceneBgm(GamePhase phase, DayPeriod period)
    {
        bool isStoryDialogue = phase is GamePhase.MorningBriefing
                                   or GamePhase.CustomerServe
                                   or GamePhase.ClosingSettlement
                                   or GamePhase.AfterHours &&
                               _session.State.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
                               _session.ActiveDialogue is not null;

        string? activeDialogueId = isStoryDialogue
            ? (!string.IsNullOrWhiteSpace(_session.ActiveDialogue!.Graph.Id)
                ? _session.ActiveDialogue.Graph.Id
                : _session.State.CurrentVisit?.DialogueId)
            : null;
        string? activeExpression = isStoryDialogue
            ? _session.ActiveDialogue!.CurrentNode.Expression
            : null;

        var resolvedMood = BgmPlayer.ResolveMood(phase, period, activeDialogueId, activeExpression);
        bool shouldDuck = isStoryDialogue && resolvedMood is not (BgmMood.Somber or BgmMood.QuietNight);
        BgmPlayer.SetDialogueDucking(shouldDuck);
        BgmPlayer.SetMood(resolvedMood);
    }

    private void SaveAutoGame()
    {
        _saveService.SaveAuto(_session.State);
    }

    private void TryQuickSave()
    {
        if (!CanSaveCurrentPhase()) return;
        ClearQuickLoadArmed();
        var saved = _saveService.SaveQuick(_session.State);
        if (saved?.Metadata is { } meta)
        {
            Sfx.Play(SfxId.Stamp);
            ShowQuickToast($"已快存  {GameSaveService.FormatDayPhaseDigest(meta)}", SessionNotificationKind.Info);
        }
        else
        {
            Sfx.Play(SfxId.UiInvalid);
        }
    }

    private void SaveQuickFromModal()
    {
        if (!CanSaveCurrentPhase()) return;
        ClearQuickLoadArmed();
        Sfx.Play(SfxId.Stamp);
        var saved = _saveService.SaveQuick(_session.State, requireOverwriteConfirmation: true);
        if (saved is not null)
        {
            _saveLoadView.NotifySlotSaved(saved.SlotId);
        }
    }

    private void SaveQuickFromSettings()
    {
        if (!CanSaveCurrentPhase()) return;
        ClearQuickLoadArmed();
        var saved = _saveService.SaveQuick(_session.State);
        if (saved?.Metadata is { } meta)
        {
            Sfx.Play(SfxId.Stamp);
            _settingsView.UpdateQuickState(
                CanSaveCurrentPhase(),
                GameSaveService.FormatDayPhaseDigest(meta),
                flashSaved: true,
                canLoad: true);
        }
        else
        {
            Sfx.Play(SfxId.UiInvalid);
        }
    }

    private void TryQuickLoad(bool requireConfirmInGame)
    {
        var target = _saveService.GetQuickLoadTarget();
        if (target?.Metadata is not { } meta)
        {
            ClearQuickLoadArmed();
            return;
        }

        string digest = GameSaveService.FormatDayPhaseDigest(meta);
        if (_shopView.Visible && requireConfirmInGame)
        {
            if (!string.Equals(_quickLoadArmedSlotId, target.SlotId, StringComparison.Ordinal))
            {
                _quickLoadArmedSlotId = target.SlotId;
                _quickLoadArmedTimer = QuickLoadConfirmSeconds;
                Sfx.Play(SfxId.UiArm);
                ShowQuickToast($"再按读档  快存 {digest}", SessionNotificationKind.Info);
                return;
            }
        }

        ClearQuickLoadArmed();
        _ = LoadSaveSlotAsync(target.SlotId, quickLoadedDigest: $"快存 {digest}");
    }

    private void SaveToManualSlot(int slotIndex)
    {
        if (!CanSaveCurrentPhase()) return;
        ClearQuickLoadArmed();
        Sfx.Play(SfxId.Stamp);
        var saved = _saveService.SaveManual(slotIndex, _session.State);
        if (saved is not null)
        {
            _saveLoadView.NotifySlotSaved(saved.SlotId);
        }
    }

    private async Task LoadSaveSlotAsync(string slotId, string? quickLoadedDigest = null, Task? transition = null)
    {
        if (_isLoadingSave) return;
        _isLoadingSave = true;
        ClearQuickLoadArmed();
        var viewport = GetViewport();
        if (viewport.GuiIsDragging())
        {
            viewport.GuiCancelDrag();
        }

        bool wasInputDisabled = viewport.GuiDisableInput;
        viewport.GuiDisableInput = true;
        try
        {
            var read = _saveService.LoadSlotAsync(slotId, _session.Data);
            if (transition is null) Sfx.Play(SfxId.BookFlip);
            var loaded = await read;
            if (transition is not null) await transition;
            if (!IsInstanceValid(this) || !IsInsideTree()) return;

            if (loaded is null)
            {
                if (transition is not null) _titleView.ResetBook();
                Sfx.Play(SfxId.UiInvalid);
                ShowQuickToast("存档读取失败", SessionNotificationKind.Warning);
                _ = _saveService.RefreshSlotsAsync();
                return;
            }

            ApplyLoadedSave(slotId, loaded);
            if (!string.IsNullOrWhiteSpace(quickLoadedDigest))
            {
                ShowQuickToast($"已读档  {quickLoadedDigest}", SessionNotificationKind.Info);
            }
        }
        finally
        {
            if (IsInstanceValid(viewport)) viewport.GuiDisableInput = wasInputDisabled;
            _isLoadingSave = false;
        }
    }

    private void ApplyLoadedSave(string slotId, GameState loaded)
    {
        ClearSystemToast();
        _saveLoadView.Close();
        _settingsView.Close();
        _overlaysView.ForceClose();
        _shopView.SetActiveOverlay(OverlayMode.None);
        _shopView.ResetSceneState();
        _history.Clear();
        _lastAutoSavedDay = loaded.Day;
        _saveService.SetActiveLoadedSlot(slotId);
        _session.LoadState(loaded);
    }

    private void DeleteSaveSlot(string slotId)
    {
        ClearQuickLoadArmed();
        Sfx.Play(SfxId.TradeDecline);
        _saveService.DeleteSlot(slotId);
    }
}
