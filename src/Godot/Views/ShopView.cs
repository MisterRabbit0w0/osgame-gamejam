using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView : Control
{
    public event Action? OpenCommissionsRequested;
    public event Action? OpenStorageOverflowRequested;
    public event Action? OpenBacklogRequested;
    public event Action? OpenSettingsRequested;
    public event Action<string>? ChoiceSelectedForLog;

    public Func<bool>? IsOverlayBlockingInput { get; set; }
    public bool InstantTextMode { get; set; }
    public bool IsUiHidden => _isUiHidden;
    public bool IsNameplateVisible => _namePlatePanel?.Visible ?? false;
    public string CurrentPortraitKey => _lastPortraitKey;
    public string CurrentPortraitExpression => _lastPortraitExpression;
    public string CurrentPortraitTextureKey => _lastPortraitTextureKey;
    public int CurrentDialogueFontSizePx => _dialogueFontSizePx;
    public string DisplayedTime => _clock?.TimeText ?? "08:00";
    public Rect2 DialogueWindowGlobalRect => _avgWindow?.GetGlobalRect() ?? new Rect2();
    public Rect2 CharacterStageGlobalRect => _characterStage?.GetGlobalRect() ?? new Rect2();
    public Rect2 ChoiceOverlayGlobalRect => _choiceList?.GetGlobalRect() ?? new Rect2();
    public Rect2 ChoiceViewportGlobalRect => _choiceScroll?.GetGlobalRect() ?? new Rect2();
    public int RenderedChoiceCount => _choiceList?.GetChildCount() ?? 0;
    public void SetSkipForTest(bool enabled) => SetSkipMode(enabled);
    public void ResetPlaybackModes() => DisableAutoSkip();

    public void ResetSceneState()
    {
        DisableAutoSkip();
        _storage.Cancel();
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
        UpdateDialogueGeometry();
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
    private const float StageBaseY = 18f;
    private StorageBoard _counterBoard = null!;
    private StorageBoard _cabinetBoard = null!;
    private readonly StorageInteraction _storage = new();
    private Tween? _stageTween;
    private Tween? _emoteTween;

    // UI Chrome container (hidden during AVG HIDE mode)
    private Control _uiRoot = null!;
    private bool _isUiHidden;

    // Top HUD
    private Label _dayLabel = null!;
    private ShopClock _clock = null!;
    private Label _cashLabel = null!;
    private Button _commBtn = null!;
    private ColorRect _commDot = null!;

    // Shrink-wrapped quiet toast
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private Tween? _toastTween;

    // Continuous cabinet storage.
    private PanelContainer _wallRack = null!;
    private ScrollContainer _rackScroll = null!;
    private VBoxContainer _rackBody = null!;

    // Morning counter
    private Control _morningDesk = null!;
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
    private Panel _avgWindow = null!;
    private Label _dialogueLabel = null!;
    private Button _overflowButton = null!;
    private Button _tradeButton = null!;
    private Button _declineButton = null!;
    private Label _ctcLabel = null!;
    private Tween? _ctcTween;

    // AVG Quick Buttons & Playback State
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
        BuildCabinetRack();
        BuildMorningDesk();
        BuildCounterTradeTray();
        BuildFloatingChoices();
        BuildAvgDialogueLayer();
        BuildWoodenShopLayout();
    }

    private void BuildWoodenShopLayout()
    {
        _storage.Layout = new StorageLayout(_session.State, _session.Data.GetItem);
        _storage.Layout.Sync();
        _storage.IsBlocked = () => !Visible || _isUiHidden || IsOverlayBlockingInput?.Invoke() == true;
        _storage.LayoutChanged = () => { RefreshWallRack(_session.State); RefreshCounterButtons(); };
        var cabinetHeader = new PanelContainer
        {
            AnchorLeft = 0.67f, AnchorRight = 1, AnchorTop = 0,
            AnchorBottom = 0.15f
        };
        cabinetHeader.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("AE9272"), 16, 5));
        _uiRoot.AddChild(cabinetHeader);
        var headerRow = new HBoxContainer();
        cabinetHeader.AddChild(headerRow);
        _clock = new ShopClock { Name = "CarvedShopClock", CustomMinimumSize = new Vector2(174, 64),
            SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        headerRow.AddChild(_clock);
        headerRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _dayLabel.Reparent(headerRow);
        _dayLabel.AddThemeFontSizeOverride("font_size", 22);
        _dayLabel.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
        _dayLabel.AddThemeColorOverride("font_shadow_color", new Color("3B2517"));
        _dayLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        var hudRow = _cashLabel.GetParent();
        foreach (var child in hudRow.GetChildren().OfType<ColorRect>().ToArray())
        {
            hudRow.RemoveChild(child);
            child.QueueFree();
        }
        // The sketch's left stage is two thirds of the screen; the cabinet is the right third.
        _stageClipMask.AnchorRight = 0.67f;
        _stageClipMask.AnchorBottom = 0.73f;
        _stageClipMask.OffsetBottom = 0;
        _characterStage.Size = new Vector2(450, 570);

        var counter = new PanelContainer
        {
            Name = "WoodenCounter", AnchorTop = 0.73f, AnchorBottom = 1,
            AnchorRight = 0.67f, MouseFilter = MouseFilterEnum.Stop
        };
        counter.AddThemeStyleboxOverride("panel", WoodSurface.Make(Colors.White, 14, 12));
        _uiRoot.AddChild(counter);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        counter.AddChild(row);
        _counterBoard = new StorageBoard { Name = "CounterStorage", Area = "counter", Interaction = _storage, CellSize = 54,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id };
        row.AddChild(_counterBoard);
        var tools = new VBoxContainer { CustomMinimumSize = new Vector2(126, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(tools);
        foreach (var (text, action) in new (string, Action)[]
        {
            ("交易", () =>
            {
                if (_session.State.Phase == GamePhase.MorningBriefing) _session.OpenShopForToday();
                else if (_session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue) HandleDialogueClickOrAdvance();
                else if (_session.State.Phase == GamePhase.CustomerServe) AcceptCounterTrade();
            }),
            ("拒绝", () => _session.DeclineCurrentTrade())
        })
        {
            var button = new Button { Text = text };
            button.Name = text == "交易" ? "CounterTradeButton" : "CounterDeclineButton";
            if (text == "交易") _tradeButton = button;
            else _declineButton = button;
            button.SizeFlagsVertical = SizeFlags.ExpandFill;
            WoodSurface.StyleButton(button);
            if (button.GetParent() is not null) button.Reparent(tools);
            else { button.Pressed += action; tools.AddChild(button); }
        }

        var footer = new HBoxContainer
        {
            AnchorLeft = 0.67f, AnchorRight = 1, AnchorTop = 0.90f, AnchorBottom = 1,
            OffsetLeft = 10, OffsetRight = -10, OffsetBottom = -10
        };
        _uiRoot.AddChild(footer);
        foreach (var (text, action) in new (string, Action)[]
        {
            ("委托", () => OpenCommissionsRequested?.Invoke()),
            ("设置", () => { DisableAutoSkip(); OpenSettingsRequested?.Invoke(); })
        })
        {
            var button = text == "委托" ? _commBtn : (Button)FindChild("SettingsButton", owned: false);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            WoodSurface.StyleButton(button, 22);
            button.Reparent(footer);
        }

        _wallRack.AnchorLeft = 0.67f;
        _wallRack.AnchorRight = 1;
        _wallRack.AnchorTop = 0.15f;
        _wallRack.AnchorBottom = 0.89f;
        _wallRack.OffsetLeft = 0;
        _wallRack.OffsetRight = 0;
        _wallRack.OffsetTop = 0;
        _wallRack.OffsetBottom = 0;
        _wallRack.CustomMinimumSize = Vector2.Zero;
        _wallRack.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("BBA080"), 14, 12));
        _cabinetBoard = new StorageBoard { Name = "CabinetStorage", Area = "cabinet", Interaction = _storage, CellSize = 60,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id };
        _rackBody.AddChild(_cabinetBoard);
        _rackScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _rackScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _rackScroll.ClipContents = true;
        _cabinetBoard.CellSize = 56;
        _cabinetBoard.RefreshSize();
        _avgLayer.AnchorRight = 0.67f;
        _avgLayer.AnchorTop = 0.68f;
        _avgLayer.AnchorBottom = 0.68f;
        _avgLayer.OffsetTop = -160;
        _avgLayer.OffsetBottom = 0;
        _avgLayer.OffsetLeft = 20;
        _avgLayer.OffsetRight = -20;
        _avgWindow.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("655340"), 20, 10));
        UpdateDialogueGeometry();
        _namePlatePanel.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("9F8464"), 12, 3));
        _choiceOverlay.AnchorRight = 0.67f;
        _choiceOverlay.OffsetLeft = 520;
        _choiceOverlay.OffsetRight = -24;
        _choiceOverlay.OffsetTop = 140;
        _choiceOverlay.OffsetBottom = -410;
        _choiceScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _choiceScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        _morningDesk.AnchorRight = 0.67f;
        _morningDesk.OffsetBottom = -196;
        _morningDesk.OffsetTop = -469;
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
            Name = "FloatingCash",
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = 154,
            OffsetTop = 20,
            OffsetBottom = 68
        };
        hudBar.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("786149"), 20, 6));
        _uiRoot.AddChild(hudBar);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudBar.AddChild(hbox);

        _dayLabel = ShopTheme.MakeHeading("第 1 / 20 日", 15, ShopTheme.StageInk);
        _dayLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_dayLabel);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        _cashLabel = ShopTheme.MakeHeading("¥150", 18, ShopTheme.StageInkBrass);
        _cashLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_cashLabel);

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(tools);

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

    private void BuildCabinetRack()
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

        _overflowButton = new Button { Visible = false, FocusMode = FocusModeEnum.None };
        WoodSurface.StyleButton(_overflowButton, 12);
        _overflowButton.Pressed += () => OpenStorageOverflowRequested?.Invoke();
        stockHeader.AddChild(_overflowButton);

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

        _rackBody = scrollBody;
    }

    private void BuildMorningDesk()
    {
        _morningDesk = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -315,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _uiRoot.AddChild(_morningDesk);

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
        _avgWindow = new Panel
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

        _dialogueLabel = ShopTheme.MakeLabel("", _dialogueFontSizePx, ShopTheme.StageInk);
        _dialogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogueLabel.MaxLinesVisible = 3;
        _dialogueLabel.ClipText = true;
        _dialogueLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogueLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dialogueLabel.MouseFilter = MouseFilterEnum.Ignore;
        _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        _avgWindow.AddChild(_dialogueLabel);
        ShopTheme.FillParent(_dialogueLabel);
        _dialogueLabel.OffsetLeft = 20;
        _dialogueLabel.OffsetRight = -20;
        _dialogueLabel.OffsetTop = 10;
        _dialogueLabel.OffsetBottom = -10;

        _ctcLabel = ShopTheme.MakeLabel("▼", 14, ShopTheme.StageInkBrass);
        _ctcLabel.MouseFilter = MouseFilterEnum.Ignore;
        _avgWindow.AddChild(_ctcLabel);
        _ctcLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        _ctcLabel.OffsetLeft = -20;
        _ctcLabel.OffsetRight = -8;
        _ctcLabel.OffsetTop = -20;
        _ctcLabel.OffsetBottom = -2;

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

        if (!Visible || _session is null || _isUiHidden) return;
        AlignPortraitToFloor();
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (GetViewport().GuiIsDragging()) return;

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
            _session.ActiveDialogue is not null)
        {
            if (_skipMode)
            {
                _skipStepTimer += dt;
                if (_skipStepTimer >= 0.11f)
                {
                    _skipStepTimer = 0f;
                    AdvanceLinearStory();
                }
            }
            else if (_autoMode)
            {
                _autoWaitTimer += dt;
                float hold = Math.Clamp(0.85f + _currentFullText.Length * 0.035f, 1.0f, 2.8f) * _autoHoldMultiplier;
                if (_autoWaitTimer >= hold)
                {
                    _autoWaitTimer = 0f;
                    AdvanceLinearStory();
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
            _session.ActiveDialogue is not null)
        {
            _autoWaitTimer = 0f;
            AdvanceLinearStory();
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
    }

    private void SetSkipMode(bool enabled)
    {
        _skipMode = enabled;
        _skipStepTimer = 0f;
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
            _stageClipMask.OffsetBottom = 0;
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
        RefreshCounterButtons();

        ClearContainer(_tradeContent);
        ClearContainer(_choiceList);

        bool isShopPurchase = st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is { Kind: VisitKind.TradeSellToShop, OfferItemId: not null };
        float tradeWidth = 810;
        _tradeTray.CustomMinimumSize = new Vector2(tradeWidth, 0);
        _tradeTray.AnchorLeft = 0;
        _tradeTray.AnchorRight = 0.67f;
        _tradeTray.AnchorTop = 0.64f;
        _tradeTray.OffsetLeft = 20;
        _tradeTray.OffsetRight = -20;
        _tradeTray.OffsetTop = 0;
        _tradeTray.CustomMinimumSize = Vector2.Zero;
        _tradeTray.Size = new Vector2(tradeWidth, 0);
        _avgLayer.OffsetTop = 0;
        UpdateDialogueGeometry();
        _wallRack.Visible = true;

        if (st.Phase == GamePhase.MorningBriefing)
        {
            DisableAutoSkip();
            _lightingVeil.Color = ShopTheme.MorningVeil;
            _characterStage.Visible = false;
            _wallRack.Visible = true;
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
            _wallRack.Visible = true;
            float targetX = 190f;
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
                _tradeTray.Visible = false;
                RenderTradeStage(v);
            }
        }
        else
        {
            _toastTween?.Kill();
            if (_toastPanel is not null) _toastPanel.Visible = false;
            _lightingVeil.Color = ShopTheme.DuskVeil;
            _characterStage.Visible = false;
            _wallRack.Visible = true;
            _morningDesk.Visible = false;
            _tradeTray.Visible = false;
            _choiceOverlay.Visible = false;
            _avgLayer.Visible = false;
        }
    }

    private void RefreshTopHud(GameState st)
    {
        int util = _session.Data.Config.DailyUtilityCost;
        _dayLabel.Text = $"第 {st.Day:00} 天";
        _clock.SetCompletedCustomers(st.CurrentCustomerIndex);
        _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
        _cashLabel.AddThemeColorOverride("font_color", st.Cash < util ? new Color("E06B58") : ShopTheme.StageInkBrass);

        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        bool canCraftAny = _session.Commissions
            .GetAvailableRecipes(st, _session.Data)
            .Any(r => _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);

        _commBtn.Text = activeComm > 0 ? $"委托 {activeComm}" : "委托";
        _commDot.Visible = canCraftAny;
        ShopTheme.StyleStageButton(_commBtn, hasNotice: canCraftAny || activeComm > 0, padH: 10, padV: 3, fontSize: 13);
        WoodSurface.StyleButton(_commBtn, 22);

    }

    private void RefreshWallRack(GameState st)
    {
        // The local UI supports multiple counter items; the economy's single counter is transactional.
        if (st.CounterItem is { } owned)
        {
            var stored = _session.Economy.TryStoreCounterItemInWarehouse(st, _session.Data);
            if (!stored.Success)
            {
                st.PendingDeliveryItemIds.Add(owned.ItemId);
                st.CounterItem = null;
            }
        }
        if (!ReferenceEquals(_storage.Layout.State, st))
        {
            _storage.Cancel();
            _storage.Layout = new StorageLayout(st, _session.Data.GetItem);
        }
        _storage.Layout.Sync();
        _counterBoard.RefreshSize();
        _cabinetBoard.RefreshSize();
        int overflowCount = _storage.Layout.UnplacedEntries.Count(e => !e.IsOffer);
        _overflowButton.Visible = overflowCount > 0;
        _overflowButton.Text = $"待整理 {overflowCount}";
    }

    private void UpdateDialogueGeometry()
    {
        if (_avgLayer is null || _dialogueLabel is null) return;
        float height = Mathf.Ceil(ShopTheme.FontRegular.GetHeight(_dialogueFontSizePx) * 3
            + _dialogueLineSpacingPx * 2 + 20);
        _avgLayer.AnchorTop = 0.72f;
        _avgLayer.AnchorBottom = 0.72f;
        _avgLayer.OffsetTop = -height - 32;
        _avgLayer.OffsetBottom = 0;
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
            var used = tex.GetImage().GetUsedRect();
            _portraitTexture.Texture = used.HasArea() ? new AtlasTexture { Atlas = tex, Region = used } : tex;
            AlignPortraitToFloor();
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

        bool linearCanAdvance = true;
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

        _choiceOverlay.Visible = false;
    }

    private void AlignPortraitToFloor()
    {
        if (_portraitTexture.Texture is null) return;
        var textureSize = _portraitTexture.Texture.GetSize();
        float bottom = _stageClipMask.Size.Y - _characterStage.Position.Y;
        float scale = Mathf.Min(450 / textureSize.X, bottom / textureSize.Y);
        var size = textureSize * scale;
        _portraitTexture.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        _portraitTexture.Position = new Vector2((450 - size.X) / 2, bottom - size.Y);
        _portraitTexture.Size = size;
    }

    private void AdvanceLinearStory()
    {
        if (_session.ActiveDialogue is not { } dialogue) return;
        if (dialogue.Choices.Count == 0) _session.AdvanceDialogue();
        else
        {
            var next = dialogue.Choices.FirstOrDefault(choice => choice.IsAvailable);
            if (next is not null) PickDialogueChoice(next);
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
        WoodSurface.StyleButton(btn, 16);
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
        UpdateCharacterSprite(visit.PortraitKey, "neutral", visit.PortraitKey,
            string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1], false, $"trade|{visit.VisitId}");
        SetAvgBoxContent(visit.DisplayName, visit.RoleTitle, false,
            ShopTheme.QuoteSpeech(visit.GetGreeting()), $"trade_greet|{visit.VisitId}", false, "");
    }

    private void RefreshCounterButtons()
    {
        var state = _session.State;
        var visit = state.Phase == GamePhase.CustomerServe ? state.CurrentVisit : null;
        _tradeButton.Disabled = state.Phase is not (GamePhase.MorningBriefing or GamePhase.CustomerServe);
        _declineButton.Disabled = visit is null || visit.Kind == VisitKind.StoryDialogue;
        _tradeButton.TooltipText = "";
        _tradeButton.Text = "交易";
        _tradeButton.AddThemeFontSizeOverride("font_size", 14);
        if (visit is null) return;
        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is { } offeredId)
        {
            var item = _session.Data.GetItem(offeredId);
            _tradeButton.Disabled = item is null || state.Cash < item.BuyPrice || !_storage.Layout.CanReceive(offeredId);
            _tradeButton.TooltipText = item is null ? "" : $"收购 {item.Name} · ¥{item.BuyPrice}";
            if (item is not null) _tradeButton.Text = $"交易（-{item.BuyPrice} 元）";
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is { } requestedId)
        {
            var item = _session.Data.GetItem(requestedId);
            _tradeButton.Disabled = _storage.Layout.GetMatchingCounterSale(visit) is null;
            _tradeButton.TooltipText = item is null ? "" : $"售出 {item.Name} · ¥{item.SellPrice}";
            if (item is not null) _tradeButton.Text = $"交易（+{item.SellPrice} 元）";
        }
        else if (visit.Kind == VisitKind.TradeBuyCategoryFromShop && visit.RequestCategory.HasValue)
        {
            var sale = _storage.Layout.GetMatchingCounterSale(visit);
            _tradeButton.Disabled = sale is null;
            if (sale is not null && _session.Data.GetItem(sale.ItemId) is { } item)
                _tradeButton.Text = $"交易（+{item.SellPrice} 元）";
        }
        else if (visit.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is { } dialogue)
        {
            // Continue uses the first available story route; quote that exact route's cash change.
            var next = dialogue.Choices.FirstOrDefault(choice => choice.IsAvailable);
            if (next is not null)
            {
                int delta = next.Definition.Actions
                    .Where(action => action.Type == DialogueActionType.AdjustCash)
                    .Sum(action => action.Amount);
                if (delta != 0)
                    _tradeButton.Text = $"交易（{(delta > 0 ? "+" : "-")}{Math.Abs(delta)} 元）";
            }
        }
    }

    private void AcceptCounterTrade()
    {
        if (_session.State.CurrentVisit is { Kind: VisitKind.TradeBuyFromShop or VisitKind.TradeBuyCategoryFromShop } buyingVisit)
        {
            var sale = _storage.Layout.GetMatchingCounterSale(buyingVisit);
            if (sale is null) { RefreshCounterButtons(); return; }
            // Inventory units are indexed: move the final unit's placement into the sold unit's key
            // so the item physically taken off the counter is the one that disappears.
            string lastKey = $"{sale.ItemId}#{_session.State.Inventory[sale.ItemId] - 1}";
            var saved = _session.State.StoragePlacements.ToDictionary(p => p.Key, p => p.Value.Copy());
            if (lastKey != sale.Key && _session.State.StoragePlacements.TryGetValue(lastKey, out var last))
                _session.State.StoragePlacements[sale.Key] = last.Copy();
            _session.State.StoragePlacements.Remove(lastKey);
            var sold = _session.AcceptCurrentTrade(sale.ItemId);
            if (!sold.Success) _session.State.StoragePlacements = saved;
            RefreshWallRack(_session.State);
            RefreshCounterButtons();
            return;
        }
        string? offeredId = _session.State.CurrentVisit is { Kind: VisitKind.TradeSellToShop } visit
            ? visit.OfferItemId : null;
        var offer = _storage.Layout.Entries.FirstOrDefault(e => e.IsOffer);
        var place = offer is not null ? _session.State.StoragePlacements[offer.Key].Copy() : null;
        int ordinal = offeredId is null ? 0 : _session.State.Inventory.GetValueOrDefault(offeredId);
        string? acquiredKey = offeredId is null ? null : $"{offeredId}#{ordinal}";
        if (acquiredKey is not null && place is not null) _session.State.StoragePlacements[acquiredKey] = place;
        var result = _session.AcceptCurrentTrade();
        if (!result.Success && acquiredKey is not null) _session.State.StoragePlacements.Remove(acquiredKey);
        RefreshWallRack(_session.State);
    }

    private void RenderTradeStageLegacy(CustomerVisit visit)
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
