using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView : Control
{
    public event Action? OpenInventoryRequested;
    public event Action? OpenCommissionsRequested;
    public event Action? OpenPaperMailRequested;
    public event Action? OpenNewspaperRequested;
    public event Action? OpenLettersRequested;
    public event Action? OpenLedgerRequested;
    public event Action? OpenBacklogRequested;
    public event Action? OpenSettingsRequested;
    public event Action? SaveRequested;
    public event Action<string>? ChoiceSelectedForLog;

    public Func<bool>? IsOverlayBlockingInput { get; set; }

#if DEBUG
    internal bool InstantTextMode { get; set; }
    private bool IsInstantTextForced => InstantTextMode;
    internal bool IsUiHidden => _isUiHidden;
    internal bool IsNameplateVisible => _namePlatePanel?.Visible ?? false;
    internal string CurrentPortraitExpression => _lastPortraitExpression;
    internal string CurrentPortraitTextureKey => _lastPortraitTextureKey;
    internal int CurrentDialogueFontSizePx => _dialogueFontSizePx;
    internal Rect2 CharacterStageGlobalRect => _characterStage?.GetGlobalRect() ?? new Rect2();
    internal Rect2 ChoiceOverlayGlobalRect => _choiceList?.GetGlobalRect() ?? new Rect2();
    internal Rect2 ChoiceViewportGlobalRect => _choiceScroll?.GetGlobalRect() ?? new Rect2();
    internal Rect2 AvgLayerGlobalRect => _avgLayer?.GetGlobalRect() ?? new Rect2();
    internal Rect2 AvgWindowGlobalRect => _avgWindow?.GetGlobalRect() ?? new Rect2();
    internal int RenderedChoiceCount => _choiceList?.GetChildCount() ?? 0;
    internal WarehouseGridControl WarehouseGrid => _warehouseGrid;
    internal CounterSlotControl CounterSlot => _counterSlot;
    internal TrashBinControl TrashBin => _trashBin;
    internal bool HasActiveTradeFx =>
        (_stampFx is not null && IsInstanceValid(_stampFx)) ||
        (_flyLabel is not null && IsInstanceValid(_flyLabel));

    internal int CountUiChildrenAtOrAboveZIndex(int minZIndex = 40)
    {
        if (_uiRoot is null) return 0;
        int count = 0;
        for (int i = 0; i < _uiRoot.GetChildCount(); i++)
        {
            if (_uiRoot.GetChild(i) is CanvasItem ci && ci.ZIndex >= minZIndex)
            {
                count++;
            }
        }
        return count;
    }

    internal void SetSkipForTest(bool enabled) => SetSkipMode(enabled);

    internal Vector2 GetChoiceBannerCenter(int index) =>
        _choiceList is not null && index >= 0 && index < _choiceList.GetChildCount()
            ? _choiceList.GetChild<Control>(index).GetGlobalRect().GetCenter()
            : Vector2.Zero;

    internal Rect2 GetChoiceBannerRect(int index) =>
        _choiceList is not null && index >= 0 && index < _choiceList.GetChildCount()
            ? _choiceList.GetChild<Control>(index).GetGlobalRect()
            : new Rect2();

    internal List<string> GetRenderedChoiceTexts()
    {
        var list = new List<string>();
        if (_choiceList is null) return list;
        CollectLabelTexts(_choiceList, list);
        return list;
    }

    private static void CollectLabelTexts(Node node, List<string> acc)
    {
        if (node is Label lbl && !string.IsNullOrEmpty(lbl.Text))
        {
            acc.Add(lbl.Text);
        }
        for (int i = 0; i < node.GetChildCount(); i++)
        {
            CollectLabelTexts(node.GetChild(i), acc);
        }
    }
#else
    private static bool IsInstantTextForced => false;
#endif

    private const SessionChangeKind HudChangeMask =
        SessionChangeKind.Phase |
        SessionChangeKind.Economy |
        SessionChangeKind.Inventory |
        SessionChangeKind.Customer |
        SessionChangeKind.Dialogue |
        SessionChangeKind.PressAndMail |
        SessionChangeKind.Commissions;

    private const SessionChangeKind RackContentMask =
        SessionChangeKind.Inventory |
        SessionChangeKind.Commissions;

    private GameSession _session = null!;

    // Ambient lighting & root UI chrome
    private ColorRect _lightingVeil = null!;
    private ColorRect _gradeAdd = null!;
    private TextureRect _lampGlow = null!;
    private static Texture2D? _lampGlowTexture;
    private Control _uiRoot = null!;
    private bool _isUiHidden;
    private OverlayMode _activeOverlay = OverlayMode.None;

    public void Bind(GameSession session)
    {
        if (_session is not null)
        {
            _session.NotificationRaised -= OnNotificationRaised;
        }
        _session = session;
        _session.NotificationRaised += OnNotificationRaised;

        if (_warehouseGrid is not null && _dragController is not null)
        {
            _warehouseGrid.Bind(_session, _dragController, cellSize: 54f);
        }
        if (_counterSlot is not null && _dragController is not null)
        {
            _counterSlot.Bind(_session, _dragController);
        }
    }

    public override void _ExitTree()
    {
        if (_session is not null)
        {
            _session.NotificationRaised -= OnNotificationRaised;
        }
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Stop;

        // Layer 0: Full-bleed 1990s rural shop scene
        var bgFallback = new ColorRect { Color = ShopTheme.PaperBg, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var shopBgTex = AssetCatalog.GetBackground("shop_bg");
        if (shopBgTex is not null)
        {
            var bgArt = new TextureRect
            {
                Texture = shopBgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(bgArt);
            ShopTheme.FillParent(bgArt);
        }

        // Grade stack: multiplicative tone shift + additive warm lamp glow.
        // (Add-only could never darken, which is why the old "dusk veil" did nothing.)
        _lightingVeil = new ColorRect
        {
            Color = Colors.White,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _lightingVeil.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul };
        AddChild(_lightingVeil);
        ShopTheme.FillParent(_lightingVeil);

        _gradeAdd = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _gradeAdd.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        AddChild(_gradeAdd);
        ShopTheme.FillParent(_gradeAdd);

        _lampGlow = new TextureRect
        {
            Texture = BuildLampGlowTexture(),
            StretchMode = TextureRect.StretchModeEnum.Scale,
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 380f,
            OffsetTop = -180f,
            OffsetRight = 920f,
            OffsetBottom = 360f,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f)
        };
        _lampGlow.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        AddChild(_lampGlow);

        // Layer 1: Standing Character Stage (Tachi-e tucked seamlessly behind AVG textbox)
        BuildCharacterStage();

        // Layer 2: Diegetic HUD + Countertop Sheets + AVG Layer
        _uiRoot = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_uiRoot);
        ShopTheme.FillParent(_uiRoot);

        BuildTopHud();
        BuildFloatingToast();
        BuildDragController();
        BuildLeftWallRack();
        BuildMorningDesk();
        BuildCounterTradeTray();
        BuildFloatingChoices();
        BuildAvgDialogueLayer();
        BuildHudTelemetryPopover();

        // Keep toast above shop panels and drag ghost topmost inside ShopView (never above modal overlays)
        _uiRoot.MoveChild(_toastAnchor, _uiRoot.GetChildCount() - 1);
        _uiRoot.MoveChild(_dragController, _uiRoot.GetChildCount() - 1);
        _dragController.BindTargets(_warehouseGrid, _counterSlot, _trashBin);
        if (_session is not null)
        {
            _warehouseGrid.Bind(_session, _dragController, cellSize: 54f);
            _counterSlot.Bind(_session, _dragController);
        }
        Resized += () =>
        {
            UpdateRackFoldVisuals();
            if (_hudTelemetryOpen)
            {
                SetHudTelemetryOpen(true);
            }
        };
    }

    public void ResetPlaybackModes() => DisableAutoSkip();

    public void ResetSceneState()
    {
        DisableAutoSkip();
        _dragController?.CancelDrag();
        ClearTradeFx();
        _toastTween?.Kill();
        if (_toastPanel is not null) _toastPanel.Visible = false;
        _cashTween?.Kill();
        _hudTelemetryOpen = false;
        SetHudTelemetryOpen(false);
        _commExpanded = false;
        _memorialExpanded = false;
        _wallRackDirty = SessionChangeKind.All;
        UpdateRackFoldVisuals();
        _lastTradeVisitId = string.Empty;
        _tradeDetailExpanded = false;
        ResetPortraitContinuity();
        _lastAnimToken = string.Empty;
        _lastTextSignature = string.Empty;
        _isTyping = false;
    }

    public void ApplySettings(GameSettings settings)
    {
        _settingsInstantText = settings.IsInstantText();
        _charsPerSecond = _settingsInstantText ? 52f : settings.GetCharsPerSecond();
        _autoHoldMultiplier = settings.GetAutoHoldMultiplier();
        _dialogueFontSizePx = settings.GetDialogueFontSizePx();
        _dialogueLineSpacingPx = settings.GetDialogueLineSpacingPx();

        if (_dialogueLabel is not null && IsInstanceValid(_dialogueLabel))
        {
            _dialogueLabel.AddThemeFontSizeOverride("font_size", _dialogueFontSizePx);
            _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        }

        if (_settingsInstantText && _isTyping)
        {
            FinishTypingCurrentLine();
        }
    }

    public void SetActiveOverlay(OverlayMode mode)
    {
        _activeOverlay = mode;
        if (mode != OverlayMode.None)
        {
            SetHudTelemetryOpen(false);
            ClearTradeFx();
        }
        if (_wallRack is not null)
        {
            bool shouldShow = _session is not null &&
                              _session.State.Phase == GamePhase.CustomerServe &&
                              _session.State.CurrentVisit is not null &&
                              _session.ActiveDialogue is null &&
                              mode != OverlayMode.Inventory;
            bool becameVisible = shouldShow && !_wallRack.Visible;
            _wallRack.Visible = shouldShow;
            if (shouldShow)
            {
                if (_session is not null && becameVisible && _wallRackDirty != SessionChangeKind.None)
                {
                    RefreshWallRack(_session.State, _wallRackDirty);
                    _wallRackDirty = SessionChangeKind.None;
                }
                else
                {
                    UpdateRackFoldVisuals();
                    ScheduleRackLayoutUpdate();
                }
            }
        }
        if (_session is not null) RefreshHudOverlayStates(_session.State);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        ProcessDialogueStep((float)delta);
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || _session is null) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (_dragController?.IsDragging == true) return;

        if (_isUiHidden)
        {
            if (@event is InputEventMouseButton { Pressed: true } ||
                @event is InputEventKey { Pressed: true, Echo: false })
            {
                SetUiHidden(false);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (_hudTelemetryOpen && @event is InputEventMouseButton { Pressed: true } telemetryMb)
        {
            if (telemetryMb.ButtonIndex == MouseButton.Right)
            {
                SetHudTelemetryOpen(false);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (telemetryMb.ButtonIndex == MouseButton.Left &&
                telemetryMb.GlobalPosition.Y <= 44f &&
                !_hudTelemetryToggle.GetGlobalRect().HasPoint(telemetryMb.GlobalPosition) &&
                !_hudTelemetryCard.GetGlobalRect().HasPoint(telemetryMb.GlobalPosition))
            {
                SetHudTelemetryOpen(false);
            }
        }

        if (_session.State.Phase == GamePhase.CustomerServe &&
            @event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && IsStoryDialogueActive())
            {
                SetUiHidden(true);
                GetViewport().SetInputAsHandled();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && IsStoryDialogueActive())
            {
                DisableAutoSkip();
                OpenBacklogRequested?.Invoke();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (_dragController?.IsDragging == true) return;

        if (_session.State.Phase == GamePhase.CustomerServe &&
            @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            HandleDialogueClickOrAdvance();
            AcceptEvent();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || _session is null) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (_dragController?.IsDragging == true) return;

        if (_isUiHidden)
        {
            if (@event is InputEventMouseButton { Pressed: true } ||
                @event is InputEventKey { Pressed: true, Echo: false })
            {
                SetUiHidden(false);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (_session.State.Phase == GamePhase.CustomerServe &&
            @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            HandleDialogueClickOrAdvance();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            if (_hudTelemetryOpen && keyEvent.Keycode == Key.Escape)
            {
                SetHudTelemetryOpen(false);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (_session.State.Phase == GamePhase.CustomerServe)
            {
                if (_session.ActiveDialogue is { Choices.Count: > 0 } dlg)
                {
                    int choiceIdx = keyEvent.Keycode switch
                    {
                        Key.Key1 or Key.Kp1 => 0,
                        Key.Key2 or Key.Kp2 => 1,
                        Key.Key3 or Key.Kp3 => 2,
                        Key.Key4 or Key.Kp4 => 3,
                        _ => -1
                    };
                    if (choiceIdx >= 0 && choiceIdx < dlg.Choices.Count && dlg.Choices[choiceIdx].IsAvailable)
                    {
                        if (_isTyping) FinishTypingCurrentLine();
                        PickDialogueChoice(dlg.Choices[choiceIdx]);
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                }

                if (keyEvent.Keycode is Key.Space or Key.Enter or Key.KpEnter)
                {
                    HandleDialogueClickOrAdvance();
                    GetViewport().SetInputAsHandled();
                }
            }
        }
    }

    public void Refresh(SessionChangeKind changes = SessionChangeKind.All)
    {
        if (_session is null || changes == SessionChangeKind.None) return;
        var st = _session.State;

        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Inventory | SessionChangeKind.Customer | SessionChangeKind.Dialogue)) != 0)
        {
            _dragController?.CancelDrag();
        }
        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Customer | SessionChangeKind.Dialogue)) != 0)
        {
            SetUiHidden(false);
        }

        if ((changes & HudChangeMask) != 0)
        {
            RefreshTopHud(st, changes);
        }

        bool isStoryActive = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
            _session.ActiveDialogue is not null;
        bool isTradeVisit = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is not null &&
            !isStoryActive;

        if (st.Phase == GamePhase.MorningBriefing)
        {
            bool enteringMorning = (changes & SessionChangeKind.Phase) != 0 || !_morningDesk.Visible;
            if (enteringMorning)
            {
                ClearTradeFx();
                DisableAutoSkip();
                ApplyTimeGrade(GamePhase.MorningBriefing);
                _characterStage.Visible = false;
                _wallRack.Visible = false;
                _tradeTray.Visible = false;
                _choiceOverlay.Visible = false;
                _avgLayer.Visible = false;
                _morningDesk.Visible = true;
                _toastAnchor.OffsetLeft = 20;
                _toastAnchor.OffsetRight = -20;
                ClearContainer(_tradeContent);
                ClearContainer(_tradeActions);
                ClearContainer(_choiceList);
                ResetPortraitContinuity();
                _lastTradeVisitId = string.Empty;
                _tradeDetailExpanded = false;
            }

            MarkWallRackDirty(changes);

            if (enteringMorning || (changes & (SessionChangeKind.Phase | SessionChangeKind.PressAndMail | SessionChangeKind.Commissions)) != 0)
            {
                RefreshMorningDesk(st);
            }
        }
        else if (isStoryActive)
        {
            var visit = st.CurrentVisit!;
            var dialogue = _session.ActiveDialogue!;
            bool stageTransition = (changes & (SessionChangeKind.Phase | SessionChangeKind.Customer)) != 0 ||
                                   !_characterStage.Visible ||
                                   _tradeTray.Visible ||
                                   _morningDesk.Visible;

            if (stageTransition)
            {
                ClearTradeFx();
                bool closingScene = visit.ScheduledEventId is { } eventId && _session.Data.GetScheduledVisit(eventId)?.AtClosing == true;
                ApplyTimeGrade(closingScene ? GamePhase.ClosingSettlement : GamePhase.CustomerServe);
                _morningDesk.Visible = false;
                _wallRack.Visible = false;
                _tradeTray.Visible = false;
                ClearContainer(_tradeContent);
                ClearContainer(_tradeActions);
                _characterStage.Visible = true;
                _avgLayer.Visible = true;
                _avgLayer.OffsetTop = -236;
                _toastAnchor.OffsetLeft = 20;
                _toastAnchor.OffsetRight = -20;
                _autoBtn.Visible = true;
                _skipBtn.Visible = true;
                _lastTradeVisitId = string.Empty;
                _tradeDetailExpanded = false;
            }

            MarkWallRackDirty(changes);

            if (stageTransition || (changes & SessionChangeKind.Dialogue) != 0)
            {
                bool hasChoices = dialogue.Choices.Count > 0;
                string nextPortraitKey = !string.IsNullOrWhiteSpace(dialogue.CurrentNode.PortraitKey)
                    ? dialogue.CurrentNode.PortraitKey
                    : visit.PortraitKey;
                bool switchingCharacter = !string.Equals(_lastPortraitKey, nextPortraitKey, StringComparison.Ordinal);

                // Linear AVG lines center the character; branching choices step character to left stage.
                MoveCharacterStage(hasChoices ? 136f : 415f, immediate: switchingCharacter);
                RenderStoryDialogueStage(visit, dialogue);
            }
        }
        else if (isTradeVisit)
        {
            var visit = st.CurrentVisit!;
            bool visitChanged = !string.Equals(_lastTradeVisitId, visit.VisitId, StringComparison.Ordinal);
            bool stageTransition = (changes & (SessionChangeKind.Phase | SessionChangeKind.Customer)) != 0 ||
                                   visitChanged ||
                                   !_tradeTray.Visible ||
                                   _morningDesk.Visible;

            if (visitChanged || !_tradeTray.Visible)
            {
                ClearTradeFx();
            }

            if (stageTransition)
            {
                DisableAutoSkip();
                ApplyTimeGrade(GamePhase.CustomerServe);
                _morningDesk.Visible = false;
                _choiceOverlay.Visible = false;
                ClearContainer(_choiceList);
                _characterStage.Visible = true;
                _avgLayer.Visible = true;
                _avgLayer.OffsetTop = -124;
                _tradeTray.CustomMinimumSize = new Vector2(484, 0);
                _tradeTray.OffsetLeft = -508;
                _tradeTray.OffsetRight = -24;
                _tradeTray.Visible = true;
                _toastAnchor.OffsetLeft = 404;
                _toastAnchor.OffsetRight = -512;
                _autoBtn.Visible = false;
                _skipBtn.Visible = false;

                bool switchingCharacter = !string.Equals(_lastPortraitKey, visit.PortraitKey, StringComparison.Ordinal);
                // Trade visits center customer cleanly in the open window between Warehouse (400px) and Counter (776px)
                MoveCharacterStage(363f, immediate: switchingCharacter);
                RenderTradeCustomerPresentation(visit);
            }

            bool showRack = _activeOverlay != OverlayMode.Inventory;
            bool rackJustShown = showRack && !_wallRack.Visible;
            _wallRack.Visible = showRack;
            if (showRack)
            {
                var rackChanges = rackJustShown
                    ? SessionChangeKind.All
                    : (_wallRackDirty | (changes == SessionChangeKind.All ? SessionChangeKind.All : (changes & RackContentMask)));
                if (rackChanges != SessionChangeKind.None)
                {
                    RefreshWallRack(st, rackChanges);
                    _wallRackDirty = SessionChangeKind.None;
                }
                else if (stageTransition)
                {
                    UpdateRackFoldVisuals();
                    ScheduleRackLayoutUpdate();
                }
            }
            else
            {
                MarkWallRackDirty(changes);
            }

            if (stageTransition || (changes & (SessionChangeKind.Economy | SessionChangeKind.Inventory)) != 0)
            {
                RenderTradeTray(visit);
                _tradeTray.ResetSize();
            }
        }
        else
        {
            bool leavingStage = (changes & SessionChangeKind.Phase) != 0 ||
                                _characterStage.Visible ||
                                _wallRack.Visible ||
                                _morningDesk.Visible ||
                                _tradeTray.Visible ||
                                _choiceOverlay.Visible ||
                                _avgLayer.Visible;
            if (leavingStage)
            {
                ClearTradeFx();
                SetHudTelemetryOpen(false);
                _toastTween?.Kill();
                if (_toastPanel is not null) _toastPanel.Visible = false;
                ApplyTimeGrade(GamePhase.ClosingSettlement);
                _characterStage.Visible = false;
                _wallRack.Visible = false;
                _morningDesk.Visible = false;
                _tradeTray.Visible = false;
                _choiceOverlay.Visible = false;
                _avgLayer.Visible = false;
                ClearContainer(_tradeContent);
                ClearContainer(_tradeActions);
                ClearContainer(_choiceList);
                _lastTradeVisitId = string.Empty;
                _tradeDetailExpanded = false;
                _wallRackDirty = SessionChangeKind.All;
            }
        }
    }

    private void MarkWallRackDirty(SessionChangeKind changes)
    {
        if (changes == SessionChangeKind.All)
        {
            _wallRackDirty = SessionChangeKind.All;
        }
        else
        {
            _wallRackDirty |= changes & RackContentMask;
        }
    }

    private static Texture2D BuildLampGlowTexture()
    {
        if (_lampGlowTexture is not null) return _lampGlowTexture;
        var gradient = new Gradient
        {
            Colors = new[]
            {
                new Color(1f, 0.72f, 0.40f, 0.62f),
                new Color(1f, 0.66f, 0.34f, 0.18f),
                new Color(1f, 0.62f, 0.30f, 0f)
            },
            Offsets = new[] { 0f, 0.42f, 1f }
        };
        _lampGlowTexture = new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0f),
            Width = 256,
            Height = 256
        };
        return _lampGlowTexture;
    }

    /// <summary>
    /// Time-of-day grade: morning is cool and airy, service is neutral, closing is amber under the lamp.
    /// </summary>
    private void ApplyTimeGrade(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.MorningBriefing:
                _lightingVeil.Color = new Color("DCE9F2");
                _gradeAdd.Color = new Color(0.80f, 0.90f, 1.00f, 0.14f);
                _lampGlow.Modulate = new Color(1f, 1f, 1f, 0f);
                break;
            case GamePhase.ClosingSettlement:
                _lightingVeil.Color = new Color("D9A874");
                _gradeAdd.Color = new Color(0.20f, 0.11f, 0.04f, 0.10f);
                _lampGlow.Modulate = new Color(1f, 1f, 1f, 0.85f);
                break;
            default:
                _lightingVeil.Color = Colors.White;
                _gradeAdd.Color = new Color(0f, 0f, 0f, 0f);
                _lampGlow.Modulate = new Color(1f, 1f, 1f, 0f);
                break;
        }
    }

    private static void ClearContainer(Container? container)
    {
        ShopTheme.ClearChildrenImmediate(container);
    }

    public static string CategoryLabel(ItemCategory category) => category switch
    {
        ItemCategory.Daily => "日用百货",
        ItemCategory.Food => "食品副食",
        ItemCategory.Appliance => "家电照明",
        ItemCategory.Collectible => "老物件收藏",
        ItemCategory.Material => "原料配件",
        ItemCategory.Memorial => "留念物",
        _ => "杂项"
    };
}
