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
    public int RenderedChoiceCount => _choiceList?.GetChildCount() ?? 0;
    public void SetSkipForTest(bool enabled) => SetSkipMode(enabled);
    public void ResetPlaybackModes() => DisableAutoSkip();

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
    private Label _progressLabel = null!;
    private Label _cashLabel = null!;
    private Label _utilityLabel = null!;
    private Button _invBtn = null!;
    private Button _commBtn = null!;
    private ColorRect _commDot = null!;
    private Button _paperBtn = null!;
    private Button _ledgerBtn = null!;

    // Shrink-wrapped quiet toast
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private Tween? _toastTween;

    // Left Shelf Rail (visible during Counter Trade visits)
    private PanelContainer _wallRack = null!;
    private Label _rackStockCountLabel = null!;
    private ScrollContainer _rackScroll = null!;
    private GridContainer _rackStockGrid = null!;
    private VBoxContainer _rackCommBox = null!;
    private VBoxContainer _rackMemorialSection = null!;
    private HFlowContainer _rackMemorialFlow = null!;

    // Morning counter
    private MorningCounterView _morningDesk = null!;
    private Button? _morningSaveBtn;
    private Label _morningArrivals = null!;

    // Single-Surface Counter Appraisal & Trade Slip (《深空当铺》)
    private PanelContainer _tradeTray = null!;
    private VBoxContainer _tradeContent = null!;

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

    // AVG Quick Buttons & Playback State
    private Button _autoBtn = null!;
    private Button _skipBtn = null!;
    private Button _saveQuickBtn = null!;
    private bool _autoMode;
    private bool _skipMode;
    private float _saveFlashTimer;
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

        _lightingVeil = new ColorRect
        {
            Color = ShopTheme.ClearVeil,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_lightingVeil);
        ShopTheme.FillParent(_lightingVeil);

        // Layer 1: Standing Character Stage (Tachi-e tucked seamlessly behind AVG textbox)
        BuildCharacterStage();

        // Layer 2: Diegetic HUD + Countertop Sheets + AVG Layer
        _uiRoot = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_uiRoot);
        ShopTheme.FillParent(_uiRoot);

        BuildTopHud();
        BuildFloatingToast();
        BuildLeftWallRack();
        BuildMorningDesk();
        BuildCounterTradeTray();
        BuildFloatingChoices();
        BuildAvgDialogueLayer();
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
            OffsetBottom = 42
        };
        hudBar.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakeBottomBorderBox(ShopTheme.StageBarBg, ShopTheme.StageRule, 20, 6, 1));
        _uiRoot.AddChild(hudBar);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudBar.AddChild(hbox);

        _dayLabel = ShopTheme.MakeHeading("第 1 / 20 日", 15, ShopTheme.StageInk);
        _dayLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_dayLabel);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        _progressLabel = ShopTheme.MakeLabel("晨间备货", 14, ShopTheme.StageInkMuted);
        _progressLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_progressLabel);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        _cashLabel = ShopTheme.MakeHeading("¥150", 18, ShopTheme.StageInkBrass);
        _cashLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_cashLabel);

        _utilityLabel = ShopTheme.MakeLabel("水电 -¥25", 13, ShopTheme.StageInkMuted);
        _utilityLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_utilityLabel);

        hbox.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(tools);

        _invBtn = new Button { Text = "货架 0", CustomMinimumSize = new Vector2(84, 28), FocusMode = FocusModeEnum.None };
        ShopTheme.StyleStageButton(_invBtn, hasNotice: true, padH: 10, padV: 3, fontSize: 13);
        _invBtn.Pressed += () => OpenInventoryRequested?.Invoke();
        tools.AddChild(_invBtn);

        _commBtn = new Button { Name = "Commissions", Text = "委托", CustomMinimumSize = new Vector2(88, 28), FocusMode = FocusModeEnum.None };
        ShopTheme.StyleStageButton(_commBtn, padH: 10, padV: 3, fontSize: 13);
        _commBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
        tools.AddChild(_commBtn);

        // Tiny flat signal dot (6x6, no halo, no pulse) shown only when a commission is ready to dispatch
        _commDot = new ColorRect
        {
            Color = ShopTheme.StampRed,
            CustomMinimumSize = new Vector2(6, 6),
            Size = new Vector2(6, 6),
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -10,
            OffsetRight = -4,
            OffsetTop = 4,
            OffsetBottom = 10,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _commBtn.AddChild(_commDot);

        _paperBtn = new Button { Text = "报箱", CustomMinimumSize = new Vector2(84, 28), FocusMode = FocusModeEnum.None };
        ShopTheme.StyleStageButton(_paperBtn, padH: 10, padV: 3, fontSize: 13);
        _paperBtn.Pressed += () => OpenPaperMailRequested?.Invoke();
        tools.AddChild(_paperBtn);

        _ledgerBtn = new Button { Text = "账本", CustomMinimumSize = new Vector2(68, 28), FocusMode = FocusModeEnum.None };
        ShopTheme.StyleStageButton(_ledgerBtn, padH: 10, padV: 3, fontSize: 13);
        _ledgerBtn.Pressed += () => OpenLedgerRequested?.Invoke();
        tools.AddChild(_ledgerBtn);

        tools.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        var settingsBtn = new Button
        {
            Name = "SettingsButton",
            Text = "设置",
            CustomMinimumSize = new Vector2(58, 28),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(settingsBtn, padH: 10, padV: 3, fontSize: 13);
        settingsBtn.Pressed += () =>
        {
            DisableAutoSkip();
            OpenSettingsRequested?.Invoke();
        };
        tools.AddChild(settingsBtn);
    }

    private void BuildFloatingToast()
    {
        var toastAnchor = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = -20,
            OffsetTop = 50,
            OffsetBottom = 94,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _uiRoot.AddChild(toastAnchor);

        _toastPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _toastPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 6, 6, 12, 1, ShopTheme.RadiusSmall));
        toastAnchor.AddChild(_toastPanel);

        _toastLabel = ShopTheme.MakeLabel("", 13, ShopTheme.StageInk);
        _toastLabel.MouseFilter = MouseFilterEnum.Ignore;
        _toastPanel.AddChild(_toastLabel);
    }

    private void BuildLeftWallRack()
    {
        _wallRack = new PanelContainer
        {
            Position = new Vector2(20, 54),
            CustomMinimumSize = new Vector2(222, 0),
            Size = new Vector2(222, 0),
            Visible = false
        };
        _wallRack.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 10, 10, 10, 1, ShopTheme.RadiusPanel));
        _uiRoot.AddChild(_wallRack);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        _wallRack.AddChild(vbox);

        var stockHeader = new HBoxContainer();
        vbox.AddChild(stockHeader);

        var stockTitle = ShopTheme.MakeHeading("货架", 13, ShopTheme.StageInk);
        stockTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stockHeader.AddChild(stockTitle);

        _rackStockCountLabel = ShopTheme.MakeLabel("0 件", 12, ShopTheme.StageInkMuted);
        stockHeader.AddChild(_rackStockCountLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _rackScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(_rackScroll);

        var scrollPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scrollPad.AddThemeConstantOverride("margin_right", 8);
        scrollPad.AddThemeConstantOverride("margin_bottom", 2);
        _rackScroll.AddChild(scrollPad);

        var scrollBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scrollBody.AddThemeConstantOverride("separation", 8);
        scrollPad.AddChild(scrollBody);

        _rackStockGrid = new GridContainer
        {
            Columns = 4,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rackStockGrid.AddThemeConstantOverride("h_separation", 5);
        _rackStockGrid.AddThemeConstantOverride("v_separation", 5);
        scrollBody.AddChild(_rackStockGrid);

        _rackCommBox = new VBoxContainer { Visible = false };
        _rackCommBox.AddThemeConstantOverride("separation", 4);
        scrollBody.AddChild(_rackCommBox);

        // Pinned outside _rackScroll so permanent memorial keepsakes are never clipped mid-icon
        _rackMemorialSection = new VBoxContainer { Visible = false };
        _rackMemorialSection.AddThemeConstantOverride("separation", 5);
        vbox.AddChild(_rackMemorialSection);

        _rackMemorialSection.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _rackMemorialSection.AddChild(ShopTheme.MakeLabel("店墙留念", 12, ShopTheme.StageInkMuted));

        _rackMemorialFlow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rackMemorialFlow.AddThemeConstantOverride("h_separation", 5);
        _rackMemorialFlow.AddThemeConstantOverride("v_separation", 5);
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
            OffsetLeft = -278,
            OffsetRight = -24,
            OffsetTop = -66,
            OffsetBottom = -24,
            Alignment = BoxContainer.AlignmentMode.End
        };
        actions.AddThemeConstantOverride("separation", 10);
        _morningDesk.AddChild(actions);

        _morningSaveBtn = new Button { Text = "存档", CustomMinimumSize = new Vector2(72, 42) };
        ShopTheme.StyleStageButton(_morningSaveBtn, hasNotice: true, fontSize: 14);
        _morningSaveBtn.Pressed += () =>
        {
            SaveRequested?.Invoke();
            _morningSaveBtn.Text = "已存档";
            ShopTheme.StyleStageButton(_morningSaveBtn, active: true, fontSize: 14);
            _saveFlashTimer = 1.2f;
        };
        actions.AddChild(_morningSaveBtn);

        var openShopBtn = new Button { Text = "开门迎客", CustomMinimumSize = new Vector2(152, 42) };
        ShopTheme.StyleStampButton(openShopBtn, 18, 6, 16);
        openShopBtn.Pressed += () => _session.OpenShopForToday();
        actions.AddChild(openShopBtn);

        _morningArrivals = ShopTheme.MakeHeading("", 14, ShopTheme.StageInk);
        _morningArrivals.AnchorTop = 1f;
        _morningArrivals.AnchorBottom = 1f;
        _morningArrivals.OffsetLeft = 24;
        _morningArrivals.OffsetTop = -52;
        _morningArrivals.OffsetBottom = -24;
        _morningArrivals.AddThemeColorOverride("font_shadow_color", ShopTheme.StageBg);
        _morningArrivals.AddThemeConstantOverride("shadow_offset_y", 1);
        _morningDesk.AddChild(_morningArrivals);
    }

    private void BuildCounterTradeTray()
    {
        _tradeTray = new PanelContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -616,
            OffsetRight = -24,
            OffsetTop = 96,
            CustomMinimumSize = new Vector2(592, 0),
            Visible = false
        };
        _tradeTray.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 22, 18, 18, 22, 1, ShopTheme.RadiusPanel, withShadow: true));
        _uiRoot.AddChild(_tradeTray);

        _tradeContent = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tradeContent.AddThemeConstantOverride("separation", 12);
        _tradeTray.AddChild(_tradeContent);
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

        _dialogueLabel = ShopTheme.MakeLabel("", _dialogueFontSizePx, ShopTheme.StageInk);
        _dialogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogueLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogueLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dialogueLabel.MouseFilter = MouseFilterEnum.Ignore;
        _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        bodyBox.AddChild(_dialogueLabel);

        var bottomIndicatorRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bottomIndicatorRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        _ctcLabel = ShopTheme.MakeLabel("▼", 14, ShopTheme.StageInkBrass);
        _ctcLabel.MouseFilter = MouseFilterEnum.Ignore;
        bottomIndicatorRow.AddChild(_ctcLabel);
        bodyBox.AddChild(bottomIndicatorRow);

        // Clean architectural Nameplate straddling top-left edge (《千恋万花》 style)
        _namePlatePanel = new PanelContainer
        {
            Position = new Vector2(24, 0),
            CustomMinimumSize = new Vector2(156, 34),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _namePlatePanel.AddThemeStyleboxOverride("panel", ShopTheme.MakeAvgNameplateStyle());
        _avgLayer.AddChild(_namePlatePanel);

        var npRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        npRow.AddThemeConstantOverride("separation", 10);
        _namePlatePanel.AddChild(npRow);

        _speakerNameLabel = ShopTheme.MakeHeading("老陈", 18, ShopTheme.StageInk);
        _speakerNameLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerNameLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerNameLabel);

        _speakerRoleLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _speakerRoleLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerRoleLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerRoleLabel);

        // AVG Quick Utility Strip docked along top-right rim of AVG window
        var quickRow = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -360,
            OffsetRight = -8,
            OffsetTop = 2,
            OffsetBottom = 28,
            GrowHorizontal = GrowDirection.Begin,
            Alignment = BoxContainer.AlignmentMode.End
        };
        quickRow.AddThemeConstantOverride("separation", 6);
        _avgLayer.AddChild(quickRow);

        var logBtn = MakeQuickBtn("记录");
        logBtn.Pressed += () =>
        {
            DisableAutoSkip();
            OpenBacklogRequested?.Invoke();
        };
        quickRow.AddChild(logBtn);

        _autoBtn = MakeQuickBtn("自动");
        _autoBtn.Pressed += ToggleAutoMode;
        quickRow.AddChild(_autoBtn);

        _skipBtn = MakeQuickBtn("快进");
        _skipBtn.Pressed += ToggleSkipMode;
        quickRow.AddChild(_skipBtn);

        var hideBtn = MakeQuickBtn("隐藏");
        hideBtn.Pressed += () => SetUiHidden(true);
        quickRow.AddChild(hideBtn);

        _saveQuickBtn = MakeQuickBtn("存档");
        _saveQuickBtn.Pressed += () =>
        {
            SaveRequested?.Invoke();
            _saveQuickBtn.Text = "已存档";
            ShopTheme.StyleStageButton(_saveQuickBtn, active: true, padH: 10, padV: 3, fontSize: 12);
            _saveFlashTimer = 1.2f;
        };
        quickRow.AddChild(_saveQuickBtn);

        StartCtcPulse();
    }

    private static Button MakeQuickBtn(string text)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(54, 25),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(btn, active: false, padH: 10, padV: 3, fontSize: 12);
        return btn;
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

        if (_saveFlashTimer > 0f)
        {
            _saveFlashTimer -= dt;
            if (_saveFlashTimer <= 0f)
            {
                if (IsInstanceValid(_saveQuickBtn))
                {
                    _saveQuickBtn.Text = "存档";
                    ShopTheme.StyleStageButton(_saveQuickBtn, active: false, padH: 10, padV: 3, fontSize: 12);
                }
                if (_morningSaveBtn is not null && IsInstanceValid(_morningSaveBtn))
                {
                    _morningSaveBtn.Text = "存档";
                    ShopTheme.StyleStageButton(_morningSaveBtn, hasNotice: true, fontSize: 14);
                }
            }
        }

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
            @event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                SetUiHidden(true);
                GetViewport().SetInputAsHandled();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp &&
                     _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue)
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

    private void OnAvgWindowGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                HandleDialogueClickOrAdvance();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                DisableAutoSkip();
                OpenBacklogRequested?.Invoke();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.Right)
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

        if (_session.State.Phase == GamePhase.CustomerServe &&
            _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue &&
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
            ShopTheme.StyleStageButton(_autoBtn, active: enabled, padH: 10, padV: 3, fontSize: 12);
        }
    }

    private void SetSkipMode(bool enabled)
    {
        _skipMode = enabled;
        _skipStepTimer = 0f;
        if (_skipBtn is not null)
        {
            ShopTheme.StyleStageButton(_skipBtn, active: enabled, padH: 10, padV: 3, fontSize: 12);
        }
    }

    private void SetUiHidden(bool hidden)
    {
        _isUiHidden = hidden;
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

        SetUiHidden(false);
        RefreshTopHud(st);
        RefreshWallRack(st);

        ClearContainer(_tradeContent);
        ClearContainer(_choiceList);

        bool isShopPurchase = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is { Kind: VisitKind.TradeSellToShop, OfferItemId: not null };
        float tradeWidth = isShopPurchase ? 500 : 592;
        _tradeTray.CustomMinimumSize = new Vector2(tradeWidth, 0);
        _tradeTray.OffsetLeft = -24 - tradeWidth;
        _tradeTray.Size = new Vector2(tradeWidth, 0);
        _avgLayer.OffsetTop = isShopPurchase ? -124 : -236;

        if (st.Phase == GamePhase.MorningBriefing)
        {
            DisableAutoSkip();
            _lightingVeil.Color = ShopTheme.MorningVeil;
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
            _morningArrivals.Visible = arrivals.Count > 0;
            _morningArrivals.Text = "今晨到货  " + string.Join("、", arrivals);
        }
        else if (st.Phase == GamePhase.CustomerServe && st.CurrentVisit is not null)
        {
            _lightingVeil.Color = ShopTheme.ClearVeil;
            _morningDesk.Visible = false;
            _characterStage.Visible = true;
            _avgLayer.Visible = true;

            var v = st.CurrentVisit;
            bool isStory = v.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is not null;
            bool hasChoices = isStory && _session.ActiveDialogue is { Choices.Count: > 0 };
            string nextPortraitKey = isStory && !string.IsNullOrWhiteSpace(_session.ActiveDialogue!.CurrentNode.PortraitKey)
                ? _session.ActiveDialogue.CurrentNode.PortraitKey
                : v.PortraitKey;
            bool switchingCharacter = !string.Equals(_lastPortraitKey, nextPortraitKey, StringComparison.Ordinal);

            // Linear AVG lines center the character; branching choices step character to left stage so choices never obscure faces
            _wallRack.Visible = !isStory;
            _autoBtn.Visible = isStory;
            _skipBtn.Visible = isStory;
            float targetX = !isStory ? 244f : (hasChoices ? 136f : 415f);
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
            }
        }
        else
        {
            _toastTween?.Kill();
            if (_toastPanel is not null) _toastPanel.Visible = false;
            _lightingVeil.Color = ShopTheme.DuskVeil;
            _characterStage.Visible = false;
            _wallRack.Visible = false;
            _morningDesk.Visible = false;
            _tradeTray.Visible = false;
            _choiceOverlay.Visible = false;
            _avgLayer.Visible = false;
        }
    }

    private void RefreshTopHud(GameState st)
    {
        int util = _session.Data.Config.DailyUtilityCost;
        _dayLabel.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 日";
        _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
        _cashLabel.AddThemeColorOverride("font_color", st.Cash < util ? new Color("E06B58") : ShopTheme.StageInkBrass);
        _utilityLabel.Text = $"水电 -¥{util}";

        if (st.Phase == GamePhase.MorningBriefing)
        {
            _progressLabel.Text = $"晨间备货 · 定额 {_session.Data.Config.GetQuotaForDay(st.Day)} 客";
        }
        else if (st.Phase == GamePhase.CustomerServe && st.TodayQueue.Count > 0)
        {
            int cur = Math.Min(st.CurrentCustomerIndex + 1, st.TodayQueue.Count);
            _progressLabel.Text = $"接待 {cur} / {st.TodayQueue.Count}";
        }
        else
        {
            _progressLabel.Text = "打烊结算";
        }

        int stockTotal = st.Inventory.Values.Sum();
        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        bool canCraftAny = _session.Commissions
            .GetAvailableRecipes(st, _session.Data)
            .Any(r => _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);

        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        int unreadPaper = st.Story.ReadPaperDays.Contains(st.Day) ? 0 : 1;
        int unreadMails = mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                           (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));
        int unreadTotal = unreadPaper + unreadMails;

        _invBtn.Text = $"货架 {stockTotal}";
        _commBtn.Text = activeComm > 0 ? $"委托 {activeComm}" : "委托";
        _commDot.Visible = canCraftAny;
        ShopTheme.StyleStageButton(_commBtn, hasNotice: canCraftAny || activeComm > 0, padH: 10, padV: 3, fontSize: 13);

        _paperBtn.Text = unreadTotal > 0 ? $"报箱 {unreadTotal}" : "报箱";
        _paperBtn.Visible = st.Phase != GamePhase.MorningBriefing;
        ShopTheme.StyleStageButton(_paperBtn, hasNotice: unreadTotal > 0, padH: 10, padV: 3, fontSize: 13);
        if (st.Phase == GamePhase.MorningBriefing)
        {
            _morningDesk.Refresh(unreadPaper > 0, mails.Count, unreadMails);
        }
    }

    private void RefreshWallRack(GameState st)
    {
        ClearContainer(_rackStockGrid);
        ClearContainer(_rackCommBox);
        ClearContainer(_rackMemorialFlow);

        int totalStock = st.Inventory.Values.Sum();
        _rackStockCountLabel.Text = $"{totalStock} 件";

        int distinctItems = 0;
        foreach (var (itemId, qty) in st.Inventory.OrderBy(k => k.Key))
        {
            var def = _session.Data.GetItem(itemId);
            if (def is null) continue;
            distinctItems++;

            var iconWidget = ShopTheme.MakeItemIconWidget(def.Id, def.Name, 38, def.IsMemorial, qty, onDarkSurface: true);
            iconWidget.TooltipText = $"{def.Name} ×{qty}\n进 ¥{def.BuyPrice}  ·  售 ¥{def.SellPrice}";
            iconWidget.MouseDefaultCursorShape = CursorShape.PointingHand;
            iconWidget.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    OpenInventoryRequested?.Invoke();
                }
            };
            _rackStockGrid.AddChild(iconWidget);
        }

        var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();
        _rackCommBox.Visible = active.Count > 0;
        if (active.Count > 0)
        {
            _rackCommBox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
            _rackCommBox.AddChild(ShopTheme.MakeLabel("在途委托", 12, ShopTheme.StageInkMuted));

            foreach (var comm in active)
            {
                var recipe = _session.Data.GetCommission(comm.RecipeId);
                var outItem = recipe is not null ? _session.Data.GetItem(recipe.OutputItemId) : null;
                int rem = Math.Max(0, comm.DueDay - st.Day);

                var rowBtn = new Button
                {
                    Text = $"{outItem?.Name ?? recipe?.Title ?? comm.RecipeId} · 剩{rem}日",
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 26),
                    ClipText = true,
                    TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                    FocusMode = FocusModeEnum.None
                };
                ShopTheme.StyleStageButton(rowBtn, active: false, hasNotice: true, padH: 8, padV: 2, fontSize: 12);
                rowBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
                _rackCommBox.AddChild(rowBtn);
            }
        }

        _rackMemorialSection.Visible = st.MemorialIds.Count > 0;
        foreach (var mid in st.MemorialIds)
        {
            var def = _session.Data.GetItem(mid);
            var name = def?.Name ?? mid;
            var icon = ShopTheme.MakeItemIconWidget(mid, name, 34, isMemorial: true, onDarkSurface: true);
            icon.TooltipText = def is not null ? $"{def.Name}\n{def.Description}" : name;
            _rackMemorialFlow.AddChild(icon);
        }

        // Cap _wallRack bottom strictly at Y <= 468 (above _namePlatePanel at Y = 484) while pinning memorials unclipped
        int stockRows = (distinctItems + 3) / 4;
        int estHeight = stockRows > 0 ? stockRows * 42 + (stockRows - 1) * 5 + 2 : 0;
        if (active.Count > 0)
        {
            estHeight += 8 + 26 + active.Count * 30;
        }
        int maxScrollHeight = st.MemorialIds.Count > 0 ? 276 : 352;
        _rackScroll.CustomMinimumSize = new Vector2(0, Math.Clamp(estHeight, 0, maxScrollHeight));
        _wallRack.Size = new Vector2(222, 0);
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
        btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(ShopTheme.StageBg, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 0, 0, 1));
        btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(ShopTheme.StageHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 0, 0, 1));
        btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(ShopTheme.StampRedPressed, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 0, 0, 1));
        btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(ShopTheme.StageHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 0, 0, 1));
        btn.AddThemeStyleboxOverride("disabled", ShopTheme.MakeBox(ShopTheme.StageDisabled, ShopTheme.StageRule, ShopTheme.RadiusSmall, 0, 0, 1));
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

        var numColor = choice.IsAvailable ? ShopTheme.StageInkBrass : new Color("8F7E6D");
        var textColor = choice.IsAvailable ? ShopTheme.StageInk : new Color("AD9C8B");

        var numLbl = ShopTheme.MakeHeading($"{displayNumber}.", 16, numColor);
        numLbl.CustomMinimumSize = new Vector2(22, 0);
        numLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        numLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(numLbl);

        var txtLbl = ShopTheme.MakeLabel(cleanText, 16, textColor);
        txtLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        txtLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        txtLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        txtLbl.AddThemeConstantOverride("line_spacing", 4);
        txtLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(txtLbl);

        if (!string.IsNullOrWhiteSpace(rightTag))
        {
            var tagColor = choice.IsAvailable ? ShopTheme.StageInkBrass : new Color("C99B84");
            var tagLbl = ShopTheme.MakeHeading(rightTag, 14, tagColor);
            tagLbl.HorizontalAlignment = HorizontalAlignment.Right;
            tagLbl.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            tagLbl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            tagLbl.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(tagLbl);
        }

        if (choice.IsAvailable)
        {
            btn.MouseEntered += () => txtLbl.AddThemeColorOverride("font_color", Colors.White);
            btn.MouseExited += () => txtLbl.AddThemeColorOverride("font_color", ShopTheme.StageInk);
        }

        return wrapper;
    }

    private static string FormatChoiceEffectTag(EvaluatedChoice choice)
    {
        int cashDelta = choice.Definition.Actions
            .Where(a => a.Type == DialogueActionType.AdjustCash)
            .Sum(a => a.Amount);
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

        // Single-surface Counter Appraisal & Trade Slip (no nested card-inside-card)
        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
        {
            var item = _session.Data.GetItem(visit.OfferItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(_session.State, item.Id);
                int margin = item.SellPrice - item.BuyPrice;
                bool canAfford = _session.State.Cash >= item.BuyPrice;

                var showcase = new HBoxContainer();
                showcase.AddThemeConstantOverride("separation", 20);
                _tradeContent.AddChild(showcase);

                var itemArt = ShopTheme.MakeItemIconWidget(item.Id, item.Name, 168, item.IsMemorial);
                itemArt.TooltipText = item.Description;
                showcase.AddChild(itemArt);

                var info = new VBoxContainer
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                info.AddThemeConstantOverride("separation", 8);
                showcase.AddChild(info);

                info.AddChild(ShopTheme.MakeHeading(item.Name, 24, ShopTheme.Ink));

                var priceRow = new HBoxContainer();
                priceRow.AddThemeConstantOverride("separation", 8);
                var priceLabel = ShopTheme.MakeLabel("收购价", 14, ShopTheme.InkSecondary);
                priceLabel.VerticalAlignment = VerticalAlignment.Center;
                priceRow.AddChild(priceLabel);
                priceRow.AddChild(ShopTheme.MakeHeading($"¥{item.BuyPrice}", 30, canAfford ? ShopTheme.Ink : ShopTheme.DangerInk));
                info.AddChild(priceRow);
                info.AddChild(ShopTheme.MakeLabel($"转售 ¥{item.SellPrice}  ·  毛利 {ShopTheme.FormatSignedMoney(margin)}", 15, ShopTheme.InkSecondary));
                info.AddChild(ShopTheme.MakeLabel($"库存 {stock} 件", 14, ShopTheme.InkMuted));

                _tradeContent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

                var actions = new HBoxContainer();
                actions.AddThemeConstantOverride("separation", 10);
                _tradeContent.AddChild(actions);

                var buyBtn = new Button
                {
                    Text = canAfford ? "收下" : "现金不足",
                    Disabled = !canAfford,
                    CustomMinimumSize = new Vector2(0, 42),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                ShopTheme.StyleStampButton(buyBtn, 16, 8, 15);
                buyBtn.Pressed += () => _session.AcceptCurrentTrade();
                actions.AddChild(buyBtn);

                var declineBtn = new Button
                {
                    Text = "婉拒",
                    CustomMinimumSize = new Vector2(116, 42)
                };
                ShopTheme.StylePaperButton(declineBtn, 14, 8, 15);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                actions.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
        {
            var item = _session.Data.GetItem(visit.RequestItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(_session.State, item.Id);
                int margin = item.SellPrice - item.BuyPrice;

                AddTradeSlipHeader(_tradeContent, "顾客求购", CategoryLabel(item.Category));
                AddTradeObjectShowcase(_tradeContent, item);
                _tradeContent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));
                AddTabularMetricRow(
                    _tradeContent,
                    ("售价", $"¥{item.SellPrice}", ShopTheme.Ink, 26),
                    ("收购原价", $"¥{item.BuyPrice} · 毛利 +¥{margin}", ShopTheme.InkSecondary, 15),
                    ("货架现存", $"{stock} 件", stock > 0 ? ShopTheme.Ink : ShopTheme.DangerInk, 15));
                _tradeContent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

                var actions = new HBoxContainer();
                actions.AddThemeConstantOverride("separation", 10);
                _tradeContent.AddChild(actions);

                var sellBtn = new Button
                {
                    Text = stock > 0 ? $"售出  +¥{item.SellPrice}" : "货架缺货",
                    Disabled = stock <= 0,
                    CustomMinimumSize = new Vector2(0, 42),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                ShopTheme.StyleStampButton(sellBtn, 16, 8, 15);
                sellBtn.Pressed += () => _session.AcceptCurrentTrade();
                actions.AddChild(sellBtn);

                var declineBtn = new Button
                {
                    Text = stock > 0 ? "留货不卖" : "告知缺货",
                    CustomMinimumSize = new Vector2(124, 42)
                };
                ShopTheme.StylePaperButton(declineBtn, 14, 8, 15);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                actions.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
        {
            var cat = visit.RequestCategory.Value;
            var sellable = _session.Economy.GetSellableItemsInCategory(_session.State, _session.Data, cat);

            AddTradeSlipHeader(_tradeContent, "定向淘货", CategoryLabel(cat));

            if (sellable.Count == 0)
            {
                var emptyLbl = ShopTheme.MakeLabel($"货架暂无「{CategoryLabel(cat)}」可售。", 15, ShopTheme.InkMuted);
                emptyLbl.HorizontalAlignment = HorizontalAlignment.Center;
                _tradeContent.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
                _tradeContent.AddChild(emptyLbl);
                _tradeContent.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
                _tradeContent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));
            }
            else
            {
                VBoxContainer listTarget = _tradeContent;
                if (sellable.Count > 3)
                {
                    var catScroll = new ScrollContainer
                    {
                        CustomMinimumSize = new Vector2(0, 210),
                        HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
                    };
                    _tradeContent.AddChild(catScroll);
                    listTarget = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    listTarget.AddThemeConstantOverride("separation", 0);
                    catScroll.AddChild(listTarget);
                }

                foreach (var item in sellable)
                {
                    int qty = _session.Economy.GetItemCount(_session.State, item.Id);
                    int margin = item.SellPrice - item.BuyPrice;

                    var rowWrap = new PanelContainer();
                    rowWrap.AddThemeStyleboxOverride(
                        "panel",
                        ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 10, 1));
                    listTarget.AddChild(rowWrap);

                    var row = new HBoxContainer();
                    row.AddThemeConstantOverride("separation", 12);
                    rowWrap.AddChild(row);

                    row.AddChild(ShopTheme.MakeItemIconWidget(item.Id, item.Name, 42, item.IsMemorial, qty));

                    var col = new VBoxContainer
                    {
                        SizeFlagsHorizontal = SizeFlags.ExpandFill,
                        SizeFlagsVertical = SizeFlags.ShrinkCenter
                    };
                    col.AddThemeConstantOverride("separation", 2);
                    row.AddChild(col);

                    col.AddChild(ShopTheme.MakeHeading(item.Name, 16, ShopTheme.Ink));
                    col.AddChild(ShopTheme.MakeLabel($"进 ¥{item.BuyPrice}  ·  毛利 +¥{margin}", 13, ShopTheme.InkMuted));

                    var sellBtn = new Button
                    {
                        Text = $"售出  +¥{item.SellPrice}",
                        CustomMinimumSize = new Vector2(114, 36),
                        SizeFlagsVertical = SizeFlags.ShrinkCenter
                    };
                    ShopTheme.StyleStampButton(sellBtn, 12, 5, 14);
                    var itemId = item.Id;
                    sellBtn.Pressed += () => _session.AcceptCurrentTrade(itemId);
                    row.AddChild(sellBtn);
                }
            }

            var passBtn = new Button
            {
                Text = sellable.Count > 0 ? "暂不出售" : "请改日再来",
                CustomMinimumSize = new Vector2(0, 38)
            };
            ShopTheme.StylePaperButton(passBtn, 14, 6, 14);
            passBtn.Pressed += () => _session.DeclineCurrentTrade();
            _tradeContent.AddChild(passBtn);
        }
    }

    private static void AddTradeSlipHeader(VBoxContainer parent, string slipTitle, string categoryText)
    {
        var top = new HBoxContainer();
        top.AddChild(ShopTheme.MakeHeading(slipTitle, 18, ShopTheme.Ink));
        top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var catLbl = ShopTheme.MakeLabel(categoryText, 13, ShopTheme.InkMuted);
        catLbl.VerticalAlignment = VerticalAlignment.Bottom;
        top.AddChild(catLbl);
        parent.AddChild(top);
        parent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
    }

    private static void AddTradeObjectShowcase(VBoxContainer parent, ItemDef item)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        parent.AddChild(row);

        row.AddChild(ShopTheme.MakeItemIconWidget(item.Id, item.Name, 68, item.IsMemorial));

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        info.AddThemeConstantOverride("separation", 4);
        row.AddChild(info);

        info.AddChild(ShopTheme.MakeHeading(item.Name, 20, ShopTheme.Ink));

        var desc = ShopTheme.MakeLabel(item.Description, 14, ShopTheme.InkSecondary);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        desc.AddThemeConstantOverride("line_spacing", 3);
        info.AddChild(desc);
    }

    private static void AddTabularMetricRow(
        VBoxContainer parent,
        (string Label, string Value, Color Color, int Size) m1,
        (string Label, string Value, Color Color, int Size) m2,
        (string Label, string Value, Color Color, int Size) m3)
    {
        var hbox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        hbox.AddThemeConstantOverride("separation", 16);
        parent.AddChild(hbox);

        var items = new[] { m1, m2, m3 };
        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0)
            {
                hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.PaperRule, 38));
            }

            var m = items[i];
            var col = new VBoxContainer
            {
                SizeFlagsHorizontal = i == 1 ? SizeFlags.ExpandFill : SizeFlags.Fill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                CustomMinimumSize = new Vector2(i == 0 ? 96 : 0, 0)
            };
            col.AddThemeConstantOverride("separation", 2);
            hbox.AddChild(col);

            col.AddChild(ShopTheme.MakeLabel(m.Label, 12, ShopTheme.InkMuted));
            col.AddChild(ShopTheme.MakeHeading(m.Value, m.Size, m.Color));
        }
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
        _speakerNameLabel.AddThemeColorOverride("font_color", isProtagonist ? ShopTheme.StageInkBrass : ShopTheme.StageInk);
        _speakerRoleLabel.Text = role;
        _speakerRoleLabel.Visible = !string.IsNullOrWhiteSpace(role);
        _dialogueLabel.AddThemeColorOverride("font_color", isNarration ? new Color("E4DACB") : ShopTheme.StageInk);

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
        ItemCategory.Memorial => "街坊留念",
        _ => "杂项"
    };
}
