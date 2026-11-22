using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class TitleView : Control
{
    public event Action? StartNewRequested;
    public event Action? ContinueRequested;
    public event Action? QuitRequested;

    private Button _continueBtn = null!;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.BgCream };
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
                Color = ShopTheme.DuskVeil,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(veil);
            ShopTheme.FillParent(veil);
        }

        var center = new CenterContainer();
        AddChild(center);
        ShopTheme.FillParent(center);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(560, 0)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.BgPaperTranslucent, ShopTheme.WoodDark, 3, 16, 36, withShadow: true));
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 16);
        card.AddChild(vbox);

        var badge = ShopTheme.MakeTitleLabel("1995 · 青山镇老街", 16, ShopTheme.Terracotta);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(badge);

        var title = ShopTheme.MakeTitleLabel("守望小铺", 48, ShopTheme.WoodDark);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(title);

        var subtitle = new Label
        {
            Text = "代父守店二十日 · 固定价收售 · 街坊委托 · 市井人情",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        subtitle.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
        vbox.AddChild(subtitle);

        vbox.AddChild(new HSeparator());

        var newBtn = new Button
        {
            Text = "推门开店 (开始新游戏)",
            CustomMinimumSize = new Vector2(0, 50)
        };
        ShopTheme.StylePrimaryButton(newBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
        newBtn.Pressed += () => StartNewRequested?.Invoke();
        vbox.AddChild(newBtn);

        _continueBtn = new Button
        {
            Text = "翻开旧账本 (继续存档)",
            CustomMinimumSize = new Vector2(0, 46)
        };
        ShopTheme.StylePrimaryButton(_continueBtn, ShopTheme.SageGreen, ShopTheme.SageGreenHover);
        _continueBtn.Pressed += () => ContinueRequested?.Invoke();
        vbox.AddChild(_continueBtn);

        var quitBtn = new Button
        {
            Text = "合上店门 (退出)",
            CustomMinimumSize = new Vector2(0, 42)
        };
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        vbox.AddChild(quitBtn);
    }

    public void SetCanContinue(bool canContinue)
    {
        if (_continueBtn is not null)
        {
            _continueBtn.Disabled = !canContinue;
        }
    }
}
