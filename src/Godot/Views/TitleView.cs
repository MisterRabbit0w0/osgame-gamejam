using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class TitleView : Control
{
    public event Action? StartNewRequested;
    public event Action? ContinueRequested;
    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;

    private Button _continueBtn = null!;
    private Label _continueMetaLabel = null!;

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
        var sub = ShopTheme.MakeLabel("青山镇 · 一九九五年", 13, ShopTheme.StageInkMuted);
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
            Text = "继续",
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left
        };
        ShopTheme.StyleStageButton(_continueBtn, active: false, hasNotice: true, padH: 16, padV: 8, fontSize: 16);
        _continueBtn.Pressed += () => ContinueRequested?.Invoke();
        menuCol.AddChild(_continueBtn);

        _continueMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _continueMetaLabel.AnchorLeft = 1f;
        _continueMetaLabel.AnchorRight = 1f;
        _continueMetaLabel.AnchorTop = 0f;
        _continueMetaLabel.AnchorBottom = 1f;
        _continueMetaLabel.OffsetLeft = -160;
        _continueMetaLabel.OffsetRight = -16;
        _continueMetaLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _continueMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        _continueMetaLabel.MouseFilter = MouseFilterEnum.Ignore;
        _continueBtn.AddChild(_continueMetaLabel);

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

    public void SetCanContinue(bool canContinue, string? saveSummary = null)
    {
        if (_continueBtn is null) return;
        _continueBtn.Disabled = !canContinue;
        ShopTheme.StyleStageButton(_continueBtn, active: false, hasNotice: canContinue, padH: 16, padV: 8, fontSize: 16);
        _continueMetaLabel.Text = canContinue && !string.IsNullOrWhiteSpace(saveSummary)
            ? saveSummary
            : string.Empty;
    }
}
