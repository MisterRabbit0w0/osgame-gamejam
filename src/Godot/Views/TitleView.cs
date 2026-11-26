using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class TitleView : Control
{
    public event Action? StartNewRequested;
    public event Action? ContinueRequested;
    public event Action? OpenLoadSlotsRequested;
    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;

    private ShopIcons.IconActionButton _continueBtn = null!;
    private Label _continueMetaLabel = null!;
    private bool _continuePressed;
    private ShopIcons.VectorIconButton _continueDetailToggle = null!;
    private PanelContainer _continueDetailBox = null!;
    private Label _continueDetailPrimary = null!;
    private Label _continueDetailSecondary = null!;
    private bool _continueDetailExpanded;
    private ShopIcons.IconActionButton _loadSlotsBtn = null!;
    private bool _loadPressed;
    private HBoxContainer _loadSlotsMetaRow = null!;
    private ShopIcons.VectorIconControl _loadMetaIcon = null!;
    private Label _loadSlotsMetaLabel = null!;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.PaperBg };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var titleBgTex = AssetCatalog.GetBackground("title_bg");
        if (titleBgTex is not null)
        {
            var bgArt = new TextureRect
            {
                Texture = titleBgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(bgArt);
            ShopTheme.FillParent(bgArt);

            var veil = new ColorRect
            {
                Color = new Color(0.08f, 0.05f, 0.03f, 0.22f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(veil);
            ShopTheme.FillParent(veil);
        }

        // Left-anchored title block, keeping the warm lit shopfront doorway unobstructed
        var card = new PanelContainer
        {
            AnchorLeft = 0f,
            AnchorTop = 0.5f,
            AnchorRight = 0f,
            AnchorBottom = 0.5f,
            OffsetLeft = 72,
            OffsetRight = 396,
            GrowVertical = GrowDirection.Both,
            CustomMinimumSize = new Vector2(324, 0)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 28, 26, 26, 28, 1, ShopTheme.RadiusPanel));
        AddChild(card);

        var rootCol = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        rootCol.AddThemeConstantOverride("separation", 0);
        card.AddChild(rootCol);

        // Place and year sit just above the hand-painted shop name.
        var sub = ShopTheme.MakeLabel("青山镇 · 一九九五年", 14, ShopTheme.StageInkMuted);
        rootCol.AddChild(sub);

        rootCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        rootCol.AddChild(ShopTheme.MakeWordmark("shop_sign", "守望小铺", 254, 44, ShopTheme.StageInk));

        rootCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });
        rootCol.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        rootCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        // Menu actions: one primary accent (StampRed), neutral lacquer for secondary items
        var menuCol = new VBoxContainer();
        menuCol.AddThemeConstantOverride("separation", 10);
        rootCol.AddChild(menuCol);

        var newBtn = ShopIcons.CreateActionButton(
            ShopIconKind.PlayNew,
            "新游戏",
            "NewGameButton",
            stamp: true,
            padH: 16,
            padV: 8,
            fontSize: 16,
            minHeight: 42,
            alignment: HorizontalAlignment.Left);
        newBtn.Pressed += () => StartNewRequested?.Invoke();
        menuCol.AddChild(newBtn);

        var continueRow = new HBoxContainer();
        continueRow.AddThemeConstantOverride("separation", 6);
        menuCol.AddChild(continueRow);

        _continueBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Continue,
            "继续",
            "ContinueButton",
            stamp: false,
            hasNotice: true,
            padH: 16,
            padV: 8,
            fontSize: 16,
            minHeight: 42,
            alignment: HorizontalAlignment.Left);
        _continueBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _continueBtn.Pressed += () => ContinueRequested?.Invoke();
        continueRow.AddChild(_continueBtn);

        _continueMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.InkSecondary);
        _continueMetaLabel.AnchorLeft = 1f;
        _continueMetaLabel.AnchorRight = 1f;
        _continueMetaLabel.AnchorTop = 0f;
        _continueMetaLabel.AnchorBottom = 1f;
        _continueMetaLabel.OffsetLeft = -92;
        _continueMetaLabel.OffsetRight = -12;
        _continueMetaLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _continueMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        _continueMetaLabel.MouseFilter = MouseFilterEnum.Ignore;
        _continueBtn.AddChild(_continueMetaLabel);
        _continueBtn.MouseEntered += () => ApplyMetaColors(
            _continueMetaLabel,
            null,
            _continueBtn.Disabled,
            hovered: true,
            pressed: _continuePressed || _continueBtn.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed);
        _continueBtn.MouseExited += () => ApplyMetaColors(_continueMetaLabel, null, _continueBtn.Disabled, hovered: false, pressed: false);
        _continueBtn.ButtonDown += () =>
        {
            _continuePressed = true;
            ApplyMetaColors(_continueMetaLabel, null, _continueBtn.Disabled, hovered: _continueBtn.IsHovered(), pressed: true);
        };
        _continueBtn.ButtonUp += () =>
        {
            _continuePressed = false;
            ApplyMetaColors(_continueMetaLabel, null, _continueBtn.Disabled, hovered: _continueBtn.IsHovered(), pressed: false);
        };

        _continueDetailToggle = ShopIcons.IconButton(
            ShopIconKind.ChevronRight,
            "TitleContinueDetailToggle",
            "存档详情",
            useStagePalette: true,
            width: 36f,
            height: 42f);
        _continueDetailToggle.HasNotice = true;
        _continueDetailToggle.Visible = false;
        _continueDetailToggle.Pressed += ToggleContinueDetail;
        continueRow.AddChild(_continueDetailToggle);

        _continueDetailBox = new PanelContainer
        {
            Name = "TitleContinueDetailBox",
            Visible = false
        };
        _continueDetailBox.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageSurface, ShopTheme.StageRule, 12, 8, 8, 12, 1, ShopTheme.RadiusSmall));
        menuCol.AddChild(_continueDetailBox);

        var detailCol = new VBoxContainer();
        detailCol.AddThemeConstantOverride("separation", 2);
        _continueDetailBox.AddChild(detailCol);

        _continueDetailPrimary = ShopTheme.MakeHeading("", ShopTheme.TextXs, ShopTheme.StageInk);
        _continueDetailPrimary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detailCol.AddChild(_continueDetailPrimary);

        _continueDetailSecondary = ShopTheme.MakeLabel("", ShopTheme.TextXs, ShopTheme.InkSecondary);
        _continueDetailSecondary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detailCol.AddChild(_continueDetailSecondary);

        _loadSlotsBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Load,
            "读档",
            "LoadSlotsButton",
            stamp: false,
            hasNotice: true,
            padH: 16,
            padV: 8,
            fontSize: 16,
            minHeight: 42,
            alignment: HorizontalAlignment.Left);
        _loadSlotsBtn.Pressed += () => OpenLoadSlotsRequested?.Invoke();
        menuCol.AddChild(_loadSlotsBtn);

        var (loadMetaRow, loadMetaIcon, loadMetaLbl) = ShopIcons.IconMetricChip(
            ShopIconKind.SaveSlots,
            "",
            fontSize: 12,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 14f,
            mouseFilter: MouseFilterEnum.Ignore);
        loadMetaRow.AnchorLeft = 1f;
        loadMetaRow.AnchorRight = 1f;
        loadMetaRow.AnchorTop = 0f;
        loadMetaRow.AnchorBottom = 1f;
        loadMetaRow.OffsetLeft = -72;
        loadMetaRow.OffsetRight = -14;
        loadMetaRow.Alignment = BoxContainer.AlignmentMode.End;
        loadMetaRow.SizeFlagsVertical = SizeFlags.Fill;
        loadMetaRow.Visible = false;
        _loadSlotsMetaRow = loadMetaRow;
        _loadMetaIcon = loadMetaIcon;
        _loadSlotsMetaLabel = loadMetaLbl;
        _loadSlotsBtn.AddChild(_loadSlotsMetaRow);
        _loadSlotsBtn.MouseEntered += () => ApplyMetaColors(
            _loadSlotsMetaLabel,
            _loadMetaIcon,
            _loadSlotsBtn.Disabled,
            hovered: true,
            pressed: _loadPressed || _loadSlotsBtn.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed);
        _loadSlotsBtn.MouseExited += () => ApplyMetaColors(_loadSlotsMetaLabel, _loadMetaIcon, _loadSlotsBtn.Disabled, hovered: false, pressed: false);
        _loadSlotsBtn.ButtonDown += () =>
        {
            _loadPressed = true;
            ApplyMetaColors(_loadSlotsMetaLabel, _loadMetaIcon, _loadSlotsBtn.Disabled, hovered: _loadSlotsBtn.IsHovered(), pressed: true);
        };
        _loadSlotsBtn.ButtonUp += () =>
        {
            _loadPressed = false;
            ApplyMetaColors(_loadSlotsMetaLabel, _loadMetaIcon, _loadSlotsBtn.Disabled, hovered: _loadSlotsBtn.IsHovered(), pressed: false);
        };

        var settingsBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Settings,
            "设置",
            "SettingsButton",
            stamp: false,
            hasNotice: true,
            padH: 16,
            padV: 8,
            fontSize: 16,
            minHeight: 42,
            alignment: HorizontalAlignment.Left);
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        menuCol.AddChild(settingsBtn);

        var quitBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Exit,
            "退出",
            "QuitButton",
            stamp: false,
            hasNotice: false,
            padH: 16,
            padV: 8,
            fontSize: 16,
            minHeight: 42,
            alignment: HorizontalAlignment.Left);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        menuCol.AddChild(quitBtn);

        VisibilityChanged += () =>
        {
            if (!Visible) TryCollapseDetails();
        };
    }

    public bool TryCollapseDetails()
    {
        if (!_continueDetailExpanded) return false;
        SetContinueDetailExpanded(false);
        return true;
    }

    private void ToggleContinueDetail() => SetContinueDetailExpanded(!_continueDetailExpanded);

    private void SetContinueDetailExpanded(bool expanded)
    {
        _continueDetailExpanded = expanded && _continueDetailToggle is { Visible: true };
        if (_continueDetailBox is not null)
        {
            _continueDetailBox.Visible = _continueDetailExpanded;
        }
        if (_continueDetailToggle is not null)
        {
            _continueDetailToggle.Kind = _continueDetailExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _continueDetailToggle.Active = _continueDetailExpanded;
            _continueDetailToggle.TooltipText = _continueDetailExpanded ? "收起存档详情" : "存档详情";
        }
    }

    private static void ApplyMetaColors(
        Label lbl,
        ShopIcons.VectorIconControl? icon,
        bool disabled,
        bool hovered,
        bool pressed)
    {
        Color color = disabled
            ? ShopTheme.InkMuted
            : pressed
                ? Colors.White
                : hovered
                    ? ShopTheme.Ink
                    : ShopTheme.InkSecondary;
        lbl.AddThemeColorOverride("font_color", color);
        if (icon is not null)
        {
            icon.IconColor = color;
        }
    }

    private static string FormatDayBadge(string? saveSummary)
    {
        if (string.IsNullOrWhiteSpace(saveSummary)) return string.Empty;
        int sep = saveSummary.IndexOf('·');
        return (sep >= 0 ? saveSummary[..sep] : saveSummary).Trim();
    }

    public void SetSaveState(
        bool canContinue,
        string? saveSummary,
        bool canOpenLoadSlots,
        int usableSaveCount,
        string? detailPrimary = null,
        string? detailSecondary = null)
    {
        if (_continueBtn is null) return;
        _continuePressed = false;
        _continueBtn.Disabled = !canContinue;
        _continueBtn.ApplyStageStyle(active: false, hasNotice: canContinue, padH: 16, padV: 8, fontSize: 16);
        _continueMetaLabel.Text = canContinue ? FormatDayBadge(saveSummary) : string.Empty;
        ApplyMetaColors(_continueMetaLabel, null, _continueBtn.Disabled, hovered: _continueBtn.IsHovered(), pressed: false);

        bool hasDetails = canContinue && !string.IsNullOrWhiteSpace(detailPrimary);
        _continueDetailToggle.Visible = hasDetails;
        _continueDetailPrimary.Text = hasDetails ? detailPrimary! : string.Empty;
        _continueDetailSecondary.Text = hasDetails && !string.IsNullOrWhiteSpace(detailSecondary) ? detailSecondary! : string.Empty;
        _continueDetailSecondary.Visible = hasDetails && !string.IsNullOrWhiteSpace(detailSecondary);
        SetContinueDetailExpanded(false);

        if (_loadSlotsBtn is null) return;
        _loadPressed = false;
        _loadSlotsBtn.Disabled = !canOpenLoadSlots;
        _loadSlotsBtn.ApplyStageStyle(active: false, hasNotice: canOpenLoadSlots, padH: 16, padV: 8, fontSize: 16);
        _loadSlotsMetaRow.Visible = usableSaveCount > 0;
        _loadSlotsMetaLabel.Text = usableSaveCount > 0 ? usableSaveCount.ToString() : string.Empty;
        ApplyMetaColors(_loadSlotsMetaLabel, _loadMetaIcon, _loadSlotsBtn.Disabled, hovered: _loadSlotsBtn.IsHovered(), pressed: false);
    }
}
