using Godot;

namespace Shopkeeper.GodotUI;

public static class TornPaperTooltip
{
    private static Texture2D? _paper;

    public static StyleBoxTexture CreateStyle()
    {
        if (_paper is null)
        {
            const int width = 384, height = 112;
            var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
            static int Tooth(int position, int seed)
            {
                int segment = 0;
                int phase = Math.Max(0, position + seed * 5);
                int span = 11 + seed % 9;
                while (phase >= span)
                {
                    phase -= span;
                    segment++;
                    span = 9 + (segment * 17 + seed * 13 + segment * segment) % 15;
                }
                int depth = 1 + (segment * 19 + seed * 7 + segment * segment * 3) % 6;
                int peak = 2 + (segment * 7 + seed) % (span - 4);
                return phase <= peak ? depth * phase / peak : depth * (span - phase) / (span - peak);
            }
            static bool Inside(int x, int y) =>
                x >= 4 + Tooth(y, 3) && x < width - 6 - Tooth(y, 8) &&
                y >= 3 + Tooth(x, 2) && y < height - 6 - Tooth(x, 9);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!Inside(x, y))
                {
                    if (Inside(x - 1, y - 3)) image.SetPixel(x, y, new Color(0.18f, 0.11f, 0.06f, 0.23f));
                    continue;
                }
                bool edge = !Inside(x - 1, y) || !Inside(x + 1, y) || !Inside(x, y - 1) || !Inside(x, y + 1);
                float grain = ((x * 37 + y * 71 + x * y * 3) % 29 - 14) / 1600f;
                var color = edge ? new Color("CBBB9E") : new Color(0.952f + grain, 0.908f + grain, 0.820f + grain);
                image.SetPixel(x, y, color);
            }
            _paper = ImageTexture.CreateFromImage(image);
        }
        return new StyleBoxTexture
        {
            Texture = _paper,
            TextureMarginLeft = 16, TextureMarginRight = 16,
            TextureMarginTop = 12, TextureMarginBottom = 12,
            ContentMarginLeft = 20, ContentMarginRight = 20,
            ContentMarginTop = 14, ContentMarginBottom = 16
        };
    }
}
