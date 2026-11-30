using Godot;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI;

public enum WoodButtonTone
{
    Standard = 0,
    Gate,
    ConfirmDanger
}

/// <summary>Hand-drawn timber grain shared by the shop furniture and its controls.</summary>
public static class WoodSurface
{
    private static Texture2D? _texture;

    public static StyleBoxTexture Make(Color tint, int horizontal = 12, int vertical = 8) =>
        MakeMargins(tint, horizontal, horizontal, vertical, vertical);

    public static StyleBoxTexture MakeMargins(Color tint, float left, float right, float top, float bottom)
    {
        if (_texture is null)
        {
            const int width = 768, height = 768;
            var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float grain = (((x * 37 ^ y * 71 ^ x * y * 3) & 1023) / 1023f - 0.5f) * 0.009f;
                float edge = x < 3 || y < 3 || x >= width - 3 || y >= height - 3 ? 0.62f : 1f;
                float light = y is 3 or 4 ? 1.2f : 1f;
                image.SetPixel(x, y, new Color((0.66f + grain) * edge * light,
                    (0.43f + grain) * edge * light, (0.24f + grain * 0.7f) * edge * light));
            }
            // Separate, tapered fibres replace periodic bands running across the entire board.
            var random = new Random(1995);
            for (int stroke = 0; stroke < 880; stroke++)
            {
                int start = random.Next(8, width - 24);
                int length = Math.Min(random.Next(24, 215), width - 8 - start);
                float baseline = random.Next(10, height - 10);
                float phase = (float)random.NextDouble() * Mathf.Tau;
                float bend = 0.6f + (float)random.NextDouble() * 2.8f;
                float slope = ((float)random.NextDouble() - 0.5f) * 0.017f;
                float strength = 0.027f + (float)random.NextDouble() * 0.06f;
                bool pale = stroke % 5 == 0;
                for (int step = 0; step < length; step++)
                {
                    float progress = step / (float)Math.Max(1, length - 1);
                    float fibreY = baseline + Mathf.Sin(step * 0.025f + phase) * bend + slope * step;
                    int row = Mathf.FloorToInt(fibreY);
                    if (row < 6 || row >= height - 7) continue;
                    float taper = Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(progress * Mathf.Pi)));
                    float split = fibreY - row;
                    for (int offset = 0; offset < 2; offset++)
                    {
                        float weight = offset == 0 ? 1 - split : split;
                        float ink = strength * taper * weight * (pale ? 0.48f : -1f);
                        var color = image.GetPixel(start + step, row + offset);
                        image.SetPixel(start + step, row + offset,
                            new Color(color.R + ink, color.G + ink * 0.78f, color.B + ink * 0.5f));
                    }
                }
            }
            _texture = ImageTexture.CreateFromImage(image);
        }
        return new StyleBoxTexture
        {
            Texture = _texture,
            ModulateColor = tint,
            TextureMarginLeft = 6,
            TextureMarginRight = 6,
            TextureMarginTop = 6,
            TextureMarginBottom = 6,
            ContentMarginLeft = left,
            ContentMarginRight = right,
            ContentMarginTop = top,
            ContentMarginBottom = bottom
        };
    }

    public static void StyleButton(Button button, int fontSize = 15, WoodButtonTone tone = WoodButtonTone.Standard)
    {
        float existingLeft = button.HasThemeStyleboxOverride("normal") &&
                             button.GetThemeStylebox("normal") is StyleBox existingSb
            ? existingSb.ContentMarginLeft
            : 0f;

        float leftMargin = 12f;
        if (button is ShopIcons.IconActionButton iconBtn && iconBtn.IconVisible)
        {
            leftMargin = MathF.Max(30f, iconBtn.EffectiveLeftMargin);
        }
        else if (button.Icon is not null || existingLeft >= 30f)
        {
            leftMargin = MathF.Max(30f, existingLeft);
        }

        var (normalTint, hoverTint, pressedTint, fontColor, font) = tone switch
        {
            WoodButtonTone.Gate => (
                new Color("C4965C"),
                new Color("E6BD82"),
                new Color("9C7240"),
                Colors.White,
                ShopTheme.FontSemibold),
            WoodButtonTone.ConfirmDanger => (
                new Color("B84A38"),
                new Color("D15B47"),
                new Color("8F3526"),
                Colors.White,
                ShopTheme.FontSemibold),
            _ => (
                new Color("A58A70"),
                new Color("DCC09A"),
                new Color("82684F"),
                ShopTheme.StageInk,
                ShopTheme.FontRegular)
        };

        button.AddThemeFontOverride("font", font);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeStyleboxOverride("normal", MakeMargins(normalTint, leftMargin, 12f, 8f, 8f));
        button.AddThemeStyleboxOverride("hover", MakeMargins(hoverTint, leftMargin, 12f, 8f, 8f));
        button.AddThemeStyleboxOverride("pressed", MakeMargins(pressedTint, leftMargin, 12f, 8f, 8f));
        button.AddThemeStyleboxOverride("focus", MakeMargins(hoverTint, leftMargin, 12f, 8f, 8f));
        button.AddThemeStyleboxOverride("disabled", MakeMargins(new Color("746A5C"), leftMargin, 12f, 8f, 8f));
        button.AddThemeColorOverride("font_color", fontColor);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", ShopTheme.StageInkBrass);
    }
}
