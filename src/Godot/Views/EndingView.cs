using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class EndingView : Control
{
    public event Action? ReturnToTitleRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenLoadSlotsRequested;

    private Label _titleLabel = null!;
    private HBoxContainer _statsRow = null!;
    private VBoxContainer _epilogueList = null!;
    private VBoxContainer _memorialSection = null!;
    private HFlowContainer _memorialStrip = null!;
    private Button _loadSlotsBtn = null!;
    private TextureRect? _bgArt;
    private ColorRect? _bgGrade;
    private ColorRect? _bgShade;
    private TextureRect? _lampGlow;
    private static Texture2D? _lampGlowTexture;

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
                StretchMode = TextureRect.StretchModeEnum.Scale,
                AnchorLeft = 0f,
                AnchorTop = 0f,
                AnchorRight = 0f,
                AnchorBottom = 0f,
                OffsetLeft = 380f,
                OffsetTop = -180f,
                OffsetRight = 920f,
                OffsetBottom = 360f,
                MouseFilter = MouseFilterEnum.Ignore
            };
            _lampGlow.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            AddChild(_lampGlow);
            ShopTheme.FillParent(_lampGlow);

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
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        card.AddChild(vbox);

        _titleLabel = ShopTheme.MakeHeading("", 28, ShopTheme.StageInk);
        vbox.AddChild(_titleLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _statsRow = new HBoxContainer();
        _statsRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(_statsRow);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var bodyVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyVBox.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(bodyVBox);

        _epilogueList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _epilogueList.AddThemeConstantOverride("separation", 7);
        bodyVBox.AddChild(_epilogueList);

        _memorialSection = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _memorialSection.AddThemeConstantOverride("separation", 8);
        bodyVBox.AddChild(_memorialSection);

        _memorialSection.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _memorialSection.AddChild(ShopTheme.MakeLabel("店墙留念", 14, ShopTheme.StageInkMuted));

        _memorialStrip = new HFlowContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _memorialStrip.AddThemeConstantOverride("h_separation", 14);
        _memorialStrip.AddThemeConstantOverride("v_separation", 8);
        _memorialSection.AddChild(_memorialStrip);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var footerRow = new HBoxContainer();
        footerRow.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(footerRow);

        var settingsBtn = new Button
        {
            Name = "SettingsButton",
            Text = "设置",
            CustomMinimumSize = new Vector2(88, 40),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(settingsBtn, active: false, hasNotice: true, padH: 14, padV: 8, fontSize: 16);
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        footerRow.AddChild(settingsBtn);

        _loadSlotsBtn = new Button
        {
            Name = "LoadSlotsButton",
            Text = "读档",
            CustomMinimumSize = new Vector2(88, 40),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_loadSlotsBtn, active: false, hasNotice: true, padH: 14, padV: 8, fontSize: 16);
        _loadSlotsBtn.Pressed += () => OpenLoadSlotsRequested?.Invoke();
        footerRow.AddChild(_loadSlotsBtn);

        footerRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var backBtn = new Button
        {
            Text = "返回标题",
            CustomMinimumSize = new Vector2(148, 40)
        };
        ShopTheme.StyleStampButton(backBtn, 16, 8, 15);
        backBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        footerRow.AddChild(backBtn);
    }

    public void SetCanLoadSlots(bool canLoad)
    {
        if (_loadSlotsBtn is null) return;
        _loadSlotsBtn.Disabled = !canLoad;
        ShopTheme.StyleStageButton(_loadSlotsBtn, active: false, hasNotice: canLoad, padH: 14, padV: 8, fontSize: 16);
    }

    public void ShowEnding(GameSession session)
    {
        var st = session.State;
        int totalTrades = st.LedgerHistory.Sum(l => l.TradesCompleted);

        ShopTheme.ClearChildrenImmediate(_statsRow);
        ShopTheme.ClearChildrenImmediate(_epilogueList);
        ShopTheme.ClearChildrenImmediate(_memorialStrip);

        AddStatCell(_statsRow, "经营天数", $"第 {st.Day} 日", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "账面结余", ShopTheme.FormatMoney(st.Cash), st.Cash < 0 ? new Color("E06B58") : ShopTheme.StageInkBrass);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "累计成交", $"{totalTrades} 笔", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "店墙留念", $"{st.MemorialItems.Count} 件", ShopTheme.StageInk);

        var presentation = session.BuildEndingPresentation();
        _titleLabel.Text = presentation.Title;

        ApplyEndingGrade(st.Phase == GamePhase.Bankruptcy);

        if (st.Phase == GamePhase.Bankruptcy)
        {
            _titleLabel.AddThemeColorOverride("font_color", new Color("E06B58"));

            if (!string.IsNullOrWhiteSpace(presentation.LeadParagraph))
            {
                AddParagraph(presentation.LeadParagraph, ShopTheme.StageInk, 18);
            }
            foreach (var line in presentation.Notes)
            {
                AddParagraph(line, ShopTheme.StageInkMuted, 16);
            }
            _memorialSection.Visible = false;
        }
        else
        {
            _titleLabel.AddThemeColorOverride("font_color", ShopTheme.StageInk);

            if (!string.IsNullOrWhiteSpace(presentation.LeadParagraph))
            {
                AddParagraph(presentation.LeadParagraph, ShopTheme.StageInk, 17);
            }
            foreach (var line in presentation.Notes)
            {
                AddParagraph(line, ShopTheme.StageInkMuted, 15);
            }

            var memorials = session.GetMemorialItems();
            _memorialSection.Visible = memorials.Count > 0;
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
        }
    }

    private static void AddStatCell(HBoxContainer parent, string key, string val, Color valColor)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 2);
        col.AddChild(ShopTheme.MakeLabel(key, 12, ShopTheme.StageInkMuted));
        col.AddChild(ShopTheme.MakeHeading(val, 20, valColor));
        parent.AddChild(col);
    }

    private void AddParagraph(string text, Color color, int fontSize)
    {
        var lbl = ShopTheme.MakeLabel(text, fontSize, color);
        lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        lbl.AddThemeConstantOverride("line_spacing", 5);
        _epilogueList.AddChild(lbl);
    }
}
