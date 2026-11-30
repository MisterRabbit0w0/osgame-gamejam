using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;
#if DEBUG
using Shopkeeper.GodotUI.Debug;
#endif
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
    private int _lastAutoSavedDay;
#if DEBUG
    private DebugHarnessSession? _debugHarness;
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
        _saveService.Initialize();
        _saveService.SlotsChanged += RefreshSaveEntryPoints;

        _titleView = new TitleView();
        _titleView.StartNewGameRequested += StartFreshGame;
        _titleView.LoadSaveRequested += LoadSaveSlot;
        _titleView.OpenAllSavesRequested += () =>
        {
            Sfx.Play(SfxId.Paper);
            _saveLoadView.Open(SaveLoadContext.Title, SaveLoadMode.Load);
        };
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
        _shopView.OpenCommissionsRequested += () => OpenOverlay(OverlayMode.Commissions);
        _shopView.OpenStorageOverflowRequested += () => OpenOverlay(OverlayMode.Inventory);
        _shopView.OpenLedgerRequested += () => OpenOverlay(OverlayMode.Ledger);
        _shopView.OpenBacklogRequested += () => OpenOverlay(OverlayMode.Backlog);
        _shopView.OpenSettingsRequested += OpenInGameSettings;
        _shopView.ChoiceSelectedForLog += text =>
            _history.RecordLine(_session.State.Day, "阿林", text, LogEntryKind.Choice);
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
        };
        AddChild(_endingView);

        AddChild(_overlaysView);
        AddChild(_settingsView);
        AddChild(_saveLoadView);

        _settingsService.Initialize();
#if DEBUG
        _debugHarness?.OnAfterSettingsInitialized();
#endif
        Sfx.Init(this);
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
                cleanupTempRunSaveDir: _debugHarness.CleanupTempRunSaveDir));
        }
#endif
    }

    public override void _ExitTree()
    {
        _saveService.SlotsChanged -= RefreshSaveEntryPoints;
        _saveService.FlushPendingWrites();
        Sfx.Shutdown();
#if DEBUG
        _debugHarness?.CleanupTempRunSaveDir();
#endif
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
                if (!_titleView.TryCloseBookmarks())
                {
                    _settingsView.Open(SettingsContext.Title);
                }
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

    private void OpenInGameSettings()
    {
        Sfx.Play(SfxId.Paper);
        _shopView.ResetPlaybackModes();
        bool canSave = CanSaveCurrentPhase();
        bool canLoad = _saveService.HasAnySlotEntry(_session.Data.Config.TotalDays);
        _settingsView.Open(SettingsContext.InGame, canSave, canLoad);
    }

    private void OpenInGameSaveLoad(SaveLoadMode mode)
    {
        Sfx.Play(SfxId.Paper);
        _shopView.ResetPlaybackModes();
        _settingsView.Close();
        _saveLoadView.Open(SaveLoadContext.InGame, mode, canSave: CanSaveCurrentPhase());
    }

    private void OpenOverlay(OverlayMode mode)
    {
        Sfx.Play(SfxId.Paper);
        _overlaysView.Open(mode);
        _shopView.SetActiveOverlay(_overlaysView.IsOpen ? _overlaysView.CurrentMode : OverlayMode.None);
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
        else if (notification.Kind == SessionNotificationKind.Milestone)
        {
            _history.RecordLine(_session.State.Day, "小铺", notification.Text, LogEntryKind.Notice);
        }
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

        _titleView.ResetBook();
        RefreshSaveEntryPoints(chooseTitleSlot: true);
    }

    private void RefreshSaveEntryPoints() => RefreshSaveEntryPoints(chooseTitleSlot: false);

    private void RefreshSaveEntryPoints(bool chooseTitleSlot)
    {
        bool needTitle = _titleView is not null && (_titleView.Visible || chooseTitleSlot);
        bool needEnding = _endingView is not null && _endingView.Visible;
        if (!needTitle && !needEnding) return;

        int totalDays = _session.Data.Config.TotalDays;
        var slots = _saveService.ListSlots(totalDays);
        if (needTitle)
        {
            _titleView!.SetSlots(slots, chooseTitleSlot);
        }
        if (needEnding)
        {
            _endingView!.SetCanLoadSlots(slots.Any(slot => slot.HasSave || slot.IsCorrupted));
        }
    }

    private void OnStateChanged(SessionChangeKind changes)
    {
        if (changes == SessionChangeKind.None) return;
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
                if (_overlaysView.CurrentMode == OverlayMode.Settlement)
                {
                    _overlaysView.ForceClose();
                    _shopView.SetActiveOverlay(OverlayMode.None);
                }
                bool becameVisible = !_shopView.Visible;
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh(becameVisible ? SessionChangeKind.All : changes);
                _overlaysView.Refresh();
                break;
            }

            case GamePhase.ClosingSettlement:
            {
                bool becameVisible = !_shopView.Visible;
                _titleView.Visible = false;
                _endingView.Visible = false;
                _shopView.Visible = true;
                _shopView.Refresh(becameVisible ? SessionChangeKind.All : changes);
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
                    Sfx.Play(phase == GamePhase.GoodEnding ? SfxId.EndingGood : SfxId.EndingBankruptcy);
                }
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
        Sfx.Play(SfxId.Stamp);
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

        if (!_titleView.Visible)
        {
            Sfx.Play(SfxId.BookFlip);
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
        Sfx.Play(SfxId.TradeDecline);
        _saveService.DeleteSlot(slotId);
        _saveLoadView.Refresh();
    }
}
