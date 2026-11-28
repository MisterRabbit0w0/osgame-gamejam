using Godot;

namespace Shopkeeper.GodotUI;

public partial class ShopClock : Control
{
    public const int OpeningMinutes = 8 * 60;
    public const int MinutesPerCustomer = 30;
    public string TimeText { get; private set; } = "08:00";
    private static readonly SystemFont Numerals = new()
    {
        FontNames = new[] { "Georgia", "Times New Roman", "Noto Serif" },
        FontWeight = 700
    };
    private readonly StyleBoxTexture _wood = WoodSurface.Make(new Color("CEB18B"), 12, 8);

    public void SetCompletedCustomers(int completed)
    {
        int minutes = (OpeningMinutes + Math.Max(0, completed) * MinutesPerCustomer) % (24 * 60);
        string text = $"{minutes / 60:00}:{minutes % 60:00}";
        if (text == TimeText) return;
        TimeText = text;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawStyleBox(_wood, new Rect2(Vector2.Zero, Size));
        const int fontSize = 36;
        var textSize = Numerals.GetStringSize(TimeText, HorizontalAlignment.Left, -1, fontSize);
        var baseline = new Vector2((Size.X - textSize.X) / 2,
            (Size.Y - Numerals.GetHeight(fontSize)) / 2 + Numerals.GetAscent(fontSize));
        // A bright lower lip and dark recessed strokes imitate numerals carved into timber.
        DrawString(Numerals, baseline + new Vector2(0, 1.5f), TimeText, HorizontalAlignment.Left, -1, fontSize, new Color("C9A06B"));
        DrawStringOutline(Numerals, baseline, TimeText, HorizontalAlignment.Left, -1, fontSize, 1, new Color("402918"));
        DrawString(Numerals, baseline, TimeText, HorizontalAlignment.Left, -1, fontSize, new Color("573A23"));
    }
}
