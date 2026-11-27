using Godot;

namespace Shopkeeper.GodotUI;

/// <summary>Hand-drawn timber grain shared by the shop furniture and its controls.</summary>
public static class WoodSurface
{
    private static Texture2D? _texture;

    public static StyleBoxTexture Make(Color tint, int horizontal = 12, int vertical = 8)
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
            Texture = _texture, ModulateColor = tint,
            TextureMarginLeft = 6, TextureMarginRight = 6,
            TextureMarginTop = 6, TextureMarginBottom = 6,
            ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
            ContentMarginTop = vertical, ContentMarginBottom = vertical
        };
    }

    public static void StyleButton(Button button, int fontSize = 15)
    {
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeStyleboxOverride("normal", Make(new Color("A58A70")));
        button.AddThemeStyleboxOverride("hover", Make(new Color("DCC09A")));
        button.AddThemeStyleboxOverride("pressed", Make(new Color("82684F")));
        button.AddThemeStyleboxOverride("focus", Make(new Color("DCC09A")));
        button.AddThemeStyleboxOverride("disabled", Make(new Color("746A5C")));
        button.AddThemeColorOverride("font_color", ShopTheme.StageInk);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", ShopTheme.StageInkBrass);
    }
}
