using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class EndingView : Control
{
    public event Action? ReturnToTitleRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenLoadSlotsRequested;
    public event Action? QuickLoadRequested;

    private PanelContainer _card = null!;
    private VBoxContainer _vbox = null!;
    private Label _titleLabel = null!;
    private HBoxContainer _statsRow = null!;
    private Label _leadLabel = null!;
    private Label _bankruptcyNoteLabel = null!;
    private HBoxContainer _drawerToggleRow = null!;
    private ShopIcons.IconActionButton _epilogueToggle = null!;
    private ShopIcons.IconActionButton _memorialToggle = null!;
    private ScrollContainer _drawerScroll = null!;
    private VBoxContainer _drawerBox = null!;
    private PanelContainer _epilogueDrawer = null!;
    private VBoxContainer _epilogueList = null!;
    private PanelContainer _memorialSection = null!;
    private HFlowContainer _memorialStrip = null!;
    private ShopIcons.IconActionButton _loadSlotsBtn = null!;
    private ShopIcons.IconActionButton _quickLoadBtn = null!;
    private bool _epilogueExpanded;
    private bool _memorialExpanded;
    private int _epilogueCount;
    private int _memorialCount;
    private TextureRect? _bgArt;
    private ColorRect? _bgGrade;
    private ColorRect? _bgShade;
    private TextureRect? _lampGlow;
    private static Texture2D? _lampGlowTexture;
#if DEBUG
    internal Rect2 LampGlowGlobalRect => _lampGlow?.GetGlobalRect() ?? new Rect2();
    internal float LampGlowAlpha => _lampGlow?.Modulate.A ?? 0f;
    internal Rect2 CardGlobalRect => _card?.GetGlobalRect() ?? new Rect2();
#endif

    private static Texture2D BuildLampGlow()
    {
        if (_lampGlowTexture is not null) return _lampGlowTexture;
        var gradient = new Gradient
        {
            Colors = new[]
            {
                new Color(1f, 0.74f, 0.42f, 0.55f),
                new Color(1f, 0.66f, 0.34f, 0.16f),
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

    private void ApplyEndingGrade(bool bankruptcy)
    {
        if (_bgGrade is null || _lampGlow is null || _bgShade is null) return;
        if (bankruptcy)
        {
            if (_bgArt is not null) _bgArt.Texture = AssetCatalog.GetBackground("title_bg") ?? _bgArt.Texture;
            _bgGrade.Color = new Color("93A0AC");
            _lampGlow.Modulate = new Color(1f, 1f, 1f, 0f);
            _bgShade.Color = new Color(0.04f, 0.05f, 0.07f, 0.34f);
        }
        else
        {
            if (_bgArt is not null) _bgArt.Texture = AssetCatalog.GetBackground("shop_bg") ?? _bgArt.Texture;
            _bgGrade.Color = new Color("D9A874");
            _lampGlow.Modulate = new Color(1f, 1f, 1f, 0.95f);
            _bgShade.Color = new Color(0.06f, 0.04f, 0.02f, 0.18f);
        }
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.PaperBg };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var bgTex = AssetCatalog.GetBackground("shop_bg") ?? AssetCatalog.GetBackground("title_bg");
        if (bgTex is not null)
        {
            _bgArt = new TextureRect
            {
                Texture = bgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(_bgArt);
            ShopTheme.FillParent(_bgArt);

            // Multiply grade: the one veil that can actually shift time of day.
            _bgGrade = new ColorRect
            {
                Color = new Color("D9A874"),
                MouseFilter = MouseFilterEnum.Ignore
            };
            _bgGrade.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul };
            AddChild(_bgGrade);
            ShopTheme.FillParent(_bgGrade);

            // Warm pool of light under the counter lamp — the "留一盏灯" image of the good ending.
            _lampGlow = new TextureRect
            {
                Texture = BuildLampGlow(),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                AnchorLeft = 0.5f,
                AnchorTop = 0f,
                AnchorRight = 0.5f,
                AnchorBottom = 0f,
                OffsetLeft = -270f,
                OffsetTop = -175f,
                OffsetRight = 270f,
                OffsetBottom = 365f,
                MouseFilter = MouseFilterEnum.Ignore
            };
            _lampGlow.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            AddChild(_lampGlow);

            _bgShade = new ColorRect
            {
                Color = new Color(0.06f, 0.04f, 0.02f, 0.18f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(_bgShade);
            ShopTheme.FillParent(_bgShade);
        }

        var center = new CenterContainer();
        AddChild(center);
        ShopTheme.FillParent(center);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(780, 0)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 28, 24, 22, 28, 1, ShopTheme.RadiusPanel, withShadow: true));
        _card = card;
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        _vbox = vbox;
        card.AddChild(vbox);

        _titleLabel = ShopTheme.MakeHeading("", 28, ShopTheme.StageInk, ShopTheme.FontNarrative);
        vbox.AddChild(_titleLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _statsRow = new HBoxContainer();
        _statsRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(_statsRow);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var bodyVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyVBox.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(bodyVBox);

        _leadLabel = ShopTheme.MakeLabel("", 17, ShopTheme.StageInk, ShopTheme.FontNarrative);
        _leadLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _leadLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _leadLabel.AddThemeConstantOverride("line_spacing", 3);
        bodyVBox.AddChild(_leadLabel);

        _bankruptcyNoteLabel = ShopTheme.MakeLabel("", 16, new Color("E4DACB"), ShopTheme.FontNarrative);
        _bankruptcyNoteLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bankruptcyNoteLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _bankruptcyNoteLabel.AddThemeConstantOverride("line_spacing", 3);
        _bankruptcyNoteLabel.Visible = false;
        bodyVBox.AddChild(_bankruptcyNoteLabel);

        _drawerToggleRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _drawerToggleRow.AddThemeConstantOverride("separation", 10);
        bodyVBox.AddChild(_drawerToggleRow);

        _epilogueToggle = ShopIcons.CreateActionButton(
            ShopIconKind.ChevronRight,
            "街坊近况",
            "EndingEpilogueToggle",
            hasNotice: true,
            padH: 12,
            padV: 5,
            fontSize: ShopTheme.TextSm,
            minWidth: 124,
            minHeight: 34,
            iconSize: 14f,
            tooltip: "查看街坊近况");
        _epilogueToggle.Pressed += () =>
        {
            Sfx.Play(SfxId.Paper);
            SetDrawersExpanded(!_epilogueExpanded, _memorialExpanded);
        };
        _drawerToggleRow.AddChild(_epilogueToggle);

        _memorialToggle = ShopIcons.CreateActionButton(
            ShopIconKind.Memorial,
            "留念库",
            "EndingMemorialToggle",
            hasNotice: true,
            padH: 12,
            padV: 5,
            fontSize: ShopTheme.TextSm,
            minWidth: 112,
            minHeight: 34,
            iconSize: 14f,
            tooltip: "查看留念库");
        _memorialToggle.Pressed += () =>
        {
            Sfx.Play(SfxId.Paper);
            SetDrawersExpanded(_epilogueExpanded, !_memorialExpanded);
        };
        _drawerToggleRow.AddChild(_memorialToggle);

        _drawerScroll = new ScrollContainer
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        bodyVBox.AddChild(_drawerScroll);

        var drawerPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        drawerPad.AddThemeConstantOverride("margin_right", 6);
        _drawerScroll.AddChild(drawerPad);

        _drawerBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _drawerBox.AddThemeConstantOverride("separation", 10);
        drawerPad.AddChild(_drawerBox);

        _epilogueDrawer = new PanelContainer
        {
            Name = "EndingEpilogueDrawer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _epilogueDrawer.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageSurface, ShopTheme.StageRule, 14, 10, 10, 14, 1, ShopTheme.RadiusSmall));
        _drawerBox.AddChild(_epilogueDrawer);

        _epilogueList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _epilogueList.AddThemeConstantOverride("separation", 7);
        _epilogueDrawer.AddChild(_epilogueList);

        _memorialSection = new PanelContainer
        {
            Name = "EndingMemorialSection",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _memorialSection.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageSurface, ShopTheme.StageRule, 14, 10, 10, 14, 1, ShopTheme.RadiusSmall));
        _drawerBox.AddChild(_memorialSection);

        var memInner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        memInner.AddThemeConstantOverride("separation", 8);
        _memorialSection.AddChild(memInner);

        var (memHeaderRow, _, _) = ShopIcons.IconMetricChip(
            ShopIconKind.Memorial,
            "留念库",
            fontSize: 14,
            iconColor: ShopTheme.StageInkBrass,
            textColor: ShopTheme.StageInk,
            iconSize: 14f);
        memHeaderRow.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        memInner.AddChild(memHeaderRow);

        _memorialStrip = new HFlowContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _memorialStrip.AddThemeConstantOverride("h_separation", 14);
        _memorialStrip.AddThemeConstantOverride("v_separation", 8);
        memInner.AddChild(_memorialStrip);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(footerRow);

        var settingsBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Settings,
            "设置",
            "SettingsButton",
            stamp: false,
            hasNotice: true,
            padH: 14,
            padV: 8,
            fontSize: 16,
            minWidth: 104,
            minHeight: 40,
            iconSize: 16f);
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        footerRow.AddChild(settingsBtn);

        _loadSlotsBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Load,
            "读档",
            "LoadSlotsButton",
            stamp: false,
            hasNotice: true,
            padH: 14,
            padV: 8,
            fontSize: 16,
            minWidth: 104,
            minHeight: 40,
            iconSize: 16f);
        _loadSlotsBtn.Pressed += () => OpenLoadSlotsRequested?.Invoke();
        footerRow.AddChild(_loadSlotsBtn);

        _quickLoadBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Continue,
            "快读",
            "EndingQuickLoadButton",
            stamp: false,
            hasNotice: false,
            padH: 14,
            padV: 8,
            fontSize: 16,
            minWidth: 104,
            minHeight: 40,
            iconSize: 16f);
        _quickLoadBtn.Disabled = true;
        _quickLoadBtn.Pressed += () => QuickLoadRequested?.Invoke();
        footerRow.AddChild(_quickLoadBtn);

        footerRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var backBtn = ShopIcons.CreateActionButton(
            ShopIconKind.OpenDoor,
            "返回标题",
            "EndingReturnTitleButton",
            stamp: true,
            padH: 16,
            padV: 8,
            fontSize: 15,
            minWidth: 148,
            minHeight: 40,
            iconSize: 16f);
        backBtn.Pressed += () =>
        {
            Sfx.Play(SfxId.UiClick);
            ReturnToTitleRequested?.Invoke();
        };
        footerRow.AddChild(backBtn);

        Resized += UpdateDrawerLayout;
        VisibilityChanged += () =>
        {
            if (!Visible) TryCollapseDrawers();
        };
    }

    public void SetCanLoadSlots(bool canLoad, string? quickLoadTooltip = null)
    {
        if (_loadSlotsBtn is not null)
        {
            _loadSlotsBtn.Disabled = !canLoad;
            _loadSlotsBtn.ApplyStageStyle(active: false, hasNotice: canLoad, padH: 14, padV: 8, fontSize: 16);
        }

        if (_quickLoadBtn is not null)
        {
            bool canQuickLoad = !string.IsNullOrWhiteSpace(quickLoadTooltip);
            _quickLoadBtn.Disabled = !canQuickLoad;
            _quickLoadBtn.TooltipText = quickLoadTooltip ?? string.Empty;
            _quickLoadBtn.ApplyStageStyle(active: false, hasNotice: canQuickLoad, padH: 14, padV: 8, fontSize: 16);
        }
    }

    public bool TryCollapseDrawers()
    {
        if (!_epilogueExpanded && !_memorialExpanded) return false;
        SetDrawersExpanded(epilogueExpanded: false, memorialExpanded: false);
        return true;
    }

    private void SetDrawersExpanded(bool epilogueExpanded, bool memorialExpanded)
    {
        _epilogueExpanded = epilogueExpanded && _epilogueCount > 0;
        _memorialExpanded = memorialExpanded && _memorialCount > 0;

        if (_epilogueDrawer is not null) _epilogueDrawer.Visible = _epilogueExpanded;
        if (_memorialSection is not null) _memorialSection.Visible = _memorialExpanded;

        if (_epilogueToggle is not null)
        {
            _epilogueToggle.IconKind = _epilogueExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _epilogueToggle.Text = _epilogueCount > 0 ? $"街坊近况 ({_epilogueCount})" : "街坊近况";
            _epilogueToggle.TooltipText = _epilogueExpanded ? "收起街坊近况" : "查看街坊近况";
            _epilogueToggle.ApplyStageStyle(active: _epilogueExpanded, hasNotice: true, padH: 12, padV: 5, fontSize: ShopTheme.TextSm);
        }

        if (_memorialToggle is not null)
        {
            _memorialToggle.IconKind = _memorialExpanded ? ShopIconKind.ChevronDown : ShopIconKind.Memorial;
            _memorialToggle.Text = _memorialCount > 0 ? $"留念库 ({_memorialCount})" : "留念库";
            _memorialToggle.TooltipText = _memorialExpanded ? "收起留念库" : "查看留念库";
            _memorialToggle.ApplyStageStyle(active: _memorialExpanded, hasNotice: true, padH: 12, padV: 5, fontSize: ShopTheme.TextSm);
        }

        UpdateDrawerLayout();
        if (IsInsideTree())
        {
            Callable.From(UpdateDrawerLayout).CallDeferred();
        }
    }

    private void UpdateDrawerLayout()
    {
        if (_drawerScroll is null || _drawerBox is null || _vbox is null) return;
        bool anyOpen = _epilogueExpanded || _memorialExpanded;
        if (!anyOpen)
        {
            _drawerScroll.Visible = false;
            _drawerScroll.CustomMinimumSize = Vector2.Zero;
            _drawerScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
            _card?.ResetSize();
            return;
        }

        _drawerScroll.Visible = true;
        float contentH = MathF.Max(40f, _drawerBox.GetCombinedMinimumSize().Y);
        float viewportH = GetViewportRect().Size.Y;
        if (viewportH <= 0f) viewportH = 720f;
        float chromeH = MathF.Max(310f, _vbox.GetCombinedMinimumSize().Y - _drawerScroll.GetCombinedMinimumSize().Y);
        // Subtract _card vertical padding (24 + 22 = 46px) plus 40px viewport margin => 86px total.
        float maxH = MathF.Max(140f, viewportH - 86f - chromeH);
        _drawerScroll.CustomMinimumSize = new Vector2(0, MathF.Min(contentH, maxH));
        _drawerScroll.VerticalScrollMode = contentH > maxH
            ? ScrollContainer.ScrollMode.Auto
            : ScrollContainer.ScrollMode.Disabled;
        _card?.ResetSize();
    }

    public void ShowEnding(GameSession session)
    {
        var st = session.State;
        int totalTrades = st.LedgerHistory.Sum(l => l.TradesCompleted);

        ShopTheme.ClearChildrenImmediate(_statsRow);
        ShopTheme.ClearChildrenImmediate(_epilogueList);
        ShopTheme.ClearChildrenImmediate(_memorialStrip);

        var endingDangerColor = new Color("E06B58");
        AddStatCell(_statsRow, ShopIconKind.Calendar, "经营天数", $"第 {st.Day} 日", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, ShopIconKind.Coin, "账面结余", ShopTheme.FormatMoney(st.Cash), st.Cash < 0 ? endingDangerColor : ShopTheme.StageInkBrass);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, ShopIconKind.Ledger, "累计成交", $"{totalTrades} 笔", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, ShopIconKind.Memorial, "留念库", $"{st.MemorialItems.Count} 件", ShopTheme.StageInk);

        var presentation = session.BuildEndingPresentation();
        _titleLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
        _leadLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
        _bankruptcyNoteLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
        _titleLabel.Text = presentation.Title;

        ApplyEndingGrade(st.Phase == GamePhase.Bankruptcy);

        if (st.Phase == GamePhase.Bankruptcy)
        {
            _titleLabel.AddThemeColorOverride("font_color", endingDangerColor);
            _leadLabel.Visible = !string.IsNullOrWhiteSpace(presentation.LeadParagraph);
            _leadLabel.Text = presentation.LeadParagraph;
            _leadLabel.AddThemeFontSizeOverride("font_size", 18);

            var bankNote = string.Join("\n", presentation.Notes.Where(n => !string.IsNullOrWhiteSpace(n)));
            _bankruptcyNoteLabel.Text = bankNote;
            _bankruptcyNoteLabel.Visible = !string.IsNullOrWhiteSpace(bankNote);

            _epilogueCount = 0;
            _memorialCount = 0;
            _drawerToggleRow.Visible = false;
            _epilogueToggle.Visible = false;
            _memorialToggle.Visible = false;
            SetDrawersExpanded(false, false);
        }
        else
        {
            _titleLabel.AddThemeColorOverride("font_color", ShopTheme.StageInk);
            _leadLabel.Visible = !string.IsNullOrWhiteSpace(presentation.LeadParagraph);
            _leadLabel.Text = presentation.LeadParagraph;
            _leadLabel.AddThemeFontSizeOverride("font_size", 17);
            _bankruptcyNoteLabel.Visible = false;
            _bankruptcyNoteLabel.Text = string.Empty;

            foreach (var line in presentation.Notes)
            {
                AddParagraph(line, new Color("E4DACB"), ShopTheme.TextSm);
            }
            _epilogueCount = presentation.Notes.Count;

            var memorials = session.GetMemorialItems();
            _memorialCount = memorials.Count;
            foreach (var entry in memorials)
            {
                var def = session.Data.GetItem(entry.ItemId);
                var name = def?.Name ?? entry.ItemId;

                var itemRow = new HBoxContainer();
                itemRow.AddThemeConstantOverride("separation", 8);
                itemRow.AddChild(ShopTheme.MakeItemIconWidget(entry.ItemId, name, 36, isMemorial: true, onDarkSurface: true));

                var lbl = ShopTheme.MakeLabel(name, 14, ShopTheme.StageInk);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                itemRow.AddChild(lbl);

                _memorialStrip.AddChild(itemRow);
            }

            _epilogueToggle.Visible = _epilogueCount > 0;
            _memorialToggle.Visible = _memorialCount > 0;
            _drawerToggleRow.Visible = _epilogueCount > 0 || _memorialCount > 0;
            SetDrawersExpanded(false, false);
        }
    }

    private static void AddStatCell(HBoxContainer parent, ShopIconKind icon, string key, string val, Color valColor)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 2);
        var (chipRow, _, _) = ShopIcons.IconMetricChip(
            icon,
            key,
            fontSize: 12,
            iconColor: ShopTheme.StageInkMuted,
            textColor: ShopTheme.StageInkMuted,
            iconSize: 14f);
        chipRow.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        col.AddChild(chipRow);
        col.AddChild(ShopTheme.MakeHeading(val, 20, valColor));
        parent.AddChild(col);
    }

    private void AddParagraph(string text, Color color, int fontSize)
    {
        var lbl = ShopTheme.MakeLabel(text, fontSize, color, ShopTheme.FontNarrative);
        lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        lbl.AddThemeConstantOverride("line_spacing", 3);
        _epilogueList.AddChild(lbl);
    }
}
