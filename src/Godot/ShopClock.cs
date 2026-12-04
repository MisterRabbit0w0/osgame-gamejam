using Godot;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI;

public partial class ShopClock : Control
{
    public const int OpeningMinutes = 8 * 60;
    public const int MinutesPerCustomer = 30;
    public string TimeText { get; private set; } = "08:00";
    private readonly StyleBoxTexture _wood = WoodSurface.Make(new Color("CEB18B"), 12, 8);

    internal static Font NumeralFont => ShopTheme.FontSerif;

    public static int ComputeMinutes(DayPeriod period, PhaseMoment moment, int periodServed, int periodQuota)
    {
        return (period, moment) switch
        {
            (DayPeriod.Morning, PhaseMoment.Before) => 7 * 60 + 45,
            (DayPeriod.Morning, PhaseMoment.During) => 8 * 60,
            (DayPeriod.Morning, PhaseMoment.After) => 8 * 60 + 15,
            (DayPeriod.Forenoon, PhaseMoment.Before) => 8 * 60 + 20,
            (DayPeriod.Forenoon, PhaseMoment.During) => InterpolateMinutes(8 * 60 + 30, 11 * 60 + 30, periodServed, periodQuota),
            (DayPeriod.Forenoon, PhaseMoment.After) => 12 * 60,
            (DayPeriod.Afternoon, PhaseMoment.Before) => 13 * 60 + 15,
            (DayPeriod.Afternoon, PhaseMoment.During) => InterpolateMinutes(13 * 60 + 30, 16 * 60 + 30, periodServed, periodQuota),
            (DayPeriod.Afternoon, PhaseMoment.After) => 17 * 60 + 15,
            (DayPeriod.Closing, PhaseMoment.Before) => 17 * 60 + 45,
            (DayPeriod.Closing, PhaseMoment.During) => 19 * 60,
            (DayPeriod.Closing, PhaseMoment.After) => 19 * 60 + 45,
            (DayPeriod.Night, PhaseMoment.Before) => 20 * 60 + 15,
            (DayPeriod.Night, PhaseMoment.During) => 20 * 60 + 30,
            (DayPeriod.Night, PhaseMoment.After) => 21 * 60 + 30,
            _ => OpeningMinutes
        };
    }

    public static string FormatTime(DayPeriod period, PhaseMoment moment, int periodServed, int periodQuota)
    {
        int minutes = ComputeMinutes(period, moment, periodServed, periodQuota) % (24 * 60);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    private static int InterpolateMinutes(int startMinutes, int endMinutes, int served, int quota)
    {
        if (quota <= 0) return startMinutes;
        int clamped = Math.Clamp(served, 0, quota);
        return startMinutes + (int)Math.Round((endMinutes - startMinutes) * (double)clamped / quota);
    }

    public void SetTime(DayPeriod period, PhaseMoment moment, int periodServed, int periodQuota)
    {
        string text = FormatTime(period, moment, periodServed, periodQuota);
        if (text == TimeText) return;
        TimeText = text;
        QueueRedraw();
    }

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
        var numerals = NumeralFont;
        var textSize = numerals.GetStringSize(TimeText, HorizontalAlignment.Left, -1, fontSize);
        // Center optically on cap-height/ascent of digits so SourceHan / Rounded fonts sit dead-center on the timber plaque.
        float capHeight = fontSize * 0.74f;
        var baseline = new Vector2((Size.X - textSize.X) / 2f, (Size.Y + capHeight) / 2f - 1f);
        // A bright lower lip and dark recessed strokes imitate numerals carved into timber.
        DrawString(numerals, baseline + new Vector2(0, 1.5f), TimeText, HorizontalAlignment.Left, -1, fontSize, new Color("C9A06B"));
        DrawStringOutline(numerals, baseline, TimeText, HorizontalAlignment.Left, -1, fontSize, 2, new Color("402918"));
        DrawString(numerals, baseline, TimeText, HorizontalAlignment.Left, -1, fontSize, new Color("573A23"));
    }
}
