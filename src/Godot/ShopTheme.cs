using Godot;

namespace Shopkeeper.GodotUI;

public static class ShopTheme
{
    // Warm 1990s rural shop palette
    public static readonly Color BgCream = new("F4E8D2");
    public static readonly Color BgPaper = new("FFF8EB");
    public static readonly Color BgPaperTranslucent = new(1.0f, 0.973f, 0.922f, 0.91f);
    public static readonly Color StageCardBg = new(1.0f, 0.973f, 0.922f, 0.93f);
    public static readonly Color LeftStageBg = new(0.933f, 0.859f, 0.749f, 0.90f);
    public static readonly Color HudWoodBg = new(0.357f, 0.227f, 0.161f, 0.95f);
    public static readonly Color FooterBg = new(0.910f, 0.843f, 0.737f, 0.93f);
    public static readonly Color IconSlotBg = new("FBF2E1");
    public static readonly Color WarmVeil = new(0.957f, 0.910f, 0.824f, 0.42f);
    public static readonly Color DuskVeil = new(0.18f, 0.11f, 0.06f, 0.28f);

    public static readonly Color WoodDark = new("5B3A29");
    public static readonly Color WoodMid = new("8C5B3C");
    public static readonly Color WoodLight = new("C99B6B");
    public static readonly Color Terracotta = new("B85038");
    public static readonly Color TerracottaHover = new("CF6045");
    public static readonly Color SageGreen = new("4F7A5A");
    public static readonly Color SageGreenHover = new("61916D");
    public static readonly Color InkDark = new("35241B");
    public static readonly Color InkMuted = new("6E5544");
    public static readonly Color GoldAccent = new("D49A3A");

    public static Theme BuildTheme()
    {
        var theme = new Theme();

        var font = new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "sans-serif" }
        };
        theme.DefaultFont = font;
        theme.DefaultFontSize = 18;

        theme.SetColor("font_color", "Label", InkDark);
        theme.SetColor("default_color", "RichTextLabel", InkDark);

        theme.SetStylebox("panel", "PanelContainer", MakePanel(BgPaper, WoodLight, 2, 10, 14));
        theme.SetStylebox("normal", "Button", MakeButton(WoodMid, WoodDark, 8));
        theme.SetStylebox("hover", "Button", MakeButton(WoodLight, WoodDark, 8));
        theme.SetStylebox("pressed", "Button", MakeButton(WoodDark, WoodDark, 8));
        theme.SetStylebox("disabled", "Button", MakeButton(new Color("B9AA99"), new Color("968879"), 8));
        theme.SetColor("font_color", "Button", Colors.White);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", BgPaper);
        theme.SetColor("font_disabled_color", "Button", new Color("ECE5DA"));

        return theme;
    }

    public static StyleBoxFlat MakePanel(
        Color bg,
        Color border,
        int borderWidth = 2,
        int radius = 10,
        int padding = 14,
        bool withShadow = false)
    {
        var style = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = padding,
            ContentMarginRight = padding,
            ContentMarginTop = padding,
            ContentMarginBottom = padding
        };

        if (withShadow)
        {
            style.ShadowColor = new Color(0.18f, 0.11f, 0.06f, 0.22f);
            style.ShadowSize = 8;
            style.ShadowOffset = new Vector2(0, 3);
        }

        return style;
    }

    public static StyleBoxFlat MakeButton(Color bg, Color border, int radius = 8)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7
        };
    }

    public static void StylePrimaryButton(Button btn, Color? normal = null, Color? hover = null)
    {
        var n = normal ?? Terracotta;
        var h = hover ?? TerracottaHover;
        btn.AddThemeStyleboxOverride("normal", MakeButton(n, WoodDark));
        btn.AddThemeStyleboxOverride("hover", MakeButton(h, WoodDark));
        btn.AddThemeStyleboxOverride("pressed", MakeButton(WoodDark, WoodDark));
    }

    public static Label MakeTitleLabel(string text, int fontSize = 26, Color? color = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? WoodDark);
        return label;
    }

    public static PanelContainer MakeItemIconWidget(
        string itemId,
        string fallbackName,
        int iconSize = 56,
        bool isMemorial = false)
    {
        var borderColor = isMemorial ? GoldAccent : WoodLight;
        var pad = iconSize >= 64 ? 4 : 3;
        var radius = iconSize >= 64 ? 10 : 8;

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(iconSize + pad * 2, iconSize + pad * 2),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = fallbackName
        };
        frame.AddThemeStyleboxOverride("panel", MakePanel(IconSlotBg, borderColor, isMemorial ? 2 : 1, radius, pad));

        var texture = AssetCatalog.GetItemIcon(itemId);
        if (texture is not null)
        {
            var rect = new TextureRect
            {
                Texture = texture,
                CustomMinimumSize = new Vector2(iconSize, iconSize),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            frame.AddChild(rect);
        }
        else
        {
            var glyph = string.IsNullOrEmpty(fallbackName) ? "物" : fallbackName[..1];
            var fallback = MakeTitleLabel(glyph, Math.Max(16, iconSize / 2), isMemorial ? GoldAccent : WoodMid);
            fallback.HorizontalAlignment = HorizontalAlignment.Center;
            fallback.VerticalAlignment = VerticalAlignment.Center;
            fallback.CustomMinimumSize = new Vector2(iconSize, iconSize);
            frame.AddChild(fallback);
        }

        return frame;
    }

    public static void FillParent(Control control)
    {
        control.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        control.AnchorLeft = 0f;
        control.AnchorTop = 0f;
        control.AnchorRight = 1f;
        control.AnchorBottom = 1f;
        control.OffsetLeft = 0f;
        control.OffsetTop = 0f;
        control.OffsetRight = 0f;
        control.OffsetBottom = 0f;
    }

    public static Color PortraitColorForKey(string key)
    {
        return key switch
        {
            "oldman" => new Color("8F6F56"),
            "oldman_son" => new Color("5C6B78"),
            "neighbor_li" => new Color("6A586F"),
            "poor_zhou" => new Color("7D7463"),
            "collector" => new Color("B66D3E"),
            "reader_chen" => new Color("4D6E6B"),
            "town_aunt" => new Color("A86E56"),
            "town_uncle" => new Color("6C755A"),
            "town_granny" => new Color("6A7A8C"),
            "town_young" => new Color("5B8396"),
            _ => new Color("9B7653")
        };
    }
}
