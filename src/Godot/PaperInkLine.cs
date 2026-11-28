using Godot;

namespace Shopkeeper.GodotUI;

/// <summary>Small irregularities imitate a ruler line or box drawn by hand on paper.</summary>
public partial class PaperInkLine : Control
{
    public bool IsFrame { get; set; }

    public PaperInkLine()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0, 7);
    }

    public override void _Draw()
    {
        if (IsFrame)
        {
            Stroke(new Vector2(3, 4), new Vector2(Size.X - 4, 3), 1);
            Stroke(new Vector2(Size.X - 4, 3), new Vector2(Size.X - 3, Size.Y - 4), 3);
            Stroke(new Vector2(Size.X - 3, Size.Y - 4), new Vector2(4, Size.Y - 3), 5);
            Stroke(new Vector2(4, Size.Y - 3), new Vector2(3, 4), 7);
        }
        else Stroke(new Vector2(0, 3), new Vector2(Size.X, 3), 2);
    }

    private void Stroke(Vector2 from, Vector2 to, float seed)
    {
        var direction = to - from;
        var normal = direction.Normalized().Orthogonal();
        int steps = Math.Max(4, (int)(direction.Length() / 7));
        var points = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float wobble = Mathf.Sin(t * 22 + seed) * 0.45f + Mathf.Sin(t * 67 + seed * 3) * 0.22f;
            points[i] = from + direction * t + normal * wobble;
        }
        DrawPolyline(points, new Color("796249"), IsFrame ? 1.5f : 1f, true);
        if (IsFrame)
        {
            for (int i = 0; i < points.Length; i++) points[i] += normal * 0.7f;
            DrawPolyline(points, new Color(0.38f, 0.27f, 0.17f, 0.18f), 1, true);
        }
    }
}
