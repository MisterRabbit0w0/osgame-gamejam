using Godot;

namespace Shopkeeper.GodotUI;

public static class ShopTheme
{
    // Geometry tokens: crisp paper & timber edges, never bubbly app-card radii
    public const int RadiusPanel = 4;
    public const int RadiusSmall = 2;

    // Spatial lighting veils over shop illustration
    public static readonly Color MorningVeil = new(0.72f, 0.88f, 0.96f, 0.13f);
    public static readonly Color ClearVeil = new(0f, 0f, 0f, 0f);
    public static readonly Color DuskVeil = new(0.10f, 0.06f, 0.04f, 0.36f);

    // Type scale: 4 text steps + 2 display steps. No ad-hoc sizes.
    public const int TextXs = 12;   // metadata, prices on grid cells
    public const int TextSm = 14;   // body secondary, buttons
    public const int TextMd = 16;   // body primary
    public const int TextLg = 20;   // headings, HUD figures
    public const int DisplayXl = 24; // prices, key figures
    public const int DisplayXxl = 28; // panel titles, mastheads

    // Primary Brand Accent: 1990s general-store cinnabar stamp ink (One Accent, One Voice)
    public static readonly Color StampRed = new("A63A28");
    public static readonly Color StampRedHover = new("BC4633");
    public static readonly Color StampRedPressed = new("7E2A1C");

    // Stage chrome: light paper and timber surfaces; dark lacquer is reserved for AVG dialogue and title wordmarks
    public static readonly Color StageBg = new("F6EFE2");
    public static readonly Color StageBarBg = new("F1E8D7");
    public static readonly Color StageSurface = new("EDE1CC");
    public static readonly Color StageHover = new("E2D2B7");
    public static readonly Color StageDisabled = new("E8E0D2");
    public static readonly Color StageRule = new("C9B89C");
    public static readonly Color StageRuleStrong = new("9E886B");
    public static readonly Color StageInk = new("261B14");
    public static readonly Color StageInkMuted = new("615040");
    public static readonly Color StageInkBrass = new("754D1E");
    public static readonly Color NameplateText = new("F4EEE3");
    public static readonly Color NameplateGold = new("E7C88F");

    // Countertop Paper & Ledger Surfaces (Morning sheets, Counter trade slip, Workbench, Settlement)
    public static readonly Color PaperBg = new("F6EFE2");
    public static readonly Color PaperSubtle = new("ECE2D0");
    public static readonly Color PaperHover = new("E2D4BE");
    public static readonly Color PaperDisabled = new("E5DCCB");
    public static readonly Color IconTileBg = new("F7EEDB");
    public static readonly Color PaperRule = new("D5C6AE");
    public static readonly Color PaperRuleStrong = new("9E886B");
    public static readonly Color Ink = new("261B14");
    public static readonly Color InkSecondary = new("594739");
    public static readonly Color InkMuted = new("615040");

    // Restrained numeric polarity inks (used on figures/states only, never as rainbow pill backgrounds)
    public static readonly Color PineInk = new("355E42");
    public static readonly Color DangerInk = new("96281C");

    // Tactile grid & drag-drop feedback colors (warm 90s shop palette)
    public static readonly Color GridBoardBg = new("EDE2CE");
    public static readonly Color GridCellEmpty = new("F7F0E1");
    public static readonly Color GridCellBorder = new("CBBB9F");
    public static readonly Color CounterRecessBg = new("E7DAC4");
    public static readonly Color CounterRecessBorder = new("8E7557");
    public static readonly Color DropValidFill = new(0.22f, 0.58f, 0.34f, 0.36f);
    public static readonly Color DropValidBorder = new(0.36f, 0.82f, 0.48f, 0.95f);
    public static readonly Color DropInvalidFill = new(0.76f, 0.22f, 0.16f, 0.38f);
    public static readonly Color DropInvalidBorder = new(0.95f, 0.36f, 0.28f, 0.95f);
    public static readonly Color DropSwapFill = new(0.85f, 0.69f, 0.42f, 0.28f);
    public static readonly Color DropSwapBorder = new("D9B06A");

    private static FontFile? _fontRegular;
    private static FontFile? _fontSemibold;
    private static FontFile? _fontSerif;
    private static FontFile? _dialogueFontRegular;
    private static FontFile? _dialogueFontMedium;
    private static FontFile? _settlementTitleFont;
    private static Texture2D? _sliderGrabberNormal;
    private static Texture2D? _sliderGrabberHighlight;
    private static Texture2D? _sliderGrabberDisabled;

    public static FontFile FontRegular => _fontRegular ??=
        GD.Load<FontFile>("res://assets/fonts/SourceHanSansCN-Regular.otf");

    public static FontFile FontSemibold => _fontSemibold ??=
        GD.Load<FontFile>("res://assets/fonts/SourceHanSansCN-Medium.otf");

    // Serif for "printed matter": newspaper, letters, diary, narration. UI chrome stays sans.
    public static FontFile FontSerif => _fontSerif ??=
        GD.Load<FontFile>("res://assets/fonts/SourceHanSerifCN-Regular.otf");

    public static FontFile DialogueFontRegular => _dialogueFontRegular ??=
        GD.Load<FontFile>("res://assets/fonts/SourceHanSansCN-Regular.otf");

    public static FontFile DialogueFontMedium => _dialogueFontMedium ??=
        GD.Load<FontFile>("res://assets/fonts/SourceHanSansCN-Medium.otf");

    // WenYuan Rounded SC v1.110 Medium, subset to the settlement title and day digits.
    public static FontFile SettlementTitleFont => _settlementTitleFont ??=
        GD.Load<FontFile>("res://assets/fonts/ShopkeeperRounded-Medium.otf");

    public static Theme BuildTheme()
    {
        var theme = new Theme
        {
            DefaultFont = FontRegular,
            DefaultFontSize = 17
        };

        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        theme.SetStylebox("panel", "PanelContainer", MakePanel(PaperBg, PaperRuleStrong, 1, RadiusPanel, 14));
        theme.SetStylebox("normal", "Button", MakeBox(PaperSubtle, PaperRuleStrong, RadiusSmall, 12, 6, 1));
        theme.SetStylebox("hover", "Button", MakeBox(PaperHover, InkSecondary, RadiusSmall, 12, 6, 1));
        theme.SetStylebox("pressed", "Button", MakeBox(PaperRule, Ink, RadiusSmall, 12, 6, 1));
        theme.SetStylebox("focus", "Button", MakeBox(PaperHover, StampRed, RadiusSmall, 12, 6, 1));
        theme.SetStylebox("disabled", "Button", MakeBox(PaperDisabled, PaperRule, RadiusSmall, 12, 6, 1));

        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Ink);
        theme.SetColor("font_pressed_color", "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", InkMuted);

        var sepStyle = new StyleBoxLine
        {
            Color = PaperRule,
            Thickness = 1,
            GrowBegin = 0,
            GrowEnd = 0
        };
        theme.SetStylebox("separator", "HSeparator", sepStyle);
        theme.SetConstant("separation", "HSeparator", 6);

        var vSepStyle = new StyleBoxLine
        {
            Color = PaperRule,
            Thickness = 1,
            Vertical = true,
            GrowBegin = 0,
            GrowEnd = 0
        };
        theme.SetStylebox("separator", "VSeparator", vSepStyle);
        theme.SetConstant("separation", "VSeparator", 8);

        return theme;
    }

    public static StyleBoxFlat MakePanel(
        Color bg,
        Color border,
        int borderWidth = 1,
        int radius = RadiusPanel,
        int padding = 14,
        bool withShadow = false)
    {
        return MakePanelPadding(bg, border, padding, padding, padding, padding, borderWidth, radius, withShadow);
    }

    public static StyleBoxFlat MakePanelPadding(
        Color bg,
        Color border,
        int padH,
        int padTop,
        int padBottom,
        int padRight = -1,
        int borderWidth = 1,
        int radius = RadiusPanel,
        bool withShadow = false)
    {
        int right = padRight >= 0 ? padRight : padH;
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
            ContentMarginLeft = padH,
            ContentMarginRight = right,
            ContentMarginTop = padTop,
            ContentMarginBottom = padBottom
        };

        if (withShadow)
        {
            // Tight, colorless contact shadow for floating sheets — never a diffuse room-sized fog
            style.ShadowColor = new Color(0f, 0f, 0f, 0.22f);
            style.ShadowSize = 4;
            style.ShadowOffset = new Vector2(0, 2);
        }

        return style;
    }

    public static StyleBoxFlat MakeBottomBorderBox(Color bg, Color bottomBorder, int padH, int padV, int borderBottom = 1)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = bottomBorder,
            BorderWidthBottom = borderBottom,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV
        };
    }

    // AVG dialogue window: theme paper at 80% opacity so the shop scene breathes through the text.
    public static Color AvgWindowInk => StageBg;
    public const float AvgWindowAlpha = 0.80f;

    public static StyleBoxFlat MakeAvgWindowStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(StageBg.R, StageBg.G, StageBg.B, AvgWindowAlpha),
            BorderColor = StageRuleStrong,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = RadiusPanel,
            CornerRadiusTopRight = RadiusPanel,
            CornerRadiusBottomLeft = RadiusPanel,
            CornerRadiusBottomRight = RadiusPanel,
            ContentMarginLeft = 30,
            ContentMarginRight = 30,
            ContentMarginTop = 24,
            ContentMarginBottom = 16,
            ShadowColor = new Color(0.10f, 0.06f, 0.03f, 0.30f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 3)
        };
    }

    public static StyleBoxFlat MakeAvgNameplateStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.145f, 0.098f, 0.072f, 0.98f),
            BorderColor = StageRuleStrong,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = RadiusSmall,
            CornerRadiusTopRight = RadiusSmall,
            CornerRadiusBottomLeft = RadiusSmall,
            CornerRadiusBottomRight = RadiusSmall,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 5,
            ContentMarginBottom = 5
        };
    }

    public static StyleBoxFlat MakeBox(
        Color bg,
        Color border,
        int radius = RadiusSmall,
        int padH = 12,
        int padV = 6,
        int borderWidth = 1)
    {
        return new StyleBoxFlat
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
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV
        };
    }

    public static void StyleStampButton(Button btn, int padH = 14, int padV = 6, int fontSize = 15)
    {
        btn.AddThemeFontOverride("font", FontSemibold);
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeStyleboxOverride("normal", MakeBox(StampRed, StampRedPressed, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("hover", MakeBox(StampRedHover, StageInkBrass, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("pressed", MakeBox(StampRedPressed, StageInkBrass, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("focus", MakeBox(StampRedHover, StageInkBrass, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("disabled", MakeBox(PaperDisabled, PaperRule, RadiusSmall, padH, padV, 1));
        btn.AddThemeColorOverride("font_color", Colors.White);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", Colors.White);
        btn.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        btn.AddThemeColorOverride("font_disabled_color", InkMuted);
    }

    public static void StylePaperButton(Button btn, int padH = 12, int padV = 6, int fontSize = 14)
    {
        btn.AddThemeFontOverride("font", FontRegular);
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeStyleboxOverride("normal", MakeBox(PaperSubtle, PaperRuleStrong, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("hover", MakeBox(PaperHover, InkSecondary, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("pressed", MakeBox(PaperRule, Ink, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("focus", MakeBox(PaperHover, StampRed, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("disabled", MakeBox(PaperDisabled, PaperRule, RadiusSmall, padH, padV, 1));
        btn.AddThemeColorOverride("font_color", Ink);
        btn.AddThemeColorOverride("font_hover_color", Ink);
        btn.AddThemeColorOverride("font_pressed_color", Ink);
        btn.AddThemeColorOverride("font_hover_pressed_color", Ink);
        btn.AddThemeColorOverride("font_disabled_color", InkMuted);
    }

    public static void StyleStageButton(
        Button btn,
        bool active = false,
        bool hasNotice = false,
        int padH = 10,
        int padV = 4,
        int fontSize = 13,
        Font? font = null)
    {
        var bg = active ? StampRed : StageSurface;
        var hoverBg = active ? StampRedHover : StageHover;
        var border = active ? StageInkBrass : (hasNotice ? StageRuleStrong : StageRule);

        btn.AddThemeFontOverride("font", font ?? (active ? FontSemibold : FontRegular));
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeStyleboxOverride("normal", MakeBox(bg, border, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("hover", MakeBox(hoverBg, StageRuleStrong, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("pressed", MakeBox(StampRedPressed, StageRuleStrong, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("focus", MakeBox(hoverBg, StageRuleStrong, RadiusSmall, padH, padV, 1));
        btn.AddThemeStyleboxOverride("disabled", MakeBox(StageDisabled, new Color(0.32f, 0.24f, 0.18f, 0.55f), RadiusSmall, padH, padV, 1));
        btn.AddThemeColorOverride("font_color", active ? Colors.White : (hasNotice ? StampRed : Ink));
        btn.AddThemeColorOverride("font_hover_color", active ? Colors.White : Ink);
        btn.AddThemeColorOverride("font_pressed_color", Colors.White);
        btn.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        btn.AddThemeColorOverride("font_disabled_color", InkMuted);
    }

    public static void StyleStageSlider(HSlider slider)
    {
        var track = new StyleBoxFlat
        {
            BgColor = StageSurface,
            BorderColor = StageRule,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = RadiusSmall,
            CornerRadiusTopRight = RadiusSmall,
            CornerRadiusBottomLeft = RadiusSmall,
            CornerRadiusBottomRight = RadiusSmall,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        };
        var fill = new StyleBoxFlat
        {
            BgColor = StampRed,
            BorderColor = StampRedPressed,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = RadiusSmall,
            CornerRadiusBottomLeft = RadiusSmall,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        };
        var fillHover = new StyleBoxFlat
        {
            BgColor = StampRedHover,
            BorderColor = StageInkBrass,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = RadiusSmall,
            CornerRadiusBottomLeft = RadiusSmall,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        };

        slider.AddThemeStyleboxOverride("slider", track);
        slider.AddThemeStyleboxOverride("grabber_area", fill);
        slider.AddThemeStyleboxOverride("grabber_area_highlight", fillHover);
        slider.AddThemeIconOverride("grabber", _sliderGrabberNormal ??= CreateSliderGrabberTexture(StageInk, StageInkBrass));
        slider.AddThemeIconOverride("grabber_highlight", _sliderGrabberHighlight ??= CreateSliderGrabberTexture(Colors.White, StageInkBrass));
        slider.AddThemeIconOverride("grabber_disabled", _sliderGrabberDisabled ??= CreateSliderGrabberTexture(StageInkMuted, StageRule));
        slider.AddThemeConstantOverride("center_grabber", 0);
    }

    private static Texture2D CreateSliderGrabberTexture(Color fill, Color border)
    {
        const int w = 12;
        const int h = 18;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool corner = (x == 0 || x == w - 1) && (y == 0 || y == h - 1);
                if (corner)
                {
                    img.SetPixel(x, y, Colors.Transparent);
                }
                else if (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                {
                    img.SetPixel(x, y, border);
                }
                else
                {
                    img.SetPixel(x, y, fill);
                }
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    public static Label MakeHeading(string text, int fontSize = TextLg, Color? color = null, Font? font = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", font ?? FontSemibold);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? Ink);
        return label;
    }

    public static Label MakeLabel(string text, int fontSize = TextSm, Color? color = null, Font? font = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", font ?? FontRegular);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? Ink);
        return label;
    }

    public static Control MakeWordmark(string assetKey, string text, float width, int fallbackSize, Color fallbackColor)
    {
        var texture = AssetCatalog.GetWordmark(assetKey);
        if (texture is null) return MakeHeading(text, fallbackSize, fallbackColor);

        return new TextureRect
        {
            Texture = texture,
            AccessibilityName = text,
            CustomMinimumSize = new Vector2(width, Mathf.Ceil(width * texture.GetHeight() / texture.GetWidth())),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static HBoxContainer MakeNewspaperMasthead(string subHeadline)
    {
        var masthead = new HBoxContainer();
        masthead.AddChild(MakeWordmark("newspaper_masthead", "青山镇报", 174, 24, Ink));
        masthead.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        var issueMeta = subHeadline.Replace("青山镇报 · ", "", StringComparison.Ordinal);
        var issueLabel = MakeLabel(issueMeta, 12, InkMuted);
        issueLabel.VerticalAlignment = VerticalAlignment.Bottom;
        masthead.AddChild(issueLabel);
        return masthead;
    }

    public static ColorRect MakeRule(Color? color = null, int thickness = 1)
    {
        return new ColorRect
        {
            Color = color ?? PaperRule,
            CustomMinimumSize = new Vector2(0, thickness),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static ColorRect MakeVRule(Color? color = null, int height = 18, int thickness = 1)
    {
        return new ColorRect
        {
            Color = color ?? PaperRule,
            CustomMinimumSize = new Vector2(thickness, height),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static PanelContainer MakeItemIconWidget(
        string itemId,
        string fallbackName,
        int iconSize = 48,
        bool isMemorial = false,
        int? quantityBadge = null,
        bool onDarkSurface = false)
    {
        var borderColor = isMemorial
            ? StageInkBrass
            : (onDarkSurface ? StageRule : PaperRule);
        int pad = 2;
        int total = iconSize + pad * 2;

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(total, total),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = fallbackName
        };
        frame.AddThemeStyleboxOverride("panel", MakePanel(IconTileBg, borderColor, 1, RadiusSmall, pad));

        var overlayRoot = new Control
        {
            CustomMinimumSize = new Vector2(iconSize, iconSize),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        frame.AddChild(overlayRoot);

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
            overlayRoot.AddChild(rect);
            FillParent(rect);
        }
        else
        {
            var glyph = string.IsNullOrEmpty(fallbackName) ? "物" : fallbackName[..1];
            var fallback = MakeHeading(glyph, Math.Max(14, iconSize / 2), InkSecondary);
            fallback.HorizontalAlignment = HorizontalAlignment.Center;
            fallback.VerticalAlignment = VerticalAlignment.Center;
            fallback.MouseFilter = Control.MouseFilterEnum.Ignore;
            overlayRoot.AddChild(fallback);
            FillParent(fallback);
        }

        if (quantityBadge.HasValue)
        {
            var qPanel = new PanelContainer
            {
                AnchorLeft = 1f,
                AnchorTop = 1f,
                AnchorRight = 1f,
                AnchorBottom = 1f,
                GrowHorizontal = Control.GrowDirection.Begin,
                GrowVertical = Control.GrowDirection.Begin,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            var qStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.12f, 0.08f, 0.06f, 0.88f),
                CornerRadiusTopLeft = RadiusSmall,
                ContentMarginLeft = 4,
                ContentMarginRight = 4,
                ContentMarginTop = 0,
                ContentMarginBottom = 0
            };
            qPanel.AddThemeStyleboxOverride("panel", qStyle);

            var qLbl = MakeLabel($"×{quantityBadge.Value}", 12, new Color("F4EEE3"));
            qLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            qPanel.AddChild(qLbl);
            overlayRoot.AddChild(qPanel);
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

    public static void ClearChildrenImmediate(Node? parent)
    {
        if (parent is null) return;
        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    public static string FormatMoney(int amount) =>
        amount < 0 ? $"-¥{-amount}" : $"¥{amount}";

    public static string FormatSignedMoney(int delta) =>
        delta > 0 ? $"+¥{delta}" : delta < 0 ? $"-¥{-delta}" : "¥0";

    public static string FormatInflow(int amount) =>
        amount > 0 ? $"+¥{amount}" : "¥0";

    public static string FormatOutflow(int amount) =>
        amount > 0 ? $"-¥{amount}" : "¥0";

    public static string CompactCommissionReason(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "不可用";
        if (raw.Contains("资金不足", StringComparison.Ordinal) || raw.Contains("现金不足", StringComparison.Ordinal))
        {
            return "资金不足";
        }
        if (raw.Contains("缺少", StringComparison.Ordinal) || raw.Contains("原料", StringComparison.Ordinal))
        {
            return "缺原料";
        }
        if (raw.Contains("进行中", StringComparison.Ordinal))
        {
            return "进行中";
        }
        if (raw.Contains("尚未解锁", StringComparison.Ordinal))
        {
            return "未解锁";
        }
        if (raw.Contains("仓库", StringComparison.Ordinal) || raw.Contains("空间不足", StringComparison.Ordinal) || raw.Contains("已满", StringComparison.Ordinal))
        {
            return "仓库已满";
        }
        return raw.Length > 8 ? raw[..8] : raw;
    }

    public static string NormalizeQuotes(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Replace('“', '「').Replace('”', '」');
    }

    public static string QuoteSpeech(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var trimmed = NormalizeQuotes(raw.Trim());
        if (trimmed.StartsWith('「') && trimmed.EndsWith('」') && trimmed.Length >= 2)
        {
            var inner = trimmed[1..^1].Replace('「', '『').Replace('」', '』');
            return $"「{inner}」";
        }
        return $"「{trimmed.Replace('「', '『').Replace('」', '』')}」";
    }

    public static bool TryUnwrapPureNarration(string text, out string unwrapped)
    {
        unwrapped = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = NormalizeQuotes(text.Trim());
        if (trimmed.Length >= 3 && trimmed.StartsWith('（') && trimmed.EndsWith('）'))
        {
            var inner = trimmed[1..^1].Trim();
            if (!inner.Contains('）') && !inner.Contains('（'))
            {
                unwrapped = inner;
                return true;
            }
        }
        return false;
    }
}
