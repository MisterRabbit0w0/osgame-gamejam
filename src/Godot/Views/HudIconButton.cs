using Godot;

namespace Shopkeeper.GodotUI;

public enum HudIconKind
{
    Warehouse,
    Commission,
    Mailbox,
    Ledger,
    Settings
}

/// <summary>
/// HUD 功能按钮：用代码绘制的线性图标替代文字标签，计数以角标呈现，
/// 完整名称放在 tooltip。美术产出正式图标后可替换为 texture。
/// </summary>
public partial class HudIconButton : Button
{
    private HudIconKind _kind;
    private int _count = -1;
    private bool _hasNotice;
    private bool _active;

    public HudIconKind Kind { get => _kind; set { _kind = value; QueueRedraw(); } }
    public int Count { get => _count; set { _count = value; QueueRedraw(); } }
    public bool HasNotice { get => _hasNotice; set { _hasNotice = value; QueueRedraw(); } }
    public bool Active { get => _active; set { _active = value; QueueRedraw(); } }

    public HudIconButton()
    {
        Flat = true;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(34, 30);
        MouseDefaultCursorShape = CursorShape.PointingHand;
    }

    public override void _Draw()
    {
        var s = Size;
        var mode = GetDrawMode();

        if (_active)
            DrawRect(new Rect2(0, 0, s.X, s.Y), new Color("A63A28"));
        else if (mode == BaseButton.DrawMode.Hover)
            DrawRect(new Rect2(0, 0, s.X, s.Y), ShopTheme.StageHover);
        else if (mode == BaseButton.DrawMode.Pressed)
            DrawRect(new Rect2(0, 0, s.X, s.Y), new Color("7E2A1C"));

        float ox = (s.X - 20f) * 0.5f;
        float oy = (s.Y - 20f) * 0.5f;
        // Notice is carried by the badge only: a red glyph plus a red dot reads as a broken icon.
        var ink = _active ? Colors.White : ShopTheme.Ink;
        const float w = 1.8f;

        switch (_kind)
        {
            case HudIconKind.Warehouse: DrawWarehouse(ox, oy, ink, w); break;
            case HudIconKind.Commission: DrawCommission(ox, oy, ink, w); break;
            case HudIconKind.Mailbox: DrawMailbox(ox, oy, ink, w); break;
            case HudIconKind.Ledger: DrawLedger(ox, oy, ink, w); break;
            case HudIconKind.Settings: DrawSettings(ox, oy, ink, w); break;
        }

        if (_count > 0) DrawBadge(s, _count);
    }

    private void DrawWarehouse(float x, float y, Color c, float w)
    {
        DrawRect(new Rect2(x + 1, y + 2, 18, 16), c, false, w, true);
        DrawLine(new Vector2(x + 1, y + 7), new Vector2(x + 19, y + 7), c, w, true);
        DrawLine(new Vector2(x + 1, y + 13), new Vector2(x + 19, y + 13), c, w, true);
        DrawLine(new Vector2(x + 10, y + 13), new Vector2(x + 10, y + 18), c, w, true);
    }

    private void DrawCommission(float x, float y, Color c, float w)
    {
        DrawRect(new Rect2(x + 3, y + 2, 14, 16), c, false, w, true);
        DrawLine(new Vector2(x + 13, y + 2), new Vector2(x + 17, y + 6), c, w, true);
        DrawLine(new Vector2(x + 13, y + 2), new Vector2(x + 13, y + 6), c, w, true);
        DrawLine(new Vector2(x + 13, y + 6), new Vector2(x + 17, y + 6), c, w, true);
        for (int i = 0; i < 3; i++)
            DrawLine(new Vector2(x + 6, y + 9 + i * 3), new Vector2(x + 14, y + 9 + i * 3), c, w, true);
    }

    private void DrawMailbox(float x, float y, Color c, float w)
    {
        DrawRect(new Rect2(x + 2, y + 5, 16, 11), c, false, w, true);
        DrawLine(new Vector2(x + 2, y + 5), new Vector2(x + 10, y + 11), c, w, true);
        DrawLine(new Vector2(x + 18, y + 5), new Vector2(x + 10, y + 11), c, w, true);
    }

    private void DrawLedger(float x, float y, Color c, float w)
    {
        DrawRect(new Rect2(x + 4, y + 2, 14, 16), c, false, w, true);
        DrawLine(new Vector2(x + 8, y + 2), new Vector2(x + 8, y + 18), c, w, true);
        for (int i = 0; i < 3; i++)
            DrawCircle(new Vector2(x + 6, y + 6 + i * 4), 1f, c);
        for (int i = 0; i < 3; i++)
            DrawLine(new Vector2(x + 11, y + 7 + i * 4), new Vector2(x + 16, y + 7 + i * 4), c, w, true);
    }

    private void DrawSettings(float x, float y, Color c, float w)
    {
        int[] ys = { 6, 11, 16 };
        int[] knobs = { 7, 13, 9 };
        for (int i = 0; i < 3; i++)
        {
            float yy = y + ys[i];
            DrawLine(new Vector2(x + 2, yy), new Vector2(x + 18, yy), c, w, true);
            DrawCircle(new Vector2(x + knobs[i], yy), 2.4f, c);
        }
    }

    private void DrawBadge(Vector2 s, int count)
    {
        string txt = count > 99 ? "99+" : count.ToString();
        // Keep the whole disc inside the button rect: the HUD bar sits flush against the viewport top.
        var center = new Vector2(s.X - 10f, 9.5f);
        DrawCircle(center, 7.5f, ShopTheme.StampRed);
        // DrawString's x is the left edge of the layout box, not its centre.
        DrawString(ShopTheme.FontSemibold, center + new Vector2(-13f, 3.5f), txt,
            HorizontalAlignment.Center, 26f, 11, Colors.White);
    }
}
