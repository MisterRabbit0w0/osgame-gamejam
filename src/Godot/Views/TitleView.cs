using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class TitleView : Control
{
    public event Action? StartNewRequested;
    public event Action? ContinueRequested;
    public event Action? OpenLoadSlotsRequested;
    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;

    private Button _continueBtn = null!;
    private Label _continueMetaLabel = null!;
    private Button _loadSlotsBtn = null!;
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

        var newBtn = new Button
        {
            Text = "新游戏",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left
        };
        ShopTheme.StyleStampButton(newBtn, 16, 8, 16);
        newBtn.Pressed += () => StartNewRequested?.Invoke();
        menuCol.AddChild(newBtn);

        _continueBtn = new Button
        {
            Name = "ContinueButton",
            Text = "继续",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left,
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_continueBtn, active: false, hasNotice: true, padH: 16, padV: 8, fontSize: 16);
        _continueBtn.Pressed += () => ContinueRequested?.Invoke();
        menuCol.AddChild(_continueBtn);

        _continueMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _continueMetaLabel.AnchorLeft = 1f;
        _continueMetaLabel.AnchorRight = 1f;
        _continueMetaLabel.AnchorTop = 0f;
        _continueMetaLabel.AnchorBottom = 1f;
        _continueMetaLabel.OffsetLeft = -196;
        _continueMetaLabel.OffsetRight = -16;
        _continueMetaLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _continueMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        _continueMetaLabel.MouseFilter = MouseFilterEnum.Ignore;
        _continueBtn.AddChild(_continueMetaLabel);

        _loadSlotsBtn = new Button
        {
            Name = "LoadSlotsButton",
            Text = "读档",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left,
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_loadSlotsBtn, active: false, hasNotice: true, padH: 16, padV: 8, fontSize: 16);
        _loadSlotsBtn.Pressed += () => OpenLoadSlotsRequested?.Invoke();
        menuCol.AddChild(_loadSlotsBtn);

        _loadSlotsMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _loadSlotsMetaLabel.AnchorLeft = 1f;
        _loadSlotsMetaLabel.AnchorRight = 1f;
        _loadSlotsMetaLabel.AnchorTop = 0f;
        _loadSlotsMetaLabel.AnchorBottom = 1f;
        _loadSlotsMetaLabel.OffsetLeft = -120;
        _loadSlotsMetaLabel.OffsetRight = -16;
        _loadSlotsMetaLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _loadSlotsMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        _loadSlotsMetaLabel.MouseFilter = MouseFilterEnum.Ignore;
        _loadSlotsBtn.AddChild(_loadSlotsMetaLabel);

        var settingsBtn = new Button
        {
            Name = "SettingsButton",
            Text = "设置",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left,
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(settingsBtn, active: false, hasNotice: true, padH: 16, padV: 8, fontSize: 16);
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        menuCol.AddChild(settingsBtn);

        var quitBtn = new Button
        {
            Text = "退出",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left
        };
        ShopTheme.StyleStageButton(quitBtn, active: false, hasNotice: false, padH: 16, padV: 8, fontSize: 16);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        menuCol.AddChild(quitBtn);
    }

    public void SetSaveState(bool canContinue, string? saveSummary, bool canOpenLoadSlots, int usableSaveCount)
    {
        if (_continueBtn is null) return;
        _continueBtn.Disabled = !canContinue;
        ShopTheme.StyleStageButton(_continueBtn, active: false, hasNotice: canContinue, padH: 16, padV: 8, fontSize: 16);
        _continueMetaLabel.Text = canContinue && !string.IsNullOrWhiteSpace(saveSummary)
            ? saveSummary
            : string.Empty;

        if (_loadSlotsBtn is null) return;
        _loadSlotsBtn.Disabled = !canOpenLoadSlots;
        ShopTheme.StyleStageButton(_loadSlotsBtn, active: false, hasNotice: canOpenLoadSlots, padH: 16, padV: 8, fontSize: 16);
        _loadSlotsMetaLabel.Text = usableSaveCount > 0 ? $"{usableSaveCount} 份" : string.Empty;
    }
}
