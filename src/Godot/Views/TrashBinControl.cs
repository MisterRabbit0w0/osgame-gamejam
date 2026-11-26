using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class TrashBinControl : Control
{
    private bool _dragActive;
    private bool _dropHover;
    private float _lidOpenAmount;
    private float _discardFlashTimer;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(52, 62);
        SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "丢弃物品";
        AccessibilityName = "丢弃物品";
    }

    public void SetDragActive(bool active)
    {
        if (_dragActive == active) return;
        _dragActive = active;
        QueueRedraw();
    }

    public void SetDropHover(bool hover)
    {
        if (_dropHover == hover) return;
        _dropHover = hover;
        QueueRedraw();
    }

    public void PlayDiscardFeedback()
    {
        _discardFlashTimer = 0.45f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool redraw = false;

        float targetLid = _dropHover ? 1f : 0f;
        if (Math.Abs(_lidOpenAmount - targetLid) > 0.01f)
        {
            _lidOpenAmount = Mathf.MoveToward(_lidOpenAmount, targetLid, dt * 8f);
            redraw = true;
        }

        if (_discardFlashTimer > 0f)
        {
            _discardFlashTimer = Math.Max(0f, _discardFlashTimer - dt);
            redraw = true;
        }

        if (redraw)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);

        Color bg = _dropHover
            ? new Color(0.91f, 0.83f, 0.78f, 1f)
            : _discardFlashTimer > 0f
                ? new Color(0.92f, 0.85f, 0.80f, 1f)
                : ShopTheme.PaperSubtle;

        Color border = _dropHover
            ? ShopTheme.DangerInk
            : _dragActive
                ? ShopTheme.StampRed
                : ShopTheme.PaperRuleStrong;

        float borderWidth = _dropHover ? 2f : 1.5f;

        DrawRect(rect, bg);
        DrawRect(rect, border, false, borderWidth);

        // Draw crisp flat-shaded 1990s metal shop wastebin in center
        float cx = Size.X * 0.5f;
        float binTopY = 16f;
        float binBotY = 45f;
        float topHalfW = 13f;
        float botHalfW = 10f;

        Color metalFill = _dropHover ? new Color("9E3D31") : new Color("7D6B5B");
        Color metalDark = _dropHover ? new Color("6D231A") : new Color("534336");
        Color metalLight = _dropHover ? new Color("C25849") : new Color("9E8A78");

        // Contact shadow under bin
        DrawRect(new Rect2(cx - botHalfW - 2f, binBotY - 1f, (botHalfW + 2f) * 2f, 5f), new Color(0f, 0f, 0f, 0.16f));

        // Trapezoid bin body
        Vector2[] body =
        [
            new(cx - topHalfW, binTopY),
            new(cx + topHalfW, binTopY),
            new(cx + botHalfW, binBotY),
            new(cx - botHalfW, binBotY)
        ];
        DrawColoredPolygon(body, metalFill);
        DrawPolyline(new Vector2[] { body[0], body[1], body[2], body[3], body[0] }, metalDark, 1.5f, true);

        // Corrugated vertical ribs
        for (int i = -1; i <= 1; i++)
        {
            float tx = cx + i * 5.5f;
            float bx = cx + i * 4f;
            DrawLine(new Vector2(tx, binTopY + 3f), new Vector2(bx, binBotY - 3f), metalDark, 1f, true);
            DrawLine(new Vector2(tx + 1f, binTopY + 3f), new Vector2(bx + 1f, binBotY - 3f), metalLight, 1f, true);
        }

        // Top rim lip
        DrawRect(new Rect2(cx - topHalfW - 2f, binTopY - 2f, (topHalfW + 2f) * 2f, 4f), metalDark);

        // Hinged lid (pivots open from top-left hinge when dragging over bin!)
        var pivot = new Vector2(cx - topHalfW - 3f, binTopY - 4f);
        float angle = -0.45f * _lidOpenAmount;
        float liftY = -4f * _lidOpenAmount;

        Vector2 RotateLid(Vector2 local)
        {
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            return pivot + new Vector2(0, liftY) + new Vector2(
                local.X * cos - local.Y * sin,
                local.X * sin + local.Y * cos);
        }

        float lidW = (topHalfW + 3f) * 2f;
        Vector2[] lidBar =
        [
            RotateLid(new Vector2(0, -5f)),
            RotateLid(new Vector2(lidW, -5f)),
            RotateLid(new Vector2(lidW, 1f)),
            RotateLid(new Vector2(0, 1f))
        ];
        DrawColoredPolygon(lidBar, metalLight);
        DrawPolyline(new Vector2[] { lidBar[0], lidBar[1], lidBar[2], lidBar[3], lidBar[0] }, metalDark, 1.5f, true);

        // Lid handle loop
        Vector2 hL0 = RotateLid(new Vector2(lidW * 0.5f - 7f, -5f));
        Vector2 hL1 = RotateLid(new Vector2(lidW * 0.5f - 6f, -11f));
        Vector2 hR1 = RotateLid(new Vector2(lidW * 0.5f + 6f, -11f));
        Vector2 hR0 = RotateLid(new Vector2(lidW * 0.5f + 7f, -5f));
        DrawPolyline(new Vector2[] { hL0, hL1, hR1, hR0 }, metalDark, 2f, true);

        // Draw hover action label only when dragging over the bin
        if (_dropHover)
        {
            DrawString(
                ShopTheme.FontSemibold,
                new Vector2(0, Size.Y - 11f),
                "丢弃",
                HorizontalAlignment.Center,
                Size.X,
                13,
                ShopTheme.DangerInk);
        }
    }
}
