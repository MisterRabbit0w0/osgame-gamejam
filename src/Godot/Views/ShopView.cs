using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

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
    public bool InstantTextMode { get; set; }
    public bool IsUiHidden => _isUiHidden;
    public bool IsNameplateVisible => _namePlatePanel?.Visible ?? false;
    public string CurrentPortraitKey => _lastPortraitKey;
    public string CurrentPortraitExpression => _lastPortraitExpression;
    public string CurrentPortraitTextureKey => _lastPortraitTextureKey;
    public int CurrentDialogueFontSizePx => _dialogueFontSizePx;
    public Rect2 CharacterStageGlobalRect => _characterStage?.GetGlobalRect() ?? new Rect2();
    public Rect2 ChoiceOverlayGlobalRect => _choiceList?.GetGlobalRect() ?? new Rect2();
    public Rect2 ChoiceViewportGlobalRect => _choiceScroll?.GetGlobalRect() ?? new Rect2();
    public Rect2 AvgLayerGlobalRect => _avgLayer?.GetGlobalRect() ?? new Rect2();
    public Rect2 AvgWindowGlobalRect => _avgWindow?.GetGlobalRect() ?? new Rect2();
    public int RenderedChoiceCount => _choiceList?.GetChildCount() ?? 0;
    public WarehouseGridControl WarehouseGrid => _warehouseGrid;
    public CounterSlotControl CounterSlot => _counterSlot;
    public TrashBinControl TrashBin => _trashBin;
    public bool IsDraggingItem => _dragController?.IsDragging ?? false;
    public bool HasActiveTradeFx =>
        (_stampFx is not null && IsInstanceValid(_stampFx)) ||
        (_flyLabel is not null && IsInstanceValid(_flyLabel));
    public int CountUiChildrenAtOrAboveZIndex(int minZIndex = 40)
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
    public void SetSkipForTest(bool enabled) => SetSkipMode(enabled);
    public void ResetPlaybackModes() => DisableAutoSkip();

    public void ResetSceneState()
    {
        DisableAutoSkip();
        _dragController?.CancelDrag();
        ClearTradeFx();
        _toastTween?.Kill();
        if (_toastPanel is not null) _toastPanel.Visible = false;
        _hudTelemetryOpen = false;
        SetHudTelemetryOpen(false);
        _commExpanded = false;
        _memorialExpanded = false;
        UpdateRackFoldVisuals();
        _lastTradeVisitId = string.Empty;
        _tradeDetailExpanded = false;
        _lastPortraitKey = string.Empty;
        _lastPortraitExpression = string.Empty;
        _lastPortraitTextureKey = string.Empty;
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

    public Vector2 GetChoiceBannerCenter(int index) =>
        _choiceList is not null && index >= 0 && index < _choiceList.GetChildCount()
            ? _choiceList.GetChild<Control>(index).GetGlobalRect().GetCenter()
            : Vector2.Zero;

    public Rect2 GetChoiceBannerRect(int index) =>
        _choiceList is not null && index >= 0 && index < _choiceList.GetChildCount()
            ? _choiceList.GetChild<Control>(index).GetGlobalRect()
            : new Rect2();

    public List<string> GetRenderedChoiceTexts()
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

    private GameSession _session = null!;

    // Scene & Character Tachi-e stage
    private ColorRect _lightingVeil = null!;
    private ColorRect _gradeAdd = null!;
    private TextureRect _lampGlow = null!;
    private Control _stageClipMask = null!;
    private Control _characterStage = null!;
    private TextureRect _portraitTexture = null!;
    private PanelContainer _portraitFallback = null!;
    private Label _portraitGlyph = null!;
    private string _lastPortraitKey = string.Empty;
    private string _lastPortraitExpression = string.Empty;
    private string _lastPortraitTextureKey = string.Empty;
    private string _lastAnimToken = string.Empty;
    private float _targetStageX = 415f;
    private const float StageBaseY = 124f;
    private Tween? _stageTween;
    private Tween? _emoteTween;

    // UI Chrome container (hidden during AVG HIDE mode)
    private Control _uiRoot = null!;
    private bool _isUiHidden;

    // Top HUD
    private Label _dayLabel = null!;
    private HBoxContainer _progressChip = null!;
    private ShopIcons.VectorIconControl _progressIcon = null!;
    private Label _progressLabel = null!;
    private Button _hudTelemetryToggle = null!;
    private HBoxContainer _hudTelemetryRow = null!;
    private ShopIcons.VectorIconControl _hudTelemetryCashIcon = null!;
    private ShopIcons.VectorIconControl _hudTelemetryChevron = null!;
    private Label _cashLabel = null!;
    private ColorRect _hudTelemetryBackdrop = null!;
    private PanelContainer _hudTelemetryCard = null!;
    private Label _telemetryUtilityLabel = null!;
    private Label _telemetryQuotaLabel = null!;
    private Label _telemetryRevenueLabel = null!;
    private Label _telemetryProjectedLabel = null!;
    private bool _hudTelemetryOpen;
    private bool _hudTelemetryPressed;
    private bool _hudTelemetryLowCash;
    private HudIconButton _invBtn = null!;
    private HudIconButton _commBtn = null!;
    private HudIconButton _paperBtn = null!;
    private HudIconButton _ledgerBtn = null!;
    private OverlayMode _activeOverlay = OverlayMode.None;

    // Shrink-wrapped quiet toast
    private HBoxContainer _toastAnchor = null!;
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private Tween? _toastTween;

    // Left Finite Grid Warehouse Panel (visible during Counter Trade visits)
    private PanelContainer _wallRack = null!;
    private Label _rackStockCountLabel = null!;
    private ShopIcons.IconActionButton _pendingDeliveryBtn = null!;
    private WarehouseGridControl _warehouseGrid = null!;
    private Label _inspectNameLabel = null!;
    private Label _inspectMetaLabel = null!;
    private Label _inspectPriceLabel = null!;
    private HBoxContainer? _inspectBox;
    private ScrollContainer _rackDrawerScroll = null!;
    private MarginContainer _rackDrawerPad = null!;
    private VBoxContainer _rackDrawerBox = null!;
    private VBoxContainer _rackCommBox = null!;
    private ShopIcons.IconActionButton _rackCommToggle = null!;
    private Control _rackCommNoticeDot = null!;
    private HFlowContainer _rackCommFlow = null!;
    private bool _commExpanded;
    private VBoxContainer _rackMemorialSection = null!;
    private ShopIcons.IconActionButton _rackMemorialToggle = null!;
    private HFlowContainer _rackMemorialFlow = null!;
    private bool _memorialExpanded;

    // Morning counter
    private MorningCounterView _morningDesk = null!;
    private ShopIcons.IconActionButton? _morningSaveBtn;
    private HBoxContainer _morningArrivalsRow = null!;
    private Label _morningArrivals = null!;

    // Single-Surface Counter Appraisal, 1-Slot Counter & Trash Bin
    private PanelContainer _tradeTray = null!;
    private VBoxContainer _tradeContent = null!;
    private CounterSlotControl _counterSlot = null!;
    private TrashBinControl _trashBin = null!;
    private HBoxContainer _tradeActions = null!;
    private string _lastTradeVisitId = string.Empty;
    private bool _tradeDetailExpanded;

    // Topmost Drag-and-Drop Controller
    private ShopDragController _dragController = null!;

    // Right-Stage AVG Branching Choices (《千恋万花》)
    private VBoxContainer _choiceOverlay = null!;
    private ScrollContainer _choiceScroll = null!;
    private VBoxContainer _choiceList = null!;

    // Bottom Full-Width AVG Dialogue Layer (《千恋万花》)
    private Control _avgLayer = null!;
    private PanelContainer _namePlatePanel = null!;
    private Label _speakerNameLabel = null!;
    private Label _speakerRoleLabel = null!;
    private PanelContainer _avgWindow = null!;
    private Label _dialogueLabel = null!;
    private Label _ctcLabel = null!;
    private Tween? _ctcTween;
    private Control? _stampFx;
    private Tween? _stampTween;
    private Label? _flyLabel;
    private Tween? _flyTween;
    private Tween? _cashTween;

    // AVG Quick Buttons & Playback State
    private ShopIcons.VectorIconButton _autoBtn = null!;
    private ShopIcons.VectorIconButton _skipBtn = null!;
    private ShopIcons.VectorIconButton _saveQuickBtn = null!;
    private bool _autoMode;
    private bool _skipMode;
    private bool _lineAllowsClickAdvance;

    // Typewriter state
    private string _currentFullText = string.Empty;
    private string _lastTextSignature = string.Empty;
    private float _visibleCharsFloat;
    private bool _isTyping;
    private float _autoWaitTimer;
    private float _skipStepTimer;
    private float _charsPerSecond = 52f;
    private bool _settingsInstantText;
    private float _autoHoldMultiplier = 1.0f;
    private int _dialogueFontSizePx = 20;
    private int _dialogueLineSpacingPx = 7;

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

    private void BuildDragController()
    {
        _dragController = new ShopDragController
        {
            Name = "ShopDragController",
            IsBlocked = () => !Visible || _isUiHidden || IsOverlayBlockingInput?.Invoke() == true
        };
        _dragController.DroppedOnWarehouse += OnItemDroppedOnWarehouse;
        _dragController.DroppedOnCounter += OnItemDroppedOnCounter;
        _dragController.DroppedOnTrash += OnItemDroppedOnTrash;
        _uiRoot.AddChild(_dragController);
    }

    private void BuildCharacterStage()
    {
        // Clips character torso cleanly at the bottom edge of _avgWindow (Y = 704) when UI is visible
        _stageClipMask = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 0,
            OffsetBottom = -16,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_stageClipMask);

        _characterStage = new Control
        {
            Position = new Vector2(415, StageBaseY),
            Size = new Vector2(450, 600),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _stageClipMask.AddChild(_characterStage);

        _portraitTexture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _characterStage.AddChild(_portraitTexture);
        ShopTheme.FillParent(_portraitTexture);

        _portraitFallback = new PanelContainer
        {
            CustomMinimumSize = new Vector2(220, 280),
            Position = new Vector2(115, 96),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _portraitFallback.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, 1, ShopTheme.RadiusPanel, 16));
        _characterStage.AddChild(_portraitFallback);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _portraitFallback.AddChild(center);
        _portraitGlyph = ShopTheme.MakeHeading("客", 64, ShopTheme.StageInk);
        center.AddChild(_portraitGlyph);
    }

    private void BuildTopHud()
    {
        var hudBar = new PanelContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 0,
            OffsetBottom = 44
        };
        hudBar.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakeBottomBorderBox(ShopTheme.StageBarBg, ShopTheme.StageRule, 20, 5, 1));
        _uiRoot.AddChild(hudBar);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudBar.AddChild(hbox);

        var (dayChip, _, dayLbl) = ShopIcons.IconMetricChip(
            ShopIconKind.Calendar,
            "第 1 / 20 日",
            fontSize: 20,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            tooltip: "营业日",
            heading: true);
        _dayLabel = dayLbl;
        hbox.AddChild(dayChip);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        (_progressChip, _progressIcon, _progressLabel) = ShopIcons.IconMetricChip(
            ShopIconKind.Morning,
            "定额 3 客",
            fontSize: 16,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 16f);
        hbox.AddChild(_progressChip);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        var (cashChip, cashIcon, cashLbl) = ShopIcons.IconMetricChip(
            ShopIconKind.Coin,
            "¥150",
            fontSize: 20,
            iconColor: ShopTheme.StageInkBrass,
            textColor: ShopTheme.StageInkBrass,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true,
            mouseFilter: MouseFilterEnum.Ignore);
        _hudTelemetryCashIcon = cashIcon;
        _cashLabel = cashLbl;

        _hudTelemetryToggle = new Button
        {
            Name = "HudTelemetryToggle",
            CustomMinimumSize = new Vector2(36, 32),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "当日明细",
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "normal",
            ShopTheme.MakeBox(ShopTheme.StageBarBg, ShopTheme.StageRule, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "hover",
            ShopTheme.MakeBox(ShopTheme.StageHover, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "pressed",
            ShopTheme.MakeBox(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "focus",
            ShopTheme.MakeBox(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.MouseEntered += UpdateHudTelemetryToggleColors;
        _hudTelemetryToggle.MouseExited += () => { _hudTelemetryPressed = false; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.ButtonDown += () => { _hudTelemetryPressed = true; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.ButtonUp += () => { _hudTelemetryPressed = false; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.Pressed += () => SetHudTelemetryOpen(!_hudTelemetryOpen);
        hbox.AddChild(_hudTelemetryToggle);

        _hudTelemetryRow = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 8,
            OffsetRight = -8,
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _hudTelemetryRow.AddThemeConstantOverride("separation", 6);
        _hudTelemetryToggle.AddChild(_hudTelemetryRow);
        _hudTelemetryRow.AddChild(cashChip);

        _hudTelemetryChevron = ShopIcons.IconGlyph(ShopIconKind.ChevronDown, 13f, ShopTheme.InkSecondary);
        _hudTelemetryRow.AddChild(_hudTelemetryChevron);
        _hudTelemetryRow.MinimumSizeChanged += UpdateHudTelemetryToggleWidth;
        UpdateHudTelemetryToggleWidth();
        UpdateHudTelemetryToggleColors();

        hbox.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(tools);

        _invBtn = new HudIconButton { Name = "InventoryButton", Kind = HudIconKind.Warehouse, TooltipText = "仓库" };
        _invBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenInventoryRequested?.Invoke(); };
        tools.AddChild(_invBtn);

        _commBtn = new HudIconButton { Name = "Commissions", Kind = HudIconKind.Commission, TooltipText = "委托" };
        _commBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenCommissionsRequested?.Invoke(); };
        tools.AddChild(_commBtn);

        _paperBtn = new HudIconButton { Name = "PaperMailButton", Kind = HudIconKind.Mailbox, TooltipText = "报箱" };
        _paperBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenPaperMailRequested?.Invoke(); };
        tools.AddChild(_paperBtn);

        _ledgerBtn = new HudIconButton { Name = "LedgerButton", Kind = HudIconKind.Ledger, TooltipText = "账本" };
        _ledgerBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenLedgerRequested?.Invoke(); };
        tools.AddChild(_ledgerBtn);

        tools.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        var settingsBtn = new HudIconButton
        {
            Name = "SettingsButton",
            Kind = HudIconKind.Settings,
            TooltipText = "设置"
        };
        settingsBtn.Pressed += () =>
        {
            SetHudTelemetryOpen(false);
            DisableAutoSkip();
            OpenSettingsRequested?.Invoke();
        };
        tools.AddChild(settingsBtn);
    }

    private void UpdateHudTelemetryToggleWidth()
    {
        if (_hudTelemetryToggle is null || _hudTelemetryRow is null) return;
        float w = MathF.Max(36f, _hudTelemetryRow.GetCombinedMinimumSize().X + 16f);
        _hudTelemetryToggle.CustomMinimumSize = new Vector2(w, 32f);
    }

    private void BuildHudTelemetryPopover()
    {
        _hudTelemetryBackdrop = new ColorRect
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetTop = 44,
            Color = Colors.Transparent,
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _hudTelemetryBackdrop.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { Pressed: true } mb &&
                (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right))
            {
                SetHudTelemetryOpen(false);
                AcceptEvent();
            }
        };
        _uiRoot.AddChild(_hudTelemetryBackdrop);

        _hudTelemetryCard = new PanelContainer
        {
            Name = "HudTelemetryCard",
            Position = new Vector2(240, 46),
            CustomMinimumSize = new Vector2(256, 0),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _hudTelemetryCard.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 14, 8, 8, 14, 1, ShopTheme.RadiusSmall, withShadow: true));
        _uiRoot.AddChild(_hudTelemetryCard);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _hudTelemetryCard.AddChild(col);

        _telemetryUtilityLabel = AddTelemetryRow(col, ShopIconKind.Utility, "每日水电", "-¥25", ShopTheme.InkSecondary);
        _telemetryQuotaLabel = AddTelemetryRow(col, ShopIconKind.Customer, "今日定额", "定额 5 客 · 成交 0 笔", ShopTheme.StageInk);
        _telemetryRevenueLabel = AddTelemetryRow(col, ShopIconKind.Ledger, "今日收支", "售 +¥0 · 支 ¥0", ShopTheme.InkSecondary);
        col.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _telemetryProjectedLabel = AddTelemetryRow(col, ShopIconKind.Coin, "打烊预计", "¥125", ShopTheme.PineInk, bold: true);
    }

    private static Label AddTelemetryRow(
        VBoxContainer parent,
        ShopIconKind icon,
        string key,
        string initialVal,
        Color valColor,
        bool bold = false)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(ShopIcons.IconMetricChip(
            icon,
            key,
            fontSize: ShopTheme.TextXs,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 14f).Row);

        var valLbl = bold
            ? ShopTheme.MakeHeading(initialVal, ShopTheme.TextSm, valColor)
            : ShopTheme.MakeLabel(initialVal, ShopTheme.TextXs, valColor);
        valLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;
        valLbl.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(valLbl);
        parent.AddChild(row);
        return valLbl;
    }

    private void SetHudTelemetryOpen(bool open)
    {
        _hudTelemetryOpen = open;
        if (_hudTelemetryBackdrop is not null) _hudTelemetryBackdrop.Visible = open;
        if (_hudTelemetryCard is not null)
        {
            _hudTelemetryCard.Visible = open;
            if (open && _hudTelemetryToggle is not null)
            {
                _hudTelemetryCard.ResetSize();
                var vpSize = GetViewportRect().Size;
                float viewW = vpSize.X > 0f ? vpSize.X : (Size.X > 0f ? Size.X : 1280f);
                float viewH = vpSize.Y > 0f ? vpSize.Y : (Size.Y > 0f ? Size.Y : 720f);
                var minSize = _hudTelemetryCard.GetCombinedMinimumSize();
                float cardW = MathF.Max(256f, MathF.Max(_hudTelemetryCard.Size.X, minSize.X));
                float cardH = MathF.Max(_hudTelemetryCard.Size.Y, minSize.Y);

                float bottomLimit = (_avgLayer is not null && _avgLayer.Visible)
                    ? MathF.Min(viewH - 8f, _avgLayer.GetGlobalRect().Position.Y - 8f)
                    : viewH - 8f;
                float x = Math.Clamp(_hudTelemetryToggle.GlobalPosition.X - 8f, 20f, MathF.Max(20f, viewW - cardW - 20f));
                float y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                bool backdropDim = false;

                bool rackVis = _wallRack is not null && _wallRack.Visible;
                bool trayVis = _tradeTray is not null && _tradeTray.Visible;
                if (rackVis || trayVis)
                {
                    var rackRect = rackVis ? _wallRack!.GetGlobalRect() : new Rect2();
                    var trayRect = trayVis ? _tradeTray!.GetGlobalRect() : new Rect2();
                    float aisleLeft = rackVis ? rackRect.End.X + 12f : 20f;
                    float aisleRight = trayVis ? trayRect.Position.X - 12f : viewW - 20f;

                    if (aisleRight - aisleLeft >= cardW)
                    {
                        x = Math.Clamp(_hudTelemetryToggle.GlobalPosition.X - 8f, aisleLeft, aisleRight - cardW);
                        y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                    }
                    else
                    {
                        float belowTrayY = trayVis ? trayRect.End.Y + 8f : 46f;
                        float belowRackY = rackVis ? rackRect.End.Y + 8f : 46f;
                        float belowTrayMinX = rackVis ? rackRect.End.X + 8f : 20f;
                        float belowMaxX = MathF.Max(20f, viewW - cardW - 20f);
                        if (trayVis && belowTrayY + cardH <= bottomLimit && belowTrayMinX <= belowMaxX)
                        {
                            x = Math.Clamp(trayRect.End.X - cardW, belowTrayMinX, belowMaxX);
                            y = belowTrayY;
                        }
                        else if (rackVis && belowRackY + cardH <= bottomLimit)
                        {
                            x = Math.Clamp(20f, 20f, belowMaxX);
                            y = belowRackY;
                        }
                        else
                        {
                            x = MathF.Max(20f, (viewW - cardW) * 0.5f);
                            y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                            backdropDim = true;
                        }
                    }
                }

                if (_hudTelemetryBackdrop is not null)
                {
                    _hudTelemetryBackdrop.Color = backdropDim
                        ? new Color(0.08f, 0.06f, 0.05f, 0.28f)
                        : Colors.Transparent;
                }

                _hudTelemetryCard.Position = new Vector2(x, y);
                _hudTelemetryCard.ResetSize();
            }
        }
        if (_hudTelemetryChevron is not null)
        {
            _hudTelemetryChevron.Kind = open ? ShopIconKind.ChevronUp : ShopIconKind.ChevronDown;
        }
        if (_hudTelemetryToggle is not null)
        {
            _hudTelemetryToggle.TooltipText = open ? "收起明细" : "当日明细";
            _hudTelemetryToggle.AddThemeStyleboxOverride(
                "normal",
                ShopTheme.MakeBox(
                    open ? ShopTheme.StageSurface : ShopTheme.StageBarBg,
                    open ? ShopTheme.StageRuleStrong : ShopTheme.StageRule,
                    ShopTheme.RadiusSmall,
                    8,
                    2,
                    1));
        }
        UpdateHudTelemetryToggleColors();
    }

    private void UpdateHudTelemetryToggleColors()
    {
        if (_hudTelemetryToggle is null || _cashLabel is null || _hudTelemetryCashIcon is null || _hudTelemetryChevron is null)
        {
            return;
        }
        bool active = _hudTelemetryToggle.IsHovered() || _hudTelemetryPressed || _hudTelemetryOpen;
        Color cashColor = active
            ? ShopTheme.StageInk
            : (_hudTelemetryLowCash ? ShopTheme.DangerInk : ShopTheme.StageInkBrass);
        Color chevronColor = active ? ShopTheme.StageInk : ShopTheme.InkSecondary;
        _hudTelemetryCashIcon.IconColor = cashColor;
        _cashLabel.AddThemeColorOverride("font_color", cashColor);
        _hudTelemetryChevron.IconColor = chevronColor;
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
            _wallRack.Visible = shouldShow;
            if (shouldShow)
            {
                UpdateRackFoldVisuals();
                ScheduleRackLayoutUpdate();
            }
        }
        if (_session is not null) RefreshTopHud(_session.State);
    }

    private void BuildFloatingToast()
    {
        _toastAnchor = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = -20,
            OffsetTop = 48,
            OffsetBottom = 92,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _uiRoot.AddChild(_toastAnchor);

        _toastPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _toastPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 12, 6, 6, 12, 1, ShopTheme.RadiusSmall, withShadow: true));
        _toastAnchor.AddChild(_toastPanel);

        _toastLabel = ShopTheme.MakeLabel("", 14, ShopTheme.StageInk);
        _toastLabel.MouseFilter = MouseFilterEnum.Ignore;
        _toastPanel.AddChild(_toastLabel);
    }

    private void BuildLeftWallRack()
    {
        _wallRack = new PanelContainer
        {
            Name = "ShopWarehousePanel",
            Position = new Vector2(20, 52),
            CustomMinimumSize = new Vector2(380, 0),
            Size = new Vector2(380, 0),
            Visible = false
        };
        _wallRack.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 8, 8, 12, 1, ShopTheme.RadiusPanel, withShadow: true));
        _uiRoot.AddChild(_wallRack);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 5);
        _wallRack.AddChild(vbox);

        var stockHeader = new HBoxContainer();
        stockHeader.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(stockHeader);

        var (stockTitleRow, _, _) = ShopIcons.IconMetricChip(
            ShopIconKind.Warehouse,
            "仓库",
            fontSize: 14,
            iconColor: ShopTheme.StageInk,
            textColor: ShopTheme.StageInk,
            font: ShopTheme.FontSemibold,
            iconSize: 15f,
            heading: true);
        stockTitleRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stockHeader.AddChild(stockTitleRow);

        _pendingDeliveryBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Pending,
            "+1",
            "PendingDeliveryButton",
            stamp: true,
            padH: 8,
            padV: 4,
            fontSize: 12,
            minWidth: 56,
            minHeight: 32,
            iconSize: 13f,
            iconGap: 4f,
            tooltip: "收进暂存货品");
        _pendingDeliveryBtn.Visible = false;
        _pendingDeliveryBtn.Pressed += () => _session?.TryDrainPendingDeliveries();
        stockHeader.AddChild(_pendingDeliveryBtn);

        _rackStockCountLabel = ShopTheme.MakeLabel("0/30 · 0件", 12, ShopTheme.StageInkMuted);
        _rackStockCountLabel.VerticalAlignment = VerticalAlignment.Center;
        stockHeader.AddChild(_rackStockCountLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _warehouseGrid = new WarehouseGridControl
        {
            Name = "ShopWarehouseGrid",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        _warehouseGrid.ItemHovered += OnWarehouseItemHovered;
        _warehouseGrid.ItemSelected += OnWarehouseItemSelected;
        vbox.AddChild(_warehouseGrid);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Compact single-line hover/selected item inspector (zero guide prose)
        var inspectBox = new HBoxContainer
        {
            Name = "WarehouseInspector",
            CustomMinimumSize = new Vector2(0, 22),
            Visible = false
        };
        inspectBox.AddThemeConstantOverride("separation", 6);
        _inspectBox = inspectBox;
        vbox.AddChild(inspectBox);

        _inspectNameLabel = ShopTheme.MakeHeading("", 13, ShopTheme.StageInk);
        _inspectNameLabel.VerticalAlignment = VerticalAlignment.Center;
        inspectBox.AddChild(_inspectNameLabel);

        _inspectMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkBrass);
        _inspectMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        inspectBox.AddChild(_inspectMetaLabel);

        _inspectPriceLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _inspectPriceLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _inspectPriceLabel.VerticalAlignment = VerticalAlignment.Center;
        _inspectPriceLabel.ClipText = true;
        _inspectPriceLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        inspectBox.AddChild(_inspectPriceLabel);

        _rackDrawerScroll = new ScrollContainer
        {
            Name = "ShopRackDrawerScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false
        };
        vbox.AddChild(_rackDrawerScroll);

        _rackDrawerPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
        _rackDrawerScroll.AddChild(_rackDrawerPad);

        _rackDrawerBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rackDrawerBox.AddThemeConstantOverride("separation", 5);
        _rackDrawerPad.AddChild(_rackDrawerBox);

        _rackCommBox = new VBoxContainer { Visible = false };
        _rackCommBox.AddThemeConstantOverride("separation", 4);
        _rackDrawerBox.AddChild(_rackCommBox);

        _rackCommBox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _rackCommToggle = ShopIcons.CreateActionButton(
            ShopIconKind.ChevronRight,
            "委托 (0)",
            "RackCommToggle",
            active: false,
            padH: 8,
            padV: 4,
            fontSize: 13,
            minHeight: 32,
            iconSize: 13f,
            tooltip: "展开进行中委托",
            alignment: HorizontalAlignment.Left);
        _rackCommToggle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rackCommToggle.Pressed += () =>
        {
            _commExpanded = !_commExpanded;
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        };
        _rackCommBox.AddChild(_rackCommToggle);

        _rackCommNoticeDot = new Control
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -20f,
            OffsetRight = -8f,
            OffsetTop = -6f,
            OffsetBottom = 6f,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _rackCommNoticeDot.Draw += () =>
        {
            _rackCommNoticeDot.DrawCircle(_rackCommNoticeDot.Size * 0.5f, 3.8f, ShopTheme.StampRed);
        };
        _rackCommToggle.AddChild(_rackCommNoticeDot);

        _rackCommFlow = new HFlowContainer
        {
            Name = "RackCommFlow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _rackCommFlow.AddThemeConstantOverride("h_separation", 6);
        _rackCommFlow.AddThemeConstantOverride("v_separation", 4);
        _rackCommBox.AddChild(_rackCommFlow);

        _rackMemorialSection = new VBoxContainer
        {
            Name = "ShopMemorialSection",
            Visible = false
        };
        _rackMemorialSection.AddThemeConstantOverride("separation", 4);
        _rackDrawerBox.AddChild(_rackMemorialSection);

        _rackMemorialSection.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _rackMemorialToggle = ShopIcons.CreateActionButton(
            ShopIconKind.ChevronRight,
            "留念 (0)",
            "RackMemorialToggle",
            active: false,
            padH: 8,
            padV: 4,
            fontSize: 13,
            minHeight: 32,
            iconSize: 13f,
            tooltip: "展开留念库",
            alignment: HorizontalAlignment.Left);
        _rackMemorialToggle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rackMemorialToggle.Pressed += () =>
        {
            _memorialExpanded = !_memorialExpanded;
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        };
        _rackMemorialSection.AddChild(_rackMemorialToggle);

        _rackMemorialFlow = new HFlowContainer
        {
            Name = "ShopMemorialFlow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _rackMemorialFlow.AddThemeConstantOverride("h_separation", 5);
        _rackMemorialFlow.AddThemeConstantOverride("v_separation", 4);
        _rackMemorialSection.AddChild(_rackMemorialFlow);
    }

    private void BuildMorningDesk()
    {
        _morningDesk = new MorningCounterView
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -315,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _morningDesk.NewspaperRequested += () => OpenNewspaperRequested?.Invoke();
        _morningDesk.LettersRequested += () => OpenLettersRequested?.Invoke();
        _uiRoot.AddChild(_morningDesk);

        var actions = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -292,
            OffsetRight = -24,
            OffsetTop = -66,
            OffsetBottom = -24,
            Alignment = BoxContainer.AlignmentMode.End
        };
        actions.AddThemeConstantOverride("separation", 10);
        _morningDesk.AddChild(actions);

        _morningSaveBtn = ShopIcons.CreateActionButton(
            ShopIconKind.SaveDisk,
            "存档",
            "MorningSaveButton",
            stamp: false,
            hasNotice: false,
            padH: 14,
            padV: 6,
            fontSize: 16,
            minWidth: 88,
            minHeight: 42,
            iconSize: 16f);
        _morningSaveBtn.Pressed += () =>
        {
            DisableAutoSkip();
            SaveRequested?.Invoke();
        };
        actions.AddChild(_morningSaveBtn);

        var openShopBtn = ShopIcons.CreateActionButton(
            ShopIconKind.OpenDoor,
            "开门迎客",
            "OpenShopButton",
            stamp: true,
            padH: 18,
            padV: 6,
            fontSize: 16,
            minWidth: 154,
            minHeight: 42,
            iconSize: 16f);
        openShopBtn.Pressed += () => _session.OpenShopForToday();
        actions.AddChild(openShopBtn);

        (_morningArrivalsRow, _, _morningArrivals) = ShopIcons.IconMetricChip(
            ShopIconKind.Pending,
            "",
            fontSize: 16,
            iconColor: ShopTheme.StageInkBrass,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 18f,
            tooltip: "今晨到货",
            heading: true);
        _morningArrivalsRow.AnchorTop = 1f;
        _morningArrivalsRow.AnchorBottom = 1f;
        _morningArrivalsRow.OffsetLeft = 24;
        _morningArrivalsRow.OffsetTop = -52;
        _morningArrivalsRow.OffsetBottom = -24;
        _morningArrivalsRow.Visible = false;
        _morningDesk.AddChild(_morningArrivalsRow);
    }

    private void BuildCounterTradeTray()
    {
        _tradeTray = new PanelContainer
        {
            Name = "ShopTradeTray",
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -508,
            OffsetRight = -24,
            OffsetTop = 52,
            CustomMinimumSize = new Vector2(484, 0),
            Visible = false
        };
        _tradeTray.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.StageRuleStrong, 18, 14, 14, 18, 1, ShopTheme.RadiusPanel, withShadow: true));
        _uiRoot.AddChild(_tradeTray);

        var trayCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        trayCol.AddThemeConstantOverride("separation", 10);
        _tradeTray.AddChild(trayCol);

        _tradeContent = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tradeContent.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(_tradeContent);

        trayCol.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        // Persistent 1-item Counter Slot + Trash Bin row
        var counterRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        counterRow.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(counterRow);

        _counterSlot = new CounterSlotControl
        {
            Name = "ShopCounterSlot",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 124)
        };
        _counterSlot.CounterHovered += OnCounterItemHovered;
        counterRow.AddChild(_counterSlot);

        _trashBin = new TrashBinControl
        {
            Name = "ShopTrashBin",
            CustomMinimumSize = new Vector2(52, 62)
        };
        counterRow.AddChild(_trashBin);

        trayCol.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        _tradeActions = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tradeActions.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(_tradeActions);
    }

    private void BuildFloatingChoices()
    {
        _choiceOverlay = new VBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 612,
            OffsetRight = -36,
            OffsetTop = 104,
            OffsetBottom = -256,
            GrowVertical = GrowDirection.Begin,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _choiceOverlay.AddThemeConstantOverride("separation", 0);
        _uiRoot.AddChild(_choiceOverlay);

        _choiceScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = MouseFilterEnum.Pass
        };
        _choiceOverlay.AddChild(_choiceScroll);

        _choiceList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _choiceList.AddThemeConstantOverride("separation", 8);
        _choiceScroll.AddChild(_choiceList);
    }

    private void BuildAvgDialogueLayer()
    {
        _avgLayer = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 24,
            OffsetRight = -24,
            OffsetTop = -236,
            OffsetBottom = -16,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _uiRoot.AddChild(_avgLayer);

        // Main AVG dialogue window (top = 516, bottom = 704 on 720p viewport)
        _avgWindow = new PanelContainer
        {
            Name = "AvgDialogueWindow",
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 32,
            OffsetBottom = 0,
            MouseFilter = MouseFilterEnum.Stop
        };
        _avgWindow.AddThemeStyleboxOverride("panel", ShopTheme.MakeAvgWindowStyle());
        _avgWindow.GuiInput += OnAvgWindowGuiInput;
        _avgLayer.AddChild(_avgWindow);

        var bodyBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bodyBox.AddThemeConstantOverride("separation", 6);
        _avgWindow.AddChild(bodyBox);

        _dialogueLabel = ShopTheme.MakeLabel("", _dialogueFontSizePx, ShopTheme.StageInk, ShopTheme.DialogueFontRegular);
        _dialogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogueLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogueLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dialogueLabel.VerticalAlignment = VerticalAlignment.Center;
        _dialogueLabel.MouseFilter = MouseFilterEnum.Ignore;
        _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        bodyBox.AddChild(_dialogueLabel);

        var bottomIndicatorRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bottomIndicatorRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        _ctcLabel = ShopTheme.MakeLabel("▼", 14, ShopTheme.StageInkBrass, ShopTheme.DialogueFontRegular);
        _ctcLabel.MouseFilter = MouseFilterEnum.Ignore;
        bottomIndicatorRow.AddChild(_ctcLabel);
        bodyBox.AddChild(bottomIndicatorRow);

        // Clean architectural Nameplate straddling top-left edge (《千恋万花》 style)
        _namePlatePanel = new PanelContainer
        {
            Name = "SpeakerNameplate",
            Position = new Vector2(24, 0),
            CustomMinimumSize = new Vector2(156, 34),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _namePlatePanel.AddThemeStyleboxOverride("panel", ShopTheme.MakeAvgNameplateStyle());
        _avgLayer.AddChild(_namePlatePanel);

        var npRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        npRow.AddThemeConstantOverride("separation", 10);
        _namePlatePanel.AddChild(npRow);

        _speakerNameLabel = ShopTheme.MakeHeading("", 20, ShopTheme.NameplateText, ShopTheme.DialogueFontMedium);
        _speakerNameLabel.Name = "SpeakerName";
        _speakerNameLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerNameLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerNameLabel);

        _speakerRoleLabel = ShopTheme.MakeLabel("", 12, new Color("C9B6A0"), ShopTheme.DialogueFontRegular);
        _speakerRoleLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerRoleLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerRoleLabel);

        // AVG Quick Utility Strip docked along top-right rim of AVG window
        var quickRow = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -240,
            OffsetRight = -8,
            OffsetTop = 0,
            OffsetBottom = 32,
            GrowHorizontal = GrowDirection.Begin,
            Alignment = BoxContainer.AlignmentMode.End
        };
        quickRow.AddThemeConstantOverride("separation", 6);
        _avgLayer.AddChild(quickRow);

        var logBtn = ShopIcons.IconButton(ShopIconKind.LogScroll, "QuickLogButton", "记录", darkSurface: true, width: 36f, height: 32f);
        logBtn.Pressed += () =>
        {
            DisableAutoSkip();
            OpenBacklogRequested?.Invoke();
        };
        quickRow.AddChild(logBtn);

        _autoBtn = ShopIcons.IconButton(ShopIconKind.AutoPlay, "QuickAutoButton", "自动", darkSurface: true, width: 36f, height: 32f);
        _autoBtn.Pressed += ToggleAutoMode;
        quickRow.AddChild(_autoBtn);

        _skipBtn = ShopIcons.IconButton(ShopIconKind.FastForward, "QuickFastButton", "快进", darkSurface: true, width: 36f, height: 32f);
        _skipBtn.Pressed += ToggleSkipMode;
        quickRow.AddChild(_skipBtn);

        var hideBtn = ShopIcons.IconButton(ShopIconKind.HideEye, "QuickHideButton", "隐藏", darkSurface: true, width: 36f, height: 32f);
        hideBtn.Pressed += () => SetUiHidden(true);
        quickRow.AddChild(hideBtn);

        _saveQuickBtn = ShopIcons.IconButton(ShopIconKind.SaveDisk, "QuickSaveButton", "存档", darkSurface: true, width: 36f, height: 32f);
        _saveQuickBtn.Pressed += () =>
        {
            DisableAutoSkip();
            SaveRequested?.Invoke();
        };
        quickRow.AddChild(_saveQuickBtn);

        StartCtcPulse();
    }

    private void StartCtcPulse()
    {
        if (!IsInsideTree()) return;
        _ctcTween?.Kill();
        _ctcTween = CreateTween().SetLoops();
        _ctcTween.TweenProperty(_ctcLabel, "modulate:a", 0.40f, 0.65f).SetTrans(Tween.TransitionType.Sine);
        _ctcTween.TweenProperty(_ctcLabel, "modulate:a", 1.0f, 0.65f).SetTrans(Tween.TransitionType.Sine);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;

        // Typewriter progression
        if (_isTyping)
        {
            float speed = _skipMode ? _charsPerSecond * 8f : _charsPerSecond;
            _visibleCharsFloat += speed * dt;
            int count = (int)_visibleCharsFloat;
            if (count >= _currentFullText.Length)
            {
                FinishTypingCurrentLine();
            }
            else
            {
                _dialogueLabel.VisibleCharacters = count;
            }
            return;
        }

        // Skip / Auto-advance in linear StoryDialogue nodes
        if (_session.State.Phase == GamePhase.CustomerServe &&
            _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue &&
            _session.ActiveDialogue is { Choices.Count: 0 })
        {
            if (_skipMode)
            {
                _skipStepTimer += dt;
                if (_skipStepTimer >= 0.11f)
                {
                    _skipStepTimer = 0f;
                    _session.AdvanceDialogue();
                }
            }
            else if (_autoMode)
            {
                _autoWaitTimer += dt;
                float hold = Math.Clamp(0.85f + _currentFullText.Length * 0.035f, 1.0f, 2.8f) * _autoHoldMultiplier;
                if (_autoWaitTimer >= hold)
                {
                    _autoWaitTimer = 0f;
                    _session.AdvanceDialogue();
                }
            }
        }
        else if (_skipMode)
        {
            SetSkipMode(false);
        }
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

    private bool IsStoryDialogueActive() =>
        _session is not null &&
        _session.State.Phase == GamePhase.CustomerServe &&
        _session.State.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
        _session.ActiveDialogue is not null;

    private void OnAvgWindowGuiInput(InputEvent @event)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (_dragController?.IsDragging == true) return;

        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                HandleDialogueClickOrAdvance();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && IsStoryDialogueActive())
            {
                DisableAutoSkip();
                OpenBacklogRequested?.Invoke();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.Right && IsStoryDialogueActive())
            {
                SetUiHidden(true);
                AcceptEvent();
            }
        }
    }

    private void HandleDialogueClickOrAdvance()
    {
        if (_isTyping)
        {
            FinishTypingCurrentLine();
            return;
        }

        if (IsStoryDialogueActive() &&
            _session.ActiveDialogue is { Choices.Count: 0 })
        {
            _autoWaitTimer = 0f;
            _session.AdvanceDialogue();
        }
    }

    private void ToggleAutoMode()
    {
        SetAutoMode(!_autoMode);
        if (_autoMode) SetSkipMode(false);
    }

    private void ToggleSkipMode()
    {
        SetSkipMode(!_skipMode);
        if (_skipMode) SetAutoMode(false);
    }

    private void DisableAutoSkip()
    {
        SetAutoMode(false);
        SetSkipMode(false);
    }

    private void SetAutoMode(bool enabled)
    {
        _autoMode = enabled;
        _autoWaitTimer = 0f;
        if (_autoBtn is not null)
        {
            _autoBtn.Active = enabled;
        }
    }

    private void SetSkipMode(bool enabled)
    {
        _skipMode = enabled;
        _skipStepTimer = 0f;
        if (_skipBtn is not null)
        {
            _skipBtn.Active = enabled;
        }
    }

    private void SetUiHidden(bool hidden)
    {
        _isUiHidden = hidden;
        if (hidden)
        {
            SetHudTelemetryOpen(false);
            _dragController?.CancelDrag();
        }
        if (_uiRoot is not null)
        {
            _uiRoot.Visible = !hidden;
        }
        if (_stageClipMask is not null)
        {
            _stageClipMask.OffsetBottom = hidden ? 0 : -16;
        }
    }

    private void OnNotificationRaised(string message)
    {
        if (!IsInsideTree() || _toastPanel is null || string.IsNullOrWhiteSpace(message)) return;
        if (message.StartsWith("婉拒", StringComparison.Ordinal)) Sfx.Play("paper", -10f);

        bool wrap = message.Length > 28;
        _toastLabel.AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _toastLabel.CustomMinimumSize = wrap ? new Vector2(320, 0) : Vector2.Zero;
        _toastLabel.Text = message;

        _toastPanel.Size = Vector2.Zero;
        _toastPanel.Visible = true;
        _toastPanel.Modulate = Colors.White;

        _toastTween?.Kill();
        _toastTween = CreateTween();
        _toastTween.TweenInterval(2.0f);
        _toastTween.TweenProperty(_toastPanel, "modulate:a", 0f, 0.35f);
        _toastTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(_toastPanel)) _toastPanel.Visible = false;
        }));
    }

    public void Refresh()
    {
        if (_session is null) return;
        var st = _session.State;

        _dragController?.CancelDrag();
        SetUiHidden(false);
        RefreshTopHud(st);
        RefreshWallRack(st);

        ClearContainer(_tradeContent);
        ClearContainer(_tradeActions);
        ClearContainer(_choiceList);

        bool isStoryActive = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
            _session.ActiveDialogue is not null;
        bool isTradeVisit = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is not null &&
            !isStoryActive;

        if (!isTradeVisit || !string.Equals(_lastTradeVisitId, st.CurrentVisit!.VisitId, StringComparison.Ordinal))
        {
            ClearTradeFx();
        }

        _tradeTray.CustomMinimumSize = new Vector2(484, 0);
        _tradeTray.OffsetLeft = -508;
        _tradeTray.OffsetRight = -24;
        _avgLayer.OffsetTop = isTradeVisit ? -124 : -236;
        _toastAnchor.OffsetLeft = isTradeVisit ? 404 : 20;
        _toastAnchor.OffsetRight = isTradeVisit ? -512 : -20;

        if (st.Phase == GamePhase.MorningBriefing)
        {
            DisableAutoSkip();
            ApplyTimeGrade(GamePhase.MorningBriefing);
            _characterStage.Visible = false;
            _wallRack.Visible = false;
            _tradeTray.Visible = false;
            _choiceOverlay.Visible = false;
            _avgLayer.Visible = false;
            _morningDesk.Visible = true;
            _lastPortraitKey = string.Empty;
            _lastPortraitExpression = string.Empty;
            _lastPortraitTextureKey = string.Empty;
            var arrivals = st.TodayLedger.CompletedCommissionOutputs;
            _morningArrivalsRow.Visible = arrivals.Count > 0;
            _morningArrivals.Text = "到货 · " + string.Join("、", arrivals);
        }
        else if (st.Phase == GamePhase.CustomerServe && st.CurrentVisit is not null)
        {
            bool closingScene = st.CurrentVisit.ScheduledEventId is { } eventId && _session.Data.GetScheduledVisit(eventId)?.AtClosing == true;
            ApplyTimeGrade(closingScene ? GamePhase.ClosingSettlement : GamePhase.CustomerServe);
            _morningDesk.Visible = false;
            _characterStage.Visible = true;
            _avgLayer.Visible = true;

            var v = st.CurrentVisit;
            bool isStory = isStoryActive;
            bool hasChoices = isStory && _session.ActiveDialogue is { Choices.Count: > 0 };
            string nextPortraitKey = isStory && !string.IsNullOrWhiteSpace(_session.ActiveDialogue!.CurrentNode.PortraitKey)
                ? _session.ActiveDialogue.CurrentNode.PortraitKey
                : v.PortraitKey;
            bool switchingCharacter = !string.Equals(_lastPortraitKey, nextPortraitKey, StringComparison.Ordinal);

            // Linear AVG lines center the character; branching choices step character to left stage;
            // Trade visits center customer cleanly in the open window between Warehouse (400px) and Counter (776px)
            _wallRack.Visible = !isStory;
            if (!isStory)
            {
                UpdateRackFoldVisuals();
                ScheduleRackLayoutUpdate();
            }
            _autoBtn.Visible = isStory;
            _skipBtn.Visible = isStory;
            float targetX = !isStory ? 363f : (hasChoices ? 136f : 415f);
            MoveCharacterStage(targetX, immediate: switchingCharacter);

            if (isStory && _session.ActiveDialogue is not null)
            {
                _tradeTray.Visible = false;
                RenderStoryDialogueStage(v, _session.ActiveDialogue);
            }
            else
            {
                DisableAutoSkip();
                _choiceOverlay.Visible = false;
                _tradeTray.Visible = true;
                RenderTradeStage(v);
                _tradeTray.ResetSize();
            }
        }
        else
        {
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
        }
    }

    private static Texture2D? _lampGlowTexture;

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

    private void RefreshTopHud(GameState st)
    {
        int util = _session.Data.Config.DailyUtilityCost;
        int quota = _session.Data.Config.GetQuotaForDay(st.Day);
        var today = st.TodayLedger;
        int todayOut = today.PurchaseExpense + today.CommissionExpense;
        int projected = st.Phase == GamePhase.ClosingSettlement ? st.Cash : st.Cash - util;

        _dayLabel.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 日";
        _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
        _hudTelemetryLowCash = st.Cash < util;
        UpdateHudTelemetryToggleColors();
        UpdateHudTelemetryToggleWidth();

        if (_telemetryUtilityLabel is not null)
        {
            _telemetryUtilityLabel.Text = $"-¥{util}";
            _telemetryUtilityLabel.AddThemeColorOverride("font_color", st.Cash < util ? ShopTheme.DangerInk : ShopTheme.InkSecondary);
        }
        if (_telemetryQuotaLabel is not null)
        {
            _telemetryQuotaLabel.Text = $"定额 {quota} 客 · 成交 {today.TradesCompleted} 笔";
        }
        if (_telemetryRevenueLabel is not null)
        {
            _telemetryRevenueLabel.Text = $"售 {ShopTheme.FormatInflow(today.SalesIncome)} · 支 {ShopTheme.FormatOutflow(todayOut)}";
        }
        if (_telemetryProjectedLabel is not null)
        {
            _telemetryProjectedLabel.Text = ShopTheme.FormatMoney(projected);
            _telemetryProjectedLabel.AddThemeColorOverride("font_color", projected < 0 ? ShopTheme.DangerInk : ShopTheme.PineInk);
        }

        if (st.Phase == GamePhase.MorningBriefing)
        {
            _progressIcon.Kind = ShopIconKind.Morning;
            _progressLabel.Text = $"定额 {_session.Data.Config.GetQuotaForDay(st.Day)} 客";
        }
        else if (st.Phase == GamePhase.CustomerServe && st.TodayQueue.Count > 0)
        {
            bool atClosing = st.CurrentVisit?.ScheduledEventId is { } id && _session.Data.GetScheduledVisit(id)?.AtClosing == true;
            if (atClosing)
            {
                _progressIcon.Kind = ShopIconKind.Clock;
                _progressLabel.Text = "打烊后";
            }
            else
            {
                int cur = Math.Min(st.CurrentCustomerIndex + 1, st.TodayQueue.Count);
                _progressIcon.Kind = ShopIconKind.Customer;
                _progressLabel.Text = $"{cur}/{st.TodayQueue.Count}";
            }
        }
        else
        {
            _progressIcon.Kind = ShopIconKind.Clock;
            _progressLabel.Text = "打烊";
        }

        int usedCells = _session.Economy.GetOccupiedCellCount(st);
        int totalCells = _session.Economy.GetTotalCellCount(st);
        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        int readyComm = _session.GetReadyToClaimCommissions().Count;
        bool canCraftAny = _session.Commissions
            .GetAvailableRecipes(st, _session.Data)
            .Any(r => _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);

        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        int unreadPaper = st.Story.ReadPaperDays.Contains(st.Day) ? 0 : 1;
        int unreadMails = mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                           (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));
        int unreadTotal = unreadPaper + unreadMails;

        _invBtn.Count = usedCells;
        _invBtn.HasNotice = st.CounterItem is not null;
        _commBtn.Count = activeComm;
        _commBtn.HasNotice = canCraftAny || activeComm > 0;
        _commBtn.Active = _activeOverlay == OverlayMode.Commissions;

        _paperBtn.Count = unreadTotal;
        _paperBtn.HasNotice = unreadTotal > 0;
        _paperBtn.Active = _activeOverlay == OverlayMode.PaperAndMail;
        _paperBtn.Visible = st.Phase != GamePhase.MorningBriefing;
        _ledgerBtn.Active = _activeOverlay == OverlayMode.Ledger;
        _invBtn.Active = _activeOverlay == OverlayMode.Inventory;
        if (st.Phase == GamePhase.MorningBriefing)
        {
            _morningDesk.Refresh(unreadPaper > 0, mails.Count, unreadMails);
        }
    }

    private void RefreshWallRack(GameState st)
    {
        ClearContainer(_rackCommFlow);
        ClearContainer(_rackMemorialFlow);

        int usedCells = _session.Economy.GetOccupiedCellCount(st);
        int totalCells = _session.Economy.GetTotalCellCount(st);
        _rackStockCountLabel.Text = $"{usedCells}/{totalCells} · {st.WarehouseItems.Count}件";
        _rackStockCountLabel.AddThemeColorOverride(
            "font_color",
            usedCells >= totalCells ? ShopTheme.DangerInk : ShopTheme.StageInkMuted);

        _pendingDeliveryBtn.Visible = st.PendingDeliveryItemIds.Count > 0;
        if (_pendingDeliveryBtn.Visible)
        {
            _pendingDeliveryBtn.Text = $"+{st.PendingDeliveryItemIds.Count}";
        }

        _warehouseGrid.Refresh();
        RefreshInspectorFromCurrentSelection();

        var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();
        _rackCommBox.Visible = active.Count > 0;
        bool hasReadyComm = false;
        if (active.Count > 0)
        {
            foreach (var comm in active)
            {
                var recipe = _session.Data.GetCommission(comm.RecipeId);
                var outItem = recipe is not null ? _session.Data.GetItem(recipe.OutputItemId) : null;
                int rem = Math.Max(0, comm.DueDay - st.Day);
                bool ready = comm.DueDay <= st.Day;
                if (ready) hasReadyComm = true;

                var chipBtn = new Button
                {
                    Text = ready
                        ? $"{outItem?.Name ?? recipe?.Title ?? comm.RecipeId} · 待领"
                        : $"{outItem?.Name ?? recipe?.Title ?? comm.RecipeId} · 委托{rem}日",
                    CustomMinimumSize = new Vector2(0, 32),
                    FocusMode = FocusModeEnum.None
                };
                ShopTheme.StyleStageButton(chipBtn, active: ready, hasNotice: true, padH: 7, padV: 4, fontSize: 12);
                chipBtn.AddThemeColorOverride("font_pressed_color", Colors.White);
                chipBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
                _rackCommFlow.AddChild(chipBtn);
            }
        }
        _rackCommToggle.Text = $"委托 ({active.Count})";
        _rackCommNoticeDot.Visible = hasReadyComm;

        var memorials = _session.GetMemorialItems();
        _rackMemorialSection.Visible = memorials.Count > 0;
        _rackMemorialToggle.Text = $"留念 ({memorials.Count})";
        foreach (var entry in memorials)
        {
            var def = _session.Data.GetItem(entry.ItemId);
            var name = def?.Name ?? entry.ItemId;
            var icon = ShopTheme.MakeItemIconWidget(entry.ItemId, name, 28, isMemorial: true, onDarkSurface: true);
            icon.Name = $"ShopMemorialTile_{entry.ItemId}";
            icon.TooltipText = def is not null ? $"{def.Name} · 第 {entry.AcquiredDay} 日\n{def.Description}" : name;
            icon.MouseDefaultCursorShape = CursorShape.PointingHand;
            var capturedDef = def;
            var capturedDay = entry.AcquiredDay;
            icon.MouseEntered += () => SetMemorialInspectorContent(capturedDef, capturedDay);
            icon.MouseExited += RefreshInspectorFromCurrentSelection;
            icon.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    SetMemorialInspectorContent(capturedDef, capturedDay);
                    AcceptEvent();
                }
            };
            _rackMemorialFlow.AddChild(icon);
        }

        UpdateRackFoldVisuals();
        ScheduleRackLayoutUpdate();
    }

    private void ScheduleRackLayoutUpdate()
    {
        if (IsInsideTree())
        {
            Callable.From(UpdateRackFoldVisuals).CallDeferred();
        }
    }

    private void UpdateRackFoldVisuals()
    {
        if (_rackCommToggle is not null && _rackCommFlow is not null)
        {
            _rackCommFlow.Visible = _commExpanded;
            _rackCommToggle.IconKind = _commExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _rackCommToggle.TooltipText = _commExpanded ? "收起委托" : "展开进行中委托";
        }
        if (_rackMemorialToggle is not null && _rackMemorialFlow is not null)
        {
            _rackMemorialFlow.Visible = _memorialExpanded;
            _rackMemorialToggle.IconKind = _memorialExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _rackMemorialToggle.TooltipText = _memorialExpanded ? "收起留念库" : "展开留念库";
        }
        if (_rackDrawerScroll is not null && _rackDrawerBox is not null && _wallRack is not null)
        {
            bool hasSections = (_rackCommBox?.Visible ?? false) || (_rackMemorialSection?.Visible ?? false);
            if (!hasSections)
            {
                _rackDrawerScroll.Visible = false;
                _rackDrawerScroll.CustomMinimumSize = Vector2.Zero;
                _rackDrawerScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
                if (_rackDrawerPad is not null) _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
            }
            else
            {
                _rackDrawerScroll.Visible = true;
                if (!_commExpanded && !_memorialExpanded)
                {
                    if (_rackDrawerPad is not null) _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
                    _rackDrawerScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
                    _rackDrawerScroll.CustomMinimumSize = Vector2.Zero;
                }
                else if (_wallRack.IsVisibleInTree())
                {
                    float viewportH = GetViewportRect().Size.Y;
                    if (viewportH <= 0f) viewportH = 720f;
                    // _wallRack top is 52f; _avgLayer top during trade visits is (viewportH - 124f); reserve >= 8px clearance (<= 588f at 720p).
                    float maxRackH = MathF.Max(240f, viewportH - 184f);
                    float scrollMinY = _rackDrawerScroll.GetCombinedMinimumSize().Y;
                    float rackMinY = _wallRack.GetCombinedMinimumSize().Y;
                    float chromeH = MathF.Max(0f, rackMinY - scrollMinY);
                    float maxDrawerH = MathF.Max(32f, maxRackH - chromeH);
                    float contentH = MathF.Max(0f, _rackDrawerBox.GetCombinedMinimumSize().Y);
                    bool needsScroll = contentH > maxDrawerH;

                    if (_rackDrawerPad is not null)
                    {
                        _rackDrawerPad.AddThemeConstantOverride("margin_right", needsScroll ? 6 : 0);
                    }
                    if (needsScroll)
                    {
                        contentH = MathF.Max(0f, _rackDrawerBox.GetCombinedMinimumSize().Y);
                    }
                    _rackDrawerScroll.VerticalScrollMode = needsScroll
                        ? ScrollContainer.ScrollMode.Auto
                        : ScrollContainer.ScrollMode.Disabled;
                    _rackDrawerScroll.CustomMinimumSize = needsScroll
                        ? new Vector2(0f, maxDrawerH)
                        : Vector2.Zero;
                }
            }
        }
        if (_wallRack is not null && _warehouseGrid is not null)
        {
            float panelW = Math.Max(380f, _warehouseGrid.CustomMinimumSize.X + 24f);
            _wallRack.CustomMinimumSize = new Vector2(panelW, 0);
            _wallRack.ResetSize();
        }
    }

    private void OnWarehouseItemHovered(WarehouseItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            RefreshInspectorFromCurrentSelection();
        }
    }

    private void OnWarehouseItemSelected(WarehouseItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            SetInspectorContent(null, 0, 0);
        }
    }

    private void OnCounterItemHovered(CounterItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            RefreshInspectorFromCurrentSelection();
        }
    }

    private void RefreshInspectorFromCurrentSelection()
    {
        if (_session is null) return;
        var selId = _warehouseGrid.SelectedInstanceId;
        if (!string.IsNullOrEmpty(selId))
        {
            var item = _session.Economy.GetWarehouseItem(_session.State, selId);
            var def = item is not null ? _session.Data.GetItem(item.ItemId) : null;
            if (item is not null && def is not null)
            {
                SetInspectorContent(def, item.Width, item.Height);
                return;
            }
        }
        SetInspectorContent(null, 0, 0);
    }

    private void inspectBoxPlaceholderVisible(bool visible)
    {
        if (_inspectBox is null) return;
        bool changed = _inspectBox.Visible != visible;
        _inspectBox.Visible = visible;
        if (changed)
        {
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        }
    }

    private void SetInspectorContent(ItemDef? def, int width, int height)
    {
        if (_inspectNameLabel is null) return;
        inspectBoxPlaceholderVisible(def is not null);
        if (def is null)
        {
            inspectBoxPlaceholderVisible(false);
            return;
        }

        _inspectNameLabel.Text = def.Name;
        _inspectMetaLabel.Text = $"{width}×{height} · {CategoryLabel(def.Category)}";
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _inspectPriceLabel.Text = $"售 ¥{def.SellPrice}";
    }

    private void SetMemorialInspectorContent(ItemDef? def, int acquiredDay)
    {
        if (_inspectNameLabel is null || def is null) return;
        inspectBoxPlaceholderVisible(true);
        _inspectNameLabel.Text = def.Name;
        _inspectMetaLabel.Text = $"第 {acquiredDay} 日";
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _inspectPriceLabel.Text = def.Description;
    }

    private void OnItemDroppedOnWarehouse(DragPayload payload, int cellX, int cellY)
    {
        if (_session is null) return;

        if (payload.Source == DragSourceKind.Warehouse)
        {
            var existing = _session.Economy.GetWarehouseItem(_session.State, payload.InstanceId);
            if (existing is not null && existing.X == cellX && existing.Y == cellY)
            {
                return;
            }
            _session.MoveWarehouseItem(payload.InstanceId, cellX, cellY);
        }
        else
        {
            _session.MoveCounterToWarehouse(cellX, cellY);
        }
    }

    private void OnItemDroppedOnCounter(DragPayload payload)
    {
        if (_session is null || payload.Source == DragSourceKind.Counter) return;

        if (_session.State.CounterItem is null)
        {
            _session.MoveWarehouseToCounter(payload.InstanceId);
        }
        else
        {
            var res = _session.SwapWarehouseAndCounter(payload.InstanceId);
            if (!res.Success)
            {
                _counterSlot.PlayRejectShake(res.ErrorCode == ActionErrorCode.WarehouseFull ? "仓库已满" : null);
            }
        }
    }

    private void OnItemDroppedOnTrash(DragPayload payload)
    {
        if (_session is null) return;

        var res = payload.Source == DragSourceKind.Warehouse
            ? _session.DiscardWarehouseItem(payload.InstanceId)
            : _session.DiscardCounterItem();
        if (res.Success)
        {
            _trashBin.PlayDiscardFeedback();
        }
    }

    private void MoveCharacterStage(float targetX, bool immediate = false)
    {
        bool alreadyAtTarget = Math.Abs(_targetStageX - targetX) < 1f &&
                               (_stageTween?.IsRunning() == true || Math.Abs(_characterStage.Position.X - targetX) < 1f);
        if (alreadyAtTarget)
        {
            if (immediate)
            {
                _stageTween?.Kill();
                _characterStage.Position = new Vector2(targetX, _characterStage.Position.Y);
            }
            return;
        }
        _targetStageX = targetX;

        _stageTween?.Kill();
        if (IsInsideTree() && !InstantTextMode && !immediate)
        {
            _stageTween = CreateTween();
            _stageTween
                .TweenProperty(_characterStage, "position:x", targetX, 0.20f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        else
        {
            _characterStage.Position = new Vector2(targetX, _characterStage.Position.Y);
        }
    }

    private void UpdateCharacterSprite(
        string portraitKey,
        string? expression,
        string? fallbackPortraitKey,
        string fallbackGlyph,
        bool isProtagonistSpeaking,
        string animToken)
    {
        var normalizedExpression = DialoguePortraitRules.NormalizeExpression(expression);
        bool keyChanged = !string.Equals(_lastPortraitKey, portraitKey, StringComparison.Ordinal);
        _lastPortraitKey = portraitKey;
        _lastPortraitExpression = normalizedExpression;

        var (tex, resolvedKey) = AssetCatalog.GetCharacterPortraitWithKey(portraitKey, normalizedExpression, fallbackPortraitKey);
        _lastPortraitTextureKey = resolvedKey;
        var targetTint = isProtagonistSpeaking
            ? new Color(0.68f, 0.65f, 0.62f, 1.0f)
            : Colors.White;

        if (tex is not null)
        {
            _portraitTexture.Texture = tex;
            _portraitTexture.Visible = true;
            _portraitFallback.Visible = false;

            if (IsInsideTree() && !InstantTextMode)
            {
                if (keyChanged)
                {
                    _emoteTween?.Kill();
                    _portraitTexture.Modulate = new Color(targetTint.R, targetTint.G, targetTint.B, 0f);
                    _characterStage.Position = new Vector2(_characterStage.Position.X, StageBaseY + 8f);
                    _emoteTween = CreateTween();
                    _emoteTween.SetParallel(true);
                    _emoteTween.TweenProperty(_portraitTexture, "modulate", targetTint, 0.18f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                    _emoteTween.TweenProperty(_characterStage, "position:y", StageBaseY, 0.18f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else if (!string.Equals(_lastAnimToken, animToken, StringComparison.Ordinal))
                {
                    _emoteTween?.Kill();
                    _emoteTween = CreateTween();
                    _emoteTween.TweenProperty(_portraitTexture, "modulate", targetTint, 0.14f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else
                {
                    _portraitTexture.Modulate = targetTint;
                }
            }
            else
            {
                _characterStage.Position = new Vector2(_targetStageX, StageBaseY);
                _portraitTexture.Modulate = targetTint;
            }
        }
        else
        {
            _portraitTexture.Visible = false;
            _portraitFallback.Visible = true;
            _portraitGlyph.Text = fallbackGlyph;
        }

        _lastAnimToken = animToken;
    }

    private void RenderStoryDialogueStage(CustomerVisit visit, ActiveDialogueState dlg)
    {
        var node = dlg.CurrentNode;
        bool isPureNarration = ShopTheme.TryUnwrapPureNarration(node.Text, out var narrationText);
        bool isProtagonist = !isPureNarration && string.Equals(node.Speaker, "阿林", StringComparison.Ordinal);
        string portraitKey = !string.IsNullOrWhiteSpace(node.PortraitKey) ? node.PortraitKey : visit.PortraitKey;
        var glyph = string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1];

        UpdateCharacterSprite(
            portraitKey,
            node.Expression,
            visit.PortraitKey,
            glyph,
            isProtagonist,
            $"story|{visit.VisitId}|{node.Id}");

        string speaker = isPureNarration ? string.Empty : node.Speaker;
        string role = isPureNarration
            ? string.Empty
            : (isProtagonist
                ? "代理店主"
                : (string.Equals(node.Speaker, visit.DisplayName, StringComparison.Ordinal) ? visit.RoleTitle : ""));

        bool linearCanAdvance = dlg.Choices.Count == 0;
        string ctcSymbol = string.IsNullOrWhiteSpace(node.NextNodeId) ? "▸" : "▼";

        SetAvgBoxContent(
            speaker: speaker,
            role: role,
            isProtagonist: isProtagonist,
            text: isPureNarration ? narrationText : node.Text,
            signature: $"dlg|{visit.VisitId}|{node.Id}",
            allowsClickAdvance: linearCanAdvance,
            ctcSymbol: ctcSymbol,
            isNarration: isPureNarration);

        if (dlg.Choices.Count > 0)
        {
            _choiceOverlay.Visible = true;
            int estStackHeight = 0;
            for (int i = 0; i < dlg.Choices.Count; i++)
            {
                var choice = dlg.Choices[i];
                var clean = StripTrailingCostParenthetical(ShopTheme.NormalizeQuotes(choice.Definition.Text));
                int estLines = Math.Max(1, (clean.Length + 25) / 26);
                estStackHeight += 22 + estLines * 22 + (i > 0 ? 8 : 0);
                _choiceList.AddChild(BuildAvgChoiceBanner(choice, i + 1));
            }

            bool needsScroll = dlg.Choices.Count > 4 || estStackHeight > 352;
            _choiceScroll.VerticalScrollMode = needsScroll
                ? ScrollContainer.ScrollMode.Auto
                : ScrollContainer.ScrollMode.Disabled;
            _choiceScroll.CustomMinimumSize = needsScroll ? new Vector2(0, 360) : Vector2.Zero;
        }
        else
        {
            _choiceOverlay.Visible = false;
        }
    }

    private Control BuildAvgChoiceBanner(EvaluatedChoice choice, int displayNumber)
    {
        var cleanText = StripTrailingCostParenthetical(ShopTheme.NormalizeQuotes(choice.Definition.Text));
        var rightTag = choice.IsAvailable
            ? FormatChoiceEffectTag(choice)
            : FormatChoiceUnavailableTag(choice, cleanText);

        var wrapper = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        wrapper.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        var btn = new Button
        {
            Disabled = !choice.IsAvailable,
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = choice.IsAvailable ? CursorShape.PointingHand : CursorShape.Arrow
        };
        btn.AddThemeStyleboxOverride("normal", MakeChoiceBox(ShopTheme.StageBg, ShopTheme.StageRuleStrong));
        btn.AddThemeStyleboxOverride("hover", MakeChoiceBox(ShopTheme.StageHover, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("pressed", MakeChoiceBox(ShopTheme.StampRedPressed, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("focus", MakeChoiceBox(ShopTheme.StageHover, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("disabled", MakeChoiceBox(ShopTheme.StageDisabled, ShopTheme.StageRule));
        btn.Pressed += () => PickDialogueChoice(choice);
        wrapper.AddChild(btn);

        var margin = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 11);
        margin.AddThemeConstantOverride("margin_bottom", 11);
        wrapper.AddChild(margin);

        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);

        var numColor = choice.IsAvailable ? ShopTheme.StageInkBrass : ShopTheme.InkMuted;
        var textColor = choice.IsAvailable ? ShopTheme.StageInk : ShopTheme.InkMuted;

        var numLbl = ShopTheme.MakeHeading($"{displayNumber}.", 16, numColor, ShopTheme.DialogueFontMedium);
        numLbl.CustomMinimumSize = new Vector2(22, 0);
        numLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        numLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(numLbl);

        var txtLbl = ShopTheme.MakeLabel(cleanText, 16, textColor, ShopTheme.DialogueFontRegular);
        txtLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        txtLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        txtLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        txtLbl.AddThemeConstantOverride("line_spacing", 4);
        txtLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(txtLbl);

        Label? tagLbl = null;
        if (!string.IsNullOrWhiteSpace(rightTag))
        {
            var tagColor = choice.IsAvailable ? ShopTheme.StageInkBrass : ShopTheme.DangerInk;
            tagLbl = ShopTheme.MakeHeading(rightTag, 14, tagColor, ShopTheme.DialogueFontMedium);
            tagLbl.HorizontalAlignment = HorizontalAlignment.Right;
            tagLbl.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            tagLbl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            tagLbl.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(tagLbl);
        }

        if (choice.IsAvailable)
        {
            bool isHovered = false;
            bool isPressed = false;
            void UpdateChoiceColors()
            {
                if (isPressed && isHovered)
                {
                    numLbl.AddThemeColorOverride("font_color", Colors.White);
                    txtLbl.AddThemeColorOverride("font_color", Colors.White);
                    tagLbl?.AddThemeColorOverride("font_color", Colors.White);
                }
                else if (isHovered)
                {
                    numLbl.AddThemeColorOverride("font_color", ShopTheme.InkSecondary);
                    txtLbl.AddThemeColorOverride("font_color", ShopTheme.StageInk);
                    tagLbl?.AddThemeColorOverride("font_color", ShopTheme.InkSecondary);
                }
                else
                {
                    numLbl.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
                    txtLbl.AddThemeColorOverride("font_color", ShopTheme.StageInk);
                    tagLbl?.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
                }
            }

            btn.MouseEntered += () => { isHovered = true; UpdateChoiceColors(); };
            btn.MouseExited += () => { isHovered = false; UpdateChoiceColors(); };
            btn.ButtonDown += () => { isPressed = true; UpdateChoiceColors(); };
            btn.ButtonUp += () => { isPressed = false; UpdateChoiceColors(); };
        }

        return wrapper;
    }

    private static StyleBoxFlat MakeChoiceBox(Color bg, Color border)
    {
        var box = ShopTheme.MakeBox(bg, border, ShopTheme.RadiusSmall, 0, 0, 1);
        box.ShadowColor = new Color(0f, 0f, 0f, 0.26f);
        box.ShadowSize = 6;
        box.ShadowOffset = new Vector2(0, 2);
        return box;
    }

    private string FormatChoiceEffectTag(EvaluatedChoice choice)
    {
        int cashDelta = choice.Definition.Actions
            .Where(a => a.Type == DialogueActionType.AdjustCash)
            .Sum(a => a.Amount);
        cashDelta -= choice.Definition.Actions
            .Where(a => a.Type == DialogueActionType.StartCommission)
            .Sum(a => _session.Data.GetCommission(a.Target)?.Fee ?? 0);
        return cashDelta != 0 ? ShopTheme.FormatSignedMoney(cashDelta) : string.Empty;
    }

    private string FormatChoiceUnavailableTag(EvaluatedChoice choice, string cleanText)
    {
        var c = choice.Definition;
        if (!string.IsNullOrWhiteSpace(c.RequireItemId) &&
            _session.Economy.GetItemCount(_session.State, c.RequireItemId) <= 0)
        {
            var itemName = _session.Data.GetItem(c.RequireItemId)?.Name ?? c.RequireItemId;
            return cleanText.Contains(itemName, StringComparison.Ordinal) ? "无现货" : $"缺 {itemName}";
        }

        foreach (var act in c.Actions)
        {
            if (act.Type == DialogueActionType.TakePlayerItem && !string.IsNullOrWhiteSpace(act.Target))
            {
                int reqQty = Math.Max(1, act.Amount);
                if (_session.Economy.GetItemCount(_session.State, act.Target) < reqQty)
                {
                    var itemName = _session.Data.GetItem(act.Target)?.Name ?? act.Target;
                    if (reqQty == 1 && cleanText.Contains(itemName, StringComparison.Ordinal))
                    {
                        return "无现货";
                    }
                    return reqQty > 1 ? $"缺 {itemName} ×{reqQty}" : $"缺 {itemName}";
                }
            }
        }

        return choice.UnavailableReason ?? "不可选";
    }

    private static string StripTrailingCostParenthetical(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var trimmed = text.Trim();

        int asciiOpen = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
        if (asciiOpen < 0 && trimmed.EndsWith(')'))
        {
            asciiOpen = trimmed.LastIndexOf('(');
        }
        if (asciiOpen > 0 && trimmed.EndsWith(')') && trimmed[asciiOpen..].Contains('¥'))
        {
            return trimmed[..asciiOpen].TrimEnd();
        }

        int cjkOpen = trimmed.LastIndexOf('（');
        if (cjkOpen > 0 && trimmed.EndsWith('）') && trimmed[cjkOpen..].Contains('¥'))
        {
            return trimmed[..cjkOpen].TrimEnd();
        }

        return trimmed;
    }

    private void PickDialogueChoice(EvaluatedChoice choice)
    {
        ChoiceSelectedForLog?.Invoke(StripTrailingCostParenthetical(choice.Definition.Text));
        _session.SelectDialogueChoice(choice.Index);
    }

    private void RenderTradeStage(CustomerVisit visit)
    {
        if (!string.Equals(_lastTradeVisitId, visit.VisitId, StringComparison.Ordinal))
        {
            _lastTradeVisitId = visit.VisitId;
            _tradeDetailExpanded = false;
        }

        var glyph = string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1];
        UpdateCharacterSprite(
            visit.PortraitKey,
            "neutral",
            visit.PortraitKey,
            glyph,
            isProtagonistSpeaking: false,
            animToken: $"trade|{visit.VisitId}");

        SetAvgBoxContent(
            speaker: visit.DisplayName,
            role: visit.RoleTitle,
            isProtagonist: false,
            text: ShopTheme.QuoteSpeech(visit.GetGreeting()),
            signature: $"trade_greet|{visit.VisitId}",
            allowsClickAdvance: false,
            ctcSymbol: "");

        var st = _session.State;

        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
        {
            var item = _session.Data.GetItem(visit.OfferItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(st, item.Id);
                bool counterOccupied = st.CounterItem is not null;
                bool canAfford = st.Cash >= item.BuyPrice;
                bool canBuy = canAfford && (!counterOccupied || CanStoreCounterInWarehouse());

                _warehouseGrid.SetRequestedHighlight(null, null);
                _counterSlot.Refresh(CounterMatchStatus.NotSellingVisit, isBuyingVisit: true);

                var detailToggle = AddTradeSlipHeader(_tradeContent, ShopIconKind.ArrowIn, "顾客出售", hasDetailToggle: true);
                AddCompactTradeItemRow(
                    _tradeContent,
                    item,
                    pricePrefix: "收购",
                    primaryPrice: $"¥{item.BuyPrice}",
                    primaryColor: canAfford ? ShopTheme.Ink : ShopTheme.DangerInk);
                var drawer = BuildTradeDetailDrawer(item, stock);
                _tradeContent.AddChild(drawer);
                WireTradeDetailToggle(detailToggle, drawer);

                var buyBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.ArrowIn,
                    counterOccupied
                        ? "收进仓库"
                        : !canAfford
                            ? "现金不足"
                            : $"收下 -¥{item.BuyPrice}",
                    "TradePrimaryButton",
                    stamp: true,
                    padH: 16,
                    padV: 8,
                    fontSize: 15,
                    minHeight: 42,
                    iconSize: 16f);
                buyBtn.Disabled = !canBuy;
                buyBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                buyBtn.Pressed += OnBuyFromCustomerPressed;
                _tradeActions.AddChild(buyBtn);

                var declineBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.Close,
                    "婉拒",
                    "TradeDeclineButton",
                    paper: true,
                    padH: 14,
                    padV: 8,
                    fontSize: 15,
                    minWidth: 108,
                    minHeight: 42,
                    iconSize: 14f);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                _tradeActions.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
        {
            var item = _session.Data.GetItem(visit.RequestItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(st, item.Id);
                var match = _session.CheckCounterForCurrentVisit();

                _warehouseGrid.SetRequestedHighlight(item.Id, null);
                _counterSlot.Refresh(match, isBuyingVisit: false);

                var detailToggle = AddTradeSlipHeader(_tradeContent, ShopIconKind.ArrowOut, "顾客求购", hasDetailToggle: true);
                AddCompactTradeItemRow(
                    _tradeContent,
                    item,
                    pricePrefix: "售价",
                    primaryPrice: $"¥{item.SellPrice}",
                    primaryColor: ShopTheme.PineInk);
                var drawer = BuildTradeDetailDrawer(item, stock);
                _tradeContent.AddChild(drawer);
                WireTradeDetailToggle(detailToggle, drawer);

                bool noStock = stock <= 0 && match == CounterMatchStatus.Empty;
                var sellBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.ArrowOut,
                    match == CounterMatchStatus.Matched ? $"出售 +¥{item.SellPrice}" : "出售",
                    "TradePrimaryButton",
                    stamp: match != CounterMatchStatus.Mismatched,
                    paper: match == CounterMatchStatus.Mismatched,
                    padH: 16,
                    padV: 8,
                    fontSize: 15,
                    minHeight: 42,
                    iconSize: 16f);
                sellBtn.Disabled = match == CounterMatchStatus.Empty;
                sellBtn.Visible = !noStock;
                sellBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                sellBtn.Pressed += OnSellCounterPressed;
                _tradeActions.AddChild(sellBtn);

                var declineBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.Close,
                    "告知缺货",
                    "TradeDeclineButton",
                    paper: true,
                    padH: 14,
                    padV: 8,
                    fontSize: 15,
                    minWidth: 118,
                    minHeight: 42,
                    iconSize: 14f);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                _tradeActions.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
        {
            var cat = visit.RequestCategory.Value;
            var sellable = _session.Economy.GetSellableItemsInCategory(st, _session.Data, cat);
            var match = _session.CheckCounterForCurrentVisit();
            var counterDef = st.CounterItem is not null ? _session.Data.GetItem(st.CounterItem.ItemId) : null;
            bool hasDetails = sellable.Count > 0 || counterDef is not null;

            _warehouseGrid.SetRequestedHighlight(null, cat);
            _counterSlot.Refresh(match, isBuyingVisit: false);

            var detailToggle = AddTradeSlipHeader(_tradeContent, ShopIconKind.ArrowOut, "定向求购", hasDetailToggle: hasDetails);

            var catRow = new HBoxContainer();
            catRow.AddThemeConstantOverride("separation", 10);
            _tradeContent.AddChild(catRow);

            var catInfo = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            catInfo.AddThemeConstantOverride("separation", 4);
            catRow.AddChild(catInfo);

            catInfo.AddChild(ShopTheme.MakeHeading(CategoryLabel(cat), 20, ShopTheme.Ink));
            catInfo.AddChild(ShopTheme.MakeLabel(
                sellable.Count > 0 ? $"可售 {sellable.Count} 类" : "暂无现货",
                14,
                sellable.Count > 0 ? ShopTheme.PineInk : ShopTheme.InkMuted));

            if (sellable.Count > 0)
            {
                var icons = new HBoxContainer
                {
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                icons.AddThemeConstantOverride("separation", 6);
                catRow.AddChild(icons);

                foreach (var sItem in sellable.Take(4))
                {
                    int qty = _session.Economy.GetItemCount(st, sItem.Id);
                    var icon = ShopTheme.MakeItemIconWidget(sItem.Id, sItem.Name, 44, sItem.IsMemorial, qty);
                    icon.TooltipText = $"{sItem.Name} · {sItem.GridWidth}×{sItem.GridHeight}\n售 ¥{sItem.SellPrice}";
                    icons.AddChild(icon);
                }
            }

            if (hasDetails)
            {
                var drawer = BuildCategoryDetailDrawer(st, sellable, counterDef);
                _tradeContent.AddChild(drawer);
                WireTradeDetailToggle(detailToggle, drawer);
            }

            var sellBtn = ShopIcons.CreateActionButton(
                ShopIconKind.ArrowOut,
                match == CounterMatchStatus.Matched && counterDef is not null
                    ? $"出售 +¥{counterDef.SellPrice}"
                    : "出售",
                "TradePrimaryButton",
                stamp: match != CounterMatchStatus.Mismatched,
                paper: match == CounterMatchStatus.Mismatched,
                padH: 16,
                padV: 8,
                fontSize: 15,
                minHeight: 42,
                iconSize: 16f);
            sellBtn.Disabled = match == CounterMatchStatus.Empty;
            sellBtn.Visible = sellable.Count > 0 || match != CounterMatchStatus.Empty;
            sellBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            sellBtn.Pressed += OnSellCounterPressed;
            _tradeActions.AddChild(sellBtn);

            var passBtn = ShopIcons.CreateActionButton(
                ShopIconKind.Close,
                "告知缺货",
                "TradeDeclineButton",
                paper: true,
                padH: 14,
                padV: 8,
                fontSize: 15,
                minWidth: 118,
                minHeight: 42,
                iconSize: 14f);
            passBtn.Pressed += () => _session.DeclineCurrentTrade();
            _tradeActions.AddChild(passBtn);
        }
    }

    private bool CanStoreCounterInWarehouse()
    {
        var counter = _session.State.CounterItem;
        if (counter is null) return true;
        if (_session.Economy.IsMemorialStorageItem(_session.Data.GetItem(counter.ItemId))) return false;
        return _session.Economy.TryFindFreeSlot(_session.State, counter.Width, counter.Height, out _, out _);
    }

    private void OnBuyFromCustomerPressed()
    {
        if (_session.State.CounterItem is not null)
        {
            var stored = _session.TryStoreCounterItemInWarehouse();
            if (!stored.Success)
            {
                _counterSlot.PlayRejectShake("仓库已满");
                return;
            }
        }

        int before = _session.State.Cash;
        var res = _session.BuyFromCurrentCustomer();
        if (!res.Success && res.ErrorCode == ActionErrorCode.CounterOccupied)
        {
            _counterSlot.PlayRejectShake("柜台已满");
            return;
        }
        if (res.Success) PlayTradeFx("已收", _session.State.Cash - before);
    }

    private void OnSellCounterPressed()
    {
        int before = _session.State.Cash;
        var res = _session.SellCounterItem();
        if (!res.Success)
        {
            var tag = res.ErrorCode switch
            {
                ActionErrorCode.CounterItemMismatch => "物品不符",
                ActionErrorCode.CounterEmpty => "柜台为空",
                _ => null
            };
            _counterSlot.PlayRejectShake(tag);
            return;
        }
        PlayTradeFx("售出", _session.State.Cash - before);
    }

    private void ClearTradeFx()
    {
        _stampTween?.Kill();
        _stampTween = null;
        if (_stampFx is not null && IsInstanceValid(_stampFx))
        {
            _stampFx.GetParent()?.RemoveChild(_stampFx);
            _stampFx.QueueFree();
        }
        _stampFx = null;

        _flyTween?.Kill();
        _flyTween = null;
        if (_flyLabel is not null && IsInstanceValid(_flyLabel))
        {
            _flyLabel.GetParent()?.RemoveChild(_flyLabel);
            _flyLabel.QueueFree();
        }
        _flyLabel = null;
    }

    /// <summary>
    /// The transaction beat: a cinnabar seal slams onto the trade slip, the delta flies to the cash readout,
    /// and the cash figure rolls instead of snapping. This is the only "juice" in the core loop, so it carries
    /// both the ledger fantasy and the number feedback.
    /// </summary>
    private void PlayTradeFx(string stampText, int delta)
    {
        Sfx.Play("stamp");
        Sfx.Play("coin", -4f);

        ClearTradeFx();
        if (_activeOverlay != OverlayMode.None || _session.State.Phase != GamePhase.CustomerServe)
        {
            if (delta != 0) RollCash(_session.State.Cash - delta, _session.State.Cash);
            return;
        }

        var tray = _tradeTray.Visible ? _tradeTray.GetGlobalRect() : new Rect2(776f, 52f, 484f, 200f);
        var center = tray.GetCenter() + new Vector2(0f, 34f);
        var holder = new Control
        {
            Name = "TradeStampFx",
            Size = new Vector2(196f, 76f),
            Position = center - new Vector2(98f, 38f),
            PivotOffset = new Vector2(98f, 38f),
            Rotation = -0.12f,
            Scale = Vector2.One * 1.75f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 0
        };
        _uiRoot.AddChild(holder);
        int trayIdx = _tradeTray.GetIndex();
        if (trayIdx >= 0)
        {
            _uiRoot.MoveChild(holder, Math.Min(trayIdx + 1, _uiRoot.GetChildCount() - 1));
        }
        _stampFx = holder;

        var seal = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        seal.AddThemeStyleboxOverride("panel", ShopTheme.MakeBox(new Color(0f, 0f, 0f, 0f), ShopTheme.StampRed, ShopTheme.RadiusSmall, 14, 4, 3));
        holder.AddChild(seal);
        var sealText = ShopTheme.MakeHeading(stampText, 30, ShopTheme.StampRed);
        sealText.HorizontalAlignment = HorizontalAlignment.Center;
        sealText.MouseFilter = MouseFilterEnum.Ignore;
        seal.AddChild(sealText);

        var stampTween = CreateTween();
        _stampTween = stampTween;
        stampTween.TweenProperty(holder, "scale", Vector2.One, 0.13f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        stampTween.Parallel().TweenProperty(holder, "modulate:a", 1f, 0.09f);
        stampTween.TweenInterval(0.5f);
        stampTween.TweenProperty(holder, "modulate:a", 0f, 0.3f);
        stampTween.TweenCallback(Callable.From(() =>
        {
            if (ReferenceEquals(_stampFx, holder)) _stampFx = null;
            if (ReferenceEquals(_stampTween, stampTween)) _stampTween = null;
            if (IsInstanceValid(holder)) holder.QueueFree();
        }));

        if (delta != 0)
        {
            var fly = ShopTheme.MakeHeading(
                ShopTheme.FormatSignedMoney(delta),
                20,
                delta > 0 ? ShopTheme.PineInk : ShopTheme.DangerInk);
            fly.Name = "TradeDeltaFly";
            // The delta leaves from the bottom-right of the slip, clear of the seal.
            fly.Position = tray.Position + new Vector2(tray.Size.X - 120f, tray.Size.Y - 56f);
            fly.ZIndex = 0;
            fly.MouseFilter = MouseFilterEnum.Ignore;
            _uiRoot.AddChild(fly);
            int stampIdx = holder.GetIndex();
            if (stampIdx >= 0)
            {
                _uiRoot.MoveChild(fly, Math.Min(stampIdx + 1, _uiRoot.GetChildCount() - 1));
            }
            _flyLabel = fly;

            var cashCenter = _cashLabel.GetGlobalRect().GetCenter() + new Vector2(0f, 8f);
            var flyTween = CreateTween();
            _flyTween = flyTween;
            flyTween.TweenProperty(fly, "position", cashCenter, 0.55f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            flyTween.Parallel().TweenProperty(fly, "modulate:a", 0f, 0.55f).SetDelay(0.18f);
            flyTween.TweenCallback(Callable.From(() =>
            {
                if (ReferenceEquals(_flyLabel, fly)) _flyLabel = null;
                if (ReferenceEquals(_flyTween, flyTween)) _flyTween = null;
                if (IsInstanceValid(fly)) fly.QueueFree();
            }));

            RollCash(_session.State.Cash - delta, _session.State.Cash);
        }
    }

    private void RollCash(int from, int to)
    {
        _cashTween?.Kill();
        _cashTween = CreateTween();
        _cashTween.TweenMethod(
            Callable.From<float>(t => _cashLabel.Text = ShopTheme.FormatMoney((int)Mathf.Round(from + (to - from) * t))),
            0f, 1f, 0.45f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private ShopIcons.IconActionButton? AddTradeSlipHeader(
        VBoxContainer parent,
        ShopIconKind headerIcon,
        string slipTitle,
        bool hasDetailToggle)
    {
        var top = new HBoxContainer();
        top.AddChild(ShopIcons.IconMetricChip(
            headerIcon,
            slipTitle,
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true).Row);
        top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        ShopIcons.IconActionButton? toggleBtn = null;
        if (hasDetailToggle)
        {
            toggleBtn = ShopIcons.CreateActionButton(
                _tradeDetailExpanded ? ShopIconKind.ChevronUp : ShopIconKind.Info,
                "明细",
                "TradeDetailToggle",
                paper: true,
                padH: 10,
                padV: 4,
                fontSize: 13,
                minWidth: 68,
                minHeight: 32,
                iconSize: 13f,
                tooltip: _tradeDetailExpanded ? "收起明细" : "展开明细");
            top.AddChild(toggleBtn);
        }

        parent.AddChild(top);
        parent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        return toggleBtn;
    }

    private static void AddCompactTradeItemRow(
        VBoxContainer parent,
        ItemDef item,
        string pricePrefix,
        string primaryPrice,
        Color primaryColor)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        parent.AddChild(row);

        var icon = ShopTheme.MakeItemIconWidget(item.Id, item.Name, 74, item.IsMemorial);
        icon.TooltipText = item.Description;
        row.AddChild(icon);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        info.AddThemeConstantOverride("separation", 4);
        row.AddChild(info);

        info.AddChild(ShopTheme.MakeHeading(item.Name, 20, ShopTheme.Ink));

        var priceRow = new HBoxContainer();
        priceRow.AddThemeConstantOverride("separation", 8);
        var prefixLbl = ShopTheme.MakeLabel(pricePrefix, 14, ShopTheme.InkSecondary);
        prefixLbl.VerticalAlignment = VerticalAlignment.Bottom;
        priceRow.AddChild(prefixLbl);
        priceRow.AddChild(ShopTheme.MakeHeading(primaryPrice, 24, primaryColor));
        info.AddChild(priceRow);
    }

    private PanelContainer BuildTradeDetailDrawer(ItemDef item, int stock)
    {
        int margin = item.SellPrice - item.BuyPrice;
        var drawer = new PanelContainer
        {
            Name = "TradeDetailDrawer",
            Visible = _tradeDetailExpanded,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        drawer.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperSubtle, ShopTheme.PaperRule, 12, 8, 8, 12, 1, ShopTheme.RadiusSmall));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        drawer.AddChild(col);

        var priceRow = new HBoxContainer();
        priceRow.AddThemeConstantOverride("separation", 12);
        col.AddChild(priceRow);
        priceRow.AddChild(ShopTheme.MakeLabel($"进价 ¥{item.BuyPrice}", ShopTheme.TextXs, ShopTheme.InkSecondary));
        priceRow.AddChild(ShopTheme.MakeLabel($"售价 ¥{item.SellPrice}", ShopTheme.TextXs, ShopTheme.InkSecondary));
        priceRow.AddChild(ShopTheme.MakeLabel(
            $"单件利润 {ShopTheme.FormatSignedMoney(margin)}",
            ShopTheme.TextXs,
            margin > 0 ? ShopTheme.PineInk : (margin < 0 ? ShopTheme.DangerInk : ShopTheme.InkSecondary)));

        col.AddChild(ShopTheme.MakeLabel(
            $"当前库存 {stock} 件 · {CategoryLabel(item.Category)} · {item.GridWidth}×{item.GridHeight}",
            ShopTheme.TextXs,
            ShopTheme.InkSecondary));

        if (!string.IsNullOrWhiteSpace(item.Description))
        {
            var desc = ShopTheme.MakeLabel(item.Description, ShopTheme.TextXs, ShopTheme.InkSecondary);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            desc.AddThemeConstantOverride("line_spacing", 3);
            col.AddChild(desc);
        }

        return drawer;
    }

    private PanelContainer BuildCategoryDetailDrawer(GameState st, List<ItemDef> sellable, ItemDef? counterDef)
    {
        var drawer = new PanelContainer
        {
            Name = "TradeDetailDrawer",
            Visible = _tradeDetailExpanded,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        drawer.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperSubtle, ShopTheme.PaperRule, 12, 8, 8, 12, 1, ShopTheme.RadiusSmall));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        drawer.AddChild(col);

        if (counterDef is not null)
        {
            int cMargin = counterDef.SellPrice - counterDef.BuyPrice;
            int cStock = _session.Economy.GetItemCount(st, counterDef.Id);
            col.AddChild(ShopTheme.MakeLabel(
                $"柜台 {counterDef.Name} · 进 ¥{counterDef.BuyPrice} · 售 ¥{counterDef.SellPrice} · 利 {ShopTheme.FormatSignedMoney(cMargin)} · 库存 {cStock} · {counterDef.GridWidth}×{counterDef.GridHeight}",
                ShopTheme.TextXs,
                ShopTheme.Ink));
        }

        foreach (var sItem in sellable)
        {
            int qty = _session.Economy.GetItemCount(st, sItem.Id);
            int margin = sItem.SellPrice - sItem.BuyPrice;
            col.AddChild(ShopTheme.MakeLabel(
                $"{sItem.Name} · 进 ¥{sItem.BuyPrice} · 售 ¥{sItem.SellPrice} · 利 {ShopTheme.FormatSignedMoney(margin)} · 库存 {qty} · {sItem.GridWidth}×{sItem.GridHeight}",
                ShopTheme.TextXs,
                ShopTheme.InkSecondary));
        }

        return drawer;
    }

    private void WireTradeDetailToggle(ShopIcons.IconActionButton? toggleBtn, PanelContainer drawer)
    {
        if (toggleBtn is null) return;
        toggleBtn.Pressed += () =>
        {
            _tradeDetailExpanded = !_tradeDetailExpanded;
            drawer.Visible = _tradeDetailExpanded;
            toggleBtn.IconKind = _tradeDetailExpanded ? ShopIconKind.ChevronUp : ShopIconKind.Info;
            toggleBtn.TooltipText = _tradeDetailExpanded ? "收起明细" : "展开明细";
            _tradeTray.ResetSize();
        };
    }

    private void SetAvgBoxContent(
        string speaker,
        string role,
        bool isProtagonist,
        string text,
        string signature,
        bool allowsClickAdvance,
        string ctcSymbol,
        bool isNarration = false)
    {
        _namePlatePanel.Visible = !string.IsNullOrWhiteSpace(speaker);
        _speakerNameLabel.Text = speaker;
        _speakerNameLabel.AddThemeColorOverride("font_color", isProtagonist ? ShopTheme.NameplateGold : ShopTheme.NameplateText);
        _speakerRoleLabel.Text = role;
        _speakerRoleLabel.Visible = !string.IsNullOrWhiteSpace(role);
        _namePlatePanel.ResetSize();
        _dialogueLabel.AddThemeColorOverride("font_color", isNarration ? ShopTheme.InkSecondary : ShopTheme.StageInk);
        // Narration is "printed" voice; speech is spoken. Serif vs sans carries the distinction without colour.
        _dialogueLabel.AddThemeFontOverride("font", isNarration ? ShopTheme.FontSerif : ShopTheme.DialogueFontRegular);

        _lineAllowsClickAdvance = allowsClickAdvance;
        _ctcLabel.Text = ctcSymbol;
        _currentFullText = text;
        _dialogueLabel.Text = text;

        if (!string.Equals(_lastTextSignature, signature, StringComparison.Ordinal))
        {
            _lastTextSignature = signature;
            _autoWaitTimer = 0f;

            if (InstantTextMode || _settingsInstantText || !IsInsideTree())
            {
                FinishTypingCurrentLine();
            }
            else
            {
                _isTyping = true;
                _visibleCharsFloat = 0f;
                _dialogueLabel.VisibleCharacters = 0;
                _ctcLabel.Visible = false;
            }
        }
        else if (!_isTyping)
        {
            FinishTypingCurrentLine();
        }
    }

    private void FinishTypingCurrentLine()
    {
        _isTyping = false;
        _visibleCharsFloat = _currentFullText.Length;
        _dialogueLabel.VisibleCharacters = -1;
        _ctcLabel.Visible = _lineAllowsClickAdvance && !string.IsNullOrWhiteSpace(_ctcLabel.Text);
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
