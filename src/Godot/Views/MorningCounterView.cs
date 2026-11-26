using Godot;

namespace Shopkeeper.GodotUI.Views;

public partial class MorningCounterView : Control
{
    public event Action? NewspaperRequested;
    public event Action? LettersRequested;

    private Texture2D? _wood;
    private CounterPaperButton _newspaper = null!;
    private CounterPaperButton _letters = null!;

    public override void _Ready()
    {
        _wood = AssetCatalog.GetBackground("shop_bg");
        Resized += QueueRedraw;

        _newspaper = new CounterPaperButton
        {
            IsNewspaper = true,
            Name = "Newspaper",
            AccessibilityName = "青山镇报",
            TooltipText = "《青山镇报》",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = -296,
            OffsetRight = -48,
            OffsetTop = 74,
            OffsetBottom = 240,
            Rotation = Mathf.DegToRad(-7)
        };
        _newspaper.Pressed += () => NewspaperRequested?.Invoke();
        AddChild(_newspaper);

        _letters = new CounterPaperButton
        {
            Name = "Letters",
            AccessibilityName = "信箱",
            TooltipText = "信箱",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = 40,
            OffsetRight = 252,
            OffsetTop = 109,
            OffsetBottom = 229,
            Rotation = Mathf.DegToRad(9)
        };
        _letters.Pressed += () => LettersRequested?.Invoke();
        AddChild(_letters);
    }

    public void Refresh(bool unreadPaper, int mailCount, int pendingMailCount)
    {
        _newspaper.TooltipText = unreadPaper ? "《青山镇报》 · 未读" : "《青山镇报》";
        _newspaper.Refresh(unreadPaper ? 1 : 0);
        _letters.Visible = mailCount > 0;
        _letters.TooltipText = pendingMailCount > 0 ? $"信箱 · {pendingMailCount} 待拆" : "信箱";
        _letters.Refresh(pendingMailCount, mailCount);
    }

    public override void _Draw()
    {
        // Reuse the painted grain from the shop's counter for the foreground surface.
        var backLeft = new Vector2(Size.X * 0.054f, 0);
        var backRight = new Vector2(Size.X * 0.935f, 0);
        Vector2[] surface = [backLeft, backRight, new(Size.X, Size.Y), new(0, Size.Y)];
        DrawColoredPolygon(surface, new Color("7B492A"));
        if (_wood is not null)
        {
            Vector2[] grain = [new(0.38f, 0.84f), new(0.94f, 0.84f), new(0.94f, 0.99f), new(0.38f, 0.99f)];
            Color[] light = [new(1.02f, 0.92f, 0.80f), new(0.90f, 0.80f, 0.71f), new(0.80f, 0.68f, 0.58f), new(1.04f, 0.94f, 0.82f)];
            DrawPolygon(surface, light, grain, _wood);
        }

        DrawLine(backLeft, backRight, new Color("522F1C"), 5, true);
        DrawLine(backLeft + new Vector2(0, 4), backRight + new Vector2(0, 4), new Color("AA784D"), 2, true);
    }
}

internal partial class CounterPaperButton : Button
{
    public bool IsNewspaper { get; init; }

    private Texture2D? _masthead;
    private int _pendingCount;
    private int _paperCount;

    public override void _Ready()
    {
        if (IsNewspaper) _masthead = AssetCatalog.GetWordmark("newspaper_masthead");
        MouseDefaultCursorShape = CursorShape.PointingHand;
        foreach (var slot in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
        {
            AddThemeStyleboxOverride(slot, new StyleBoxEmpty());
        }

        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public void Refresh(int pendingCount, int paperCount = 1)
    {
        _pendingCount = pendingCount;
        _paperCount = paperCount;
        QueueRedraw();
    }

    public override void _Draw()
    {
        bool highlighted = IsHovered() || HasFocus();
        var page = new Rect2(new Vector2(0, highlighted ? -3 : 0), Size);
        DrawRect(new Rect2(page.Position + new Vector2(4, 7), page.Size), new Color(0.13f, 0.07f, 0.035f, 0.40f));

        if (IsNewspaper) DrawNewspaper(page);
        else DrawEnvelope(page);

        if (highlighted) DrawRect(page.Grow(2), new Color("F1C982"), false, 2, true);
    }

    private void DrawNewspaper(Rect2 page)
    {
        DrawRect(new Rect2(page.Position + new Vector2(3, 4), page.Size), new Color("B79B71"));
        DrawRect(page, new Color("E8D7B2"));
        DrawRect(page, new Color("B19871"), false, 1, true);
        var origin = page.Position;

        if (_masthead is not null)
        {
            DrawTextureRect(_masthead, new Rect2(origin + new Vector2(15, 15), new Vector2(154, 36)), false);
        }
        else
        {
            DrawString(ShopTheme.FontSemibold, origin + new Vector2(15, 44), "青山镇报", fontSize: 28, modulate: ShopTheme.Ink);
        }

        if (_pendingCount > 0)
        {
            DrawRect(new Rect2(origin + new Vector2(page.Size.X - 24, 24), new Vector2(7, 7)), ShopTheme.StampRed);
        }

        DrawLine(origin + new Vector2(15, 58), origin + new Vector2(page.Size.X - 15, 58), new Color("6E5640"), 2, true);
        DrawLine(origin + new Vector2(15, 62), origin + new Vector2(page.Size.X - 15, 62), new Color("A18A66"), 1, true);

        // Printed columns on the folded front page.
        for (int row = 0; row < 7; row++)
        {
            float y = 75 + row * 10;
            float leftWidth = row == 6 ? 62 : 96;
            float rightWidth = row is 3 or 6 ? 72 : 100;
            DrawRect(new Rect2(origin + new Vector2(15, y), new Vector2(leftWidth, 2)), new Color("AC9672"));
            DrawRect(new Rect2(origin + new Vector2(130, y), new Vector2(rightWidth, 2)), new Color("AC9672"));
        }

        float fold = page.Size.Y * 0.70f;
        DrawLine(origin + new Vector2(0, fold), origin + new Vector2(page.Size.X, fold), new Color(0.38f, 0.26f, 0.16f, 0.25f), 2, true);
        DrawLine(origin + new Vector2(0, fold + 2), origin + new Vector2(page.Size.X, fold + 2), new Color(1, 0.97f, 0.87f, 0.44f), 1, true);
    }

    private void DrawEnvelope(Rect2 page)
    {
        if (_paperCount > 1)
        {
            var backing = new Rect2(page.Position + new Vector2(5, 5), page.Size);
            DrawRect(backing, new Color("C1A175"));
            DrawRect(backing, new Color("997242"), false, 1, true);
        }

        DrawRect(page, new Color("D8B98A"));
        DrawRect(page, new Color("A37A4C"), false, 1, true);
        var left = page.Position;
        var right = left + new Vector2(page.Size.X, 0);
        var tip = left + new Vector2(page.Size.X / 2, 62);
        DrawLine(left + new Vector2(0, page.Size.Y), tip, new Color("AA855B"), 1, true);
        DrawLine(left + page.Size, tip, new Color("AA855B"), 1, true);
        DrawColoredPolygon(new Vector2[] { left, right, tip }, new Color("E5CA9B"));
        DrawPolyline(new Vector2[] { left, tip, right }, new Color("AE895F"), 1, true);

        var sealColor = _pendingCount > 0 ? ShopTheme.StampRed : ShopTheme.InkMuted;
        DrawRect(new Rect2(tip - new Vector2(10, 7), new Vector2(20, 14)), sealColor);
        ShopIcons.DrawIcon(
            this,
            ShopIconKind.Mailbox,
            new Rect2(tip - new Vector2(6, 6), new Vector2(12, 12)),
            new Color("F6EFE2"),
            1.3f);

        if (_pendingCount > 0)
        {
            ShopIcons.DrawCountBadge(this, left + new Vector2(page.Size.X - 16f, 16f), _pendingCount);
        }
    }
}
