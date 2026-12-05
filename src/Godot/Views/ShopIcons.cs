using Godot;

namespace Shopkeeper.GodotUI.Views;

public enum ShopIconKind
{
    // Top HUD & Navigation
    Warehouse,
    Commission,
    Mailbox,
    Ledger,
    Settings,
    Newspaper,

    // AVG Quick Strip
    LogScroll,
    AutoPlay,
    FastForward,
    HideEye,
    SaveDisk,

    // Morning, Trade, Warehouse & Telemetry
    OpenDoor,
    Calendar,
    Morning,
    Customer,
    Coin,
    Utility,
    ArrowIn,
    ArrowOut,
    Box,
    Pending,
    Memorial,
    Paperclip,
    Clock,
    Craftsman,
    Footprint,
    Trash,

    // Modals, Title, Settings, SaveLoad, Ending & Status
    Close,
    PlayNew,
    Continue,
    SaveSlots,
    Load,
    Delete,
    Exit,
    Monitor,
    Speaker,
    Music,
    Bell,
    Sliders,
    Reset,
    Check,
    Warn,
    ChevronRight,
    ChevronDown,
    ChevronUp,
    Info
}

public static partial class ShopIcons
{
    public const float VirtualSize = 20f;
    public const float DefaultStroke = 1.8f;

    public static void DrawIcon(
        CanvasItem canvas,
        ShopIconKind kind,
        Rect2 rect,
        Color color,
        float strokeWidth = DefaultStroke)
    {
        float side = MathF.Min(rect.Size.X, rect.Size.Y);
        if (side <= 0.5f) return;

        float scale = side / VirtualSize;
        var origin = rect.Position + (rect.Size - new Vector2(VirtualSize, VirtualSize) * scale) * 0.5f;
        float sw = MathF.Max(1.25f, strokeWidth * (scale >= 0.95f ? 1f : MathF.Max(0.75f, scale)));

        Vector2 P(float x, float y) => origin + new Vector2(x, y) * scale;
        Rect2 R(float x, float y, float w, float h) => new(P(x, y), new Vector2(w, h) * scale);
        void Line(float x1, float y1, float x2, float y2, float? widthOverride = null) =>
            canvas.DrawLine(P(x1, y1), P(x2, y2), color, widthOverride ?? sw, antialiased: true);
        void Box(float x, float y, float w, float h, bool filled = false) =>
            canvas.DrawRect(R(x, y, w, h), color, filled, filled ? -1f : sw, antialiased: !filled);
        void Poly(params Vector2[] pts) =>
            canvas.DrawPolyline(pts, color, sw, antialiased: true);
        void Arc(float cx, float cy, float radius, float startAngle, float endAngle, int points = 16) =>
            canvas.DrawArc(P(cx, cy), radius * scale, startAngle, endAngle, points, color, sw, antialiased: true);
        void Dot(float cx, float cy, float radius) =>
            canvas.DrawCircle(P(cx, cy), MathF.Max(1f, radius * scale), color);

        switch (kind)
        {
            case ShopIconKind.Warehouse:
                Box(1.5f, 2.5f, 17f, 15f);
                Line(1.5f, 7.5f, 18.5f, 7.5f);
                Line(1.5f, 12.5f, 18.5f, 12.5f);
                Line(10f, 12.5f, 10f, 17.5f);
                break;

            case ShopIconKind.Commission:
                Box(3f, 2f, 14f, 16f);
                Line(13f, 2f, 17f, 6f);
                Line(13f, 2f, 13f, 6f);
                Line(13f, 6f, 17f, 6f);
                Line(6f, 9f, 14f, 9f);
                Line(6f, 12f, 14f, 12f);
                Line(6f, 15f, 11.5f, 15f);
                break;

            case ShopIconKind.Mailbox:
                Box(2f, 4.5f, 16f, 11f);
                Poly(P(2f, 4.5f), P(10f, 11f), P(18f, 4.5f));
                break;

            case ShopIconKind.Ledger:
                Box(4f, 2f, 14f, 16f);
                Line(8f, 2f, 8f, 18f);
                Dot(6f, 6f, 1f);
                Dot(6f, 10f, 1f);
                Dot(6f, 14f, 1f);
                Line(11f, 6.5f, 15.5f, 6.5f);
                Line(11f, 10f, 15.5f, 10f);
                Line(11f, 13.5f, 15.5f, 13.5f);
                break;

            case ShopIconKind.Settings:
                Line(2f, 5.5f, 18f, 5.5f);
                Dot(7f, 5.5f, 2.1f);
                Line(2f, 10.5f, 18f, 10.5f);
                Dot(13f, 10.5f, 2.1f);
                Line(2f, 15.5f, 18f, 15.5f);
                Dot(9f, 15.5f, 2.1f);
                break;

            case ShopIconKind.Newspaper:
                Box(2.5f, 3f, 15f, 14f);
                Line(5f, 6.5f, 15f, 6.5f);
                Box(5f, 9f, 4.5f, 5f);
                Line(11.5f, 9.5f, 15f, 9.5f);
                Line(11.5f, 12f, 15f, 12f);
                Line(11.5f, 14.5f, 14f, 14.5f);
                break;

            case ShopIconKind.LogScroll:
                Dot(4f, 5.5f, 1.2f);
                Line(7.5f, 5.5f, 17f, 5.5f);
                Dot(4f, 10f, 1.2f);
                Line(7.5f, 10f, 17f, 10f);
                Dot(4f, 14.5f, 1.2f);
                Line(7.5f, 14.5f, 14.5f, 14.5f);
                break;

            case ShopIconKind.AutoPlay:
                Poly(P(6f, 4f), P(16f, 10f), P(6f, 16f), P(6f, 4f));
                break;

            case ShopIconKind.FastForward:
                Poly(P(3f, 5f), P(10f, 10f), P(3f, 15f), P(3f, 5f));
                Poly(P(10.5f, 5f), P(17.5f, 10f), P(10.5f, 15f), P(10.5f, 5f));
                break;

            case ShopIconKind.HideEye:
                Arc(10f, 14f, 9.5f, -MathF.PI * 0.78f, -MathF.PI * 0.22f, 14);
                Arc(10f, 6f, 9.5f, MathF.PI * 0.22f, MathF.PI * 0.78f, 14);
                Arc(10f, 10f, 2.4f, 0f, MathF.Tau, 16);
                break;

            case ShopIconKind.SaveDisk:
                Box(3f, 3f, 14f, 14f);
                Box(6f, 3f, 7f, 5f);
                Box(6f, 11.5f, 8f, 5.5f);
                break;

            case ShopIconKind.OpenDoor:
                Poly(P(4f, 17.5f), P(4f, 2.5f), P(15f, 2.5f), P(15f, 17.5f));
                Poly(P(4f, 2.5f), P(11.5f, 5f), P(11.5f, 17.5f));
                Dot(9.2f, 10.5f, 1f);
                Line(2.5f, 17.5f, 17.5f, 17.5f);
                break;

            case ShopIconKind.Calendar:
                Box(3f, 4f, 14f, 13.5f);
                Line(7f, 2f, 7f, 5.5f);
                Line(13f, 2f, 13f, 5.5f);
                Line(3f, 8f, 17f, 8f);
                Line(6.5f, 12f, 9.5f, 12f);
                Line(11.5f, 12f, 13.5f, 12f);
                break;

            case ShopIconKind.Morning:
                Line(2.5f, 15f, 17.5f, 15f);
                Arc(10f, 15f, 4.8f, MathF.PI, MathF.Tau, 14);
                Line(10f, 4f, 10f, 7f);
                Line(4.5f, 7f, 6.2f, 8.7f);
                Line(15.5f, 7f, 13.8f, 8.7f);
                break;

            case ShopIconKind.Customer:
                Arc(10f, 6.5f, 3.2f, 0f, MathF.Tau, 16);
                Arc(10f, 17.5f, 6.2f, MathF.PI * 1.12f, MathF.PI * 1.88f, 16);
                break;

            case ShopIconKind.Coin:
                Arc(10f, 10f, 7.4f, 0f, MathF.Tau, 22);
                Poly(P(7.4f, 6.5f), P(10f, 10f), P(12.6f, 6.5f));
                Line(10f, 10f, 10f, 14.5f);
                Line(7.2f, 10.5f, 12.8f, 10.5f);
                Line(7.6f, 12.6f, 12.4f, 12.6f);
                break;

            case ShopIconKind.Utility:
                Poly(P(11.5f, 2.5f), P(5.5f, 11f), P(10f, 11f), P(8.5f, 17.5f), P(14.5f, 9f), P(10f, 9f), P(11.5f, 2.5f));
                break;

            case ShopIconKind.ArrowIn:
                Line(10f, 3f, 10f, 13f);
                Poly(P(6.5f, 9.5f), P(10f, 13f), P(13.5f, 9.5f));
                Poly(P(4f, 13.5f), P(4f, 16.5f), P(16f, 16.5f), P(16f, 13.5f));
                break;

            case ShopIconKind.ArrowOut:
                Line(10f, 13.5f, 10f, 3.5f);
                Poly(P(6.5f, 7f), P(10f, 3.5f), P(13.5f, 7f));
                Poly(P(4f, 13.5f), P(4f, 16.5f), P(16f, 16.5f), P(16f, 13.5f));
                break;

            case ShopIconKind.Box:
                Box(3f, 6f, 14f, 11f);
                Line(3f, 9.5f, 17f, 9.5f);
                Line(10f, 6f, 10f, 9.5f);
                Line(5f, 3.5f, 15f, 3.5f);
                Line(5f, 3.5f, 3f, 6f);
                Line(15f, 3.5f, 17f, 6f);
                break;

            case ShopIconKind.Pending:
                Box(2.5f, 6f, 12.5f, 11f);
                Line(2.5f, 9.5f, 15f, 9.5f);
                Line(16.5f, 2.5f, 16.5f, 7.5f);
                Line(14f, 5f, 19f, 5f);
                break;

            case ShopIconKind.Memorial:
                Arc(10f, 11f, 5.8f, 0f, MathF.Tau, 20);
                Line(8f, 3f, 12f, 3f);
                Line(10f, 3f, 10f, 5.2f);
                Poly(P(10f, 8f), P(10f, 11f), P(12.5f, 12.2f));
                break;

            case ShopIconKind.Paperclip:
                Poly(P(14f, 6.5f), P(14f, 13.5f));
                Arc(10.5f, 13.5f, 3.5f, 0f, MathF.PI, 12);
                Poly(P(7f, 13.5f), P(7f, 6f));
                Arc(9.5f, 6f, 2.5f, MathF.PI, MathF.Tau, 12);
                Poly(P(12f, 6f), P(12f, 12.5f));
                Arc(10.5f, 12.5f, 1.5f, 0f, MathF.PI, 10);
                Line(9f, 12.5f, 9f, 7.5f);
                break;

            case ShopIconKind.Clock:
                Arc(10f, 10f, 7.2f, 0f, MathF.Tau, 20);
                Poly(P(10f, 5.5f), P(10f, 10f), P(13.5f, 12f));
                break;

            case ShopIconKind.Craftsman:
                Line(4f, 16f, 11.5f, 8.5f, sw * 1.15f);
                Poly(P(9.5f, 6.5f), P(12.5f, 3.5f), P(16.5f, 7.5f), P(13.5f, 10.5f), P(9.5f, 6.5f));
                break;

            case ShopIconKind.Footprint:
                Box(4f, 4f, 4.8f, 4.8f, filled: true);
                Box(11.2f, 4f, 4.8f, 4.8f, filled: true);
                Box(4f, 11.2f, 4.8f, 4.8f);
                Box(11.2f, 11.2f, 4.8f, 4.8f);
                break;

            case ShopIconKind.Trash:
                Line(4f, 5.5f, 16f, 5.5f);
                Line(8f, 3f, 12f, 3f);
                Line(8f, 3f, 7.5f, 5.5f);
                Line(12f, 3f, 12.5f, 5.5f);
                Poly(P(5.5f, 5.5f), P(6.5f, 17f), P(13.5f, 17f), P(14.5f, 5.5f));
                Line(8.5f, 8.5f, 8.8f, 14.5f);
                Line(11.5f, 8.5f, 11.2f, 14.5f);
                break;

            case ShopIconKind.Close:
                Line(5f, 5f, 15f, 15f);
                Line(15f, 5f, 5f, 15f);
                break;

            case ShopIconKind.PlayNew:
                Poly(P(5f, 4.5f), P(13.5f, 10f), P(5f, 15.5f), P(5f, 4.5f));
                Line(15.5f, 4f, 15.5f, 8f);
                Line(13.5f, 6f, 17.5f, 6f);
                break;

            case ShopIconKind.Continue:
                Poly(P(5.5f, 4.5f), P(11.5f, 10f), P(5.5f, 15.5f));
                Line(14.5f, 4.5f, 14.5f, 15.5f);
                break;

            case ShopIconKind.SaveSlots:
                Box(3f, 3f, 6f, 6f);
                Box(11f, 3f, 6f, 6f);
                Box(3f, 11f, 6f, 6f);
                Box(11f, 11f, 6f, 6f);
                break;

            case ShopIconKind.Load:
                Poly(P(3f, 13f), P(3f, 16.5f), P(17f, 16.5f), P(17f, 13f));
                Line(10f, 13f, 10f, 3.5f);
                Poly(P(6.5f, 7f), P(10f, 3.5f), P(13.5f, 7f));
                break;

            case ShopIconKind.Delete:
                Line(4f, 5.5f, 16f, 5.5f);
                Line(8f, 3f, 12f, 3f);
                Poly(P(5.5f, 5.5f), P(6.5f, 17f), P(13.5f, 17f), P(14.5f, 5.5f));
                Line(8.5f, 9f, 11.5f, 14f);
                Line(11.5f, 9f, 8.5f, 14f);
                break;

            case ShopIconKind.Exit:
                Poly(P(11f, 3f), P(4f, 3f), P(4f, 17f), P(11f, 17f));
                Line(9f, 10f, 17f, 10f);
                Poly(P(13.5f, 6.5f), P(17f, 10f), P(13.5f, 13.5f));
                break;

            case ShopIconKind.Monitor:
                Box(2.5f, 3.5f, 15f, 10.5f);
                Line(10f, 14f, 10f, 17f);
                Line(6.5f, 17f, 13.5f, 17f);
                break;

            case ShopIconKind.Speaker:
                Poly(P(3.5f, 8f), P(6.5f, 8f), P(10.5f, 4.5f), P(10.5f, 15.5f), P(6.5f, 12f), P(3.5f, 12f), P(3.5f, 8f));
                Arc(11f, 10f, 3.4f, -MathF.PI * 0.32f, MathF.PI * 0.32f, 10);
                Arc(11f, 10f, 6.0f, -MathF.PI * 0.36f, MathF.PI * 0.36f, 12);
                break;

            case ShopIconKind.Music:
                Dot(6.5f, 15f, 2f);
                Dot(14.5f, 13.5f, 2f);
                Line(8.3f, 15f, 8.3f, 5f);
                Line(16.3f, 13.5f, 16.3f, 3.5f);
                Line(8.3f, 5f, 16.3f, 3.5f);
                break;

            case ShopIconKind.Bell:
                Arc(10f, 9.5f, 4.5f, MathF.PI, MathF.Tau, 14);
                Line(5.5f, 9.5f, 4.5f, 14f);
                Line(14.5f, 9.5f, 15.5f, 14f);
                Line(3.5f, 14f, 16.5f, 14f);
                Dot(10f, 16.2f, 1.3f);
                Line(10f, 3.5f, 10f, 5f);
                break;

            case ShopIconKind.Sliders:
                Line(5f, 3f, 5f, 17f);
                Dot(5f, 7.5f, 2f);
                Line(10f, 3f, 10f, 17f);
                Dot(10f, 13f, 2f);
                Line(15f, 3f, 15f, 17f);
                Dot(15f, 6.5f, 2f);
                break;

            case ShopIconKind.Reset:
                Arc(10f, 10f, 6.2f, -MathF.PI * 0.72f, MathF.PI * 0.85f, 18);
                Poly(P(3.8f, 4.2f), P(4.2f, 8.2f), P(8.2f, 7.5f));
                break;

            case ShopIconKind.Check:
                Poly(P(4f, 10.5f), P(8.5f, 15f), P(16.5f, 5.5f));
                break;

            case ShopIconKind.Warn:
                Poly(P(10f, 3f), P(17.5f, 16.5f), P(2.5f, 16.5f), P(10f, 3f));
                Line(10f, 8f, 10f, 12f);
                Dot(10f, 14.3f, 1.05f);
                break;

            case ShopIconKind.ChevronRight:
                Poly(P(7f, 4.5f), P(13f, 10f), P(7f, 15.5f));
                break;

            case ShopIconKind.ChevronDown:
                Poly(P(4.5f, 7f), P(10f, 13f), P(15.5f, 7f));
                break;

            case ShopIconKind.ChevronUp:
                Poly(P(4.5f, 13f), P(10f, 7f), P(15.5f, 13f));
                break;

            case ShopIconKind.Info:
                Arc(10f, 10f, 7.2f, 0f, MathF.Tau, 20);
                Dot(10f, 6.2f, 1.1f);
                Line(10f, 9.5f, 10f, 14.5f);
                break;
        }
    }

    public static void DrawCountBadge(CanvasItem canvas, Vector2 center, int count)
    {
        if (count <= 0) return;

        string txt = count > 99 ? "99+" : count.ToString();
        canvas.DrawCircle(center, 7.5f, ShopTheme.StampRed);
        canvas.DrawString(
            ShopTheme.FontSemibold,
            center + new Vector2(-13f, 3.5f),
            txt,
            HorizontalAlignment.Center,
            26f,
            11,
            Colors.White);
    }

    public static VectorIconControl IconGlyph(
        ShopIconKind kind,
        float size = 16f,
        Color? color = null,
        float strokeWidth = 1.6f)
    {
        return new VectorIconControl
        {
            Kind = kind,
            IconSize = size,
            IconColor = color ?? ShopTheme.Ink,
            StrokeWidth = strokeWidth
        };
    }

    public static VectorIconButton IconButton(
        ShopIconKind kind,
        string name,
        string tooltip,
        bool darkSurface = false,
        bool useStagePalette = false,
        float width = 36f,
        float height = 32f,
        int count = -1)
    {
        var w = MathF.Max(36f, width);
        var h = MathF.Max(32f, height);
        return new VectorIconButton
        {
            Kind = kind,
            Name = name,
            TooltipText = tooltip,
            AccessibilityName = tooltip,
            DarkSurface = darkSurface,
            UseStagePalette = useStagePalette,
            CustomMinimumSize = new Vector2(w, h),
            Count = count
        };
    }

    public static IconActionButton CreateActionButton(
        ShopIconKind kind,
        string text,
        string name = "",
        bool stamp = false,
        bool paper = false,
        bool active = false,
        bool hasNotice = false,
        int padH = 14,
        int padV = 6,
        int fontSize = 15,
        float minWidth = 0f,
        float minHeight = 36f,
        float iconSize = 16f,
        float iconGap = 6f,
        string? tooltip = null,
        HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        var btn = new IconActionButton
        {
            Name = name,
            Text = text,
            IconKind = kind,
            IconSize = iconSize,
            IconGap = iconGap,
            Alignment = alignment,
            CustomMinimumSize = new Vector2(minWidth, minHeight),
            TooltipText = tooltip ?? string.Empty
        };

        if (stamp)
        {
            btn.ApplyStampStyle(padH, padV, fontSize);
        }
        else if (paper)
        {
            btn.ApplyPaperStyle(padH, padV, fontSize);
        }
        else
        {
            btn.ApplyStageStyle(active, hasNotice, padH, padV, fontSize);
        }

        return btn;
    }

    public static (HBoxContainer Row, VectorIconControl Icon, Label Label) IconMetricChip(
        ShopIconKind kind,
        string text,
        int fontSize = 14,
        Color? iconColor = null,
        Color? textColor = null,
        Font? font = null,
        float iconSize = 16f,
        string? tooltip = null,
        bool heading = false,
        Control.MouseFilterEnum? mouseFilter = null)
    {
        var filter = mouseFilter ?? (string.IsNullOrEmpty(tooltip) ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop);
        var row = new HBoxContainer
        {
            MouseFilter = filter,
            TooltipText = tooltip ?? string.Empty,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        row.AddThemeConstantOverride("separation", 5);

        var icon = new VectorIconControl
        {
            Kind = kind,
            IconSize = iconSize,
            IconColor = iconColor ?? textColor ?? ShopTheme.Ink,
            StrokeWidth = iconSize >= 18f ? 1.8f : 1.5f,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        row.AddChild(icon);

        var label = heading
            ? ShopTheme.MakeHeading(text, fontSize, textColor ?? ShopTheme.Ink, font)
            : ShopTheme.MakeLabel(text, fontSize, textColor ?? ShopTheme.Ink, font);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.AddChild(label);

        return (row, icon, label);
    }

    public partial class VectorIconControl : Control
    {
        private ShopIconKind _kind;
        private Color _iconColor = ShopTheme.Ink;
        private float _iconSize = 16f;
        private float _strokeWidth = 1.6f;

        public ShopIconKind Kind
        {
            get => _kind;
            set { _kind = value; QueueRedraw(); }
        }

        public Color IconColor
        {
            get => _iconColor;
            set { _iconColor = value; QueueRedraw(); }
        }

        public float IconSize
        {
            get => _iconSize;
            set
            {
                _iconSize = MathF.Max(8f, value);
                CustomMinimumSize = new Vector2(_iconSize, _iconSize);
                QueueRedraw();
            }
        }

        public float StrokeWidth
        {
            get => _strokeWidth;
            set { _strokeWidth = value; QueueRedraw(); }
        }

        public VectorIconControl()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            CustomMinimumSize = new Vector2(_iconSize, _iconSize);
        }

        public override void _Draw()
        {
            var side = MathF.Min(Size.X, Size.Y);
            if (side <= 0.5f) side = _iconSize;
            var drawSide = MathF.Min(side, _iconSize);
            var rect = new Rect2((Size - new Vector2(drawSide, drawSide)) * 0.5f, new Vector2(drawSide, drawSide));
            ShopIcons.DrawIcon(this, _kind, rect, _iconColor, _strokeWidth);
        }
    }

    public partial class VectorIconButton : Button
    {
        private ShopIconKind _kind;
        private int _count = -1;
        private bool _active;
        private bool _darkSurface;
        private bool _useStagePalette;
        private bool _hasNotice;
        private Color? _colorOverride;
        private float _iconSize = 20f;

        public ShopIconKind Kind { get => _kind; set { _kind = value; QueueRedraw(); } }
        public int Count { get => _count; set { _count = value; QueueRedraw(); } }
        public bool Active { get => _active; set { _active = value; QueueRedraw(); } }
        public bool DarkSurface { get => _darkSurface; set { _darkSurface = value; QueueRedraw(); } }
        public bool UseStagePalette { get => _useStagePalette; set { _useStagePalette = value; QueueRedraw(); } }
        public bool HasNotice { get => _hasNotice; set { _hasNotice = value; QueueRedraw(); } }
        public Color? ColorOverride { get => _colorOverride; set { _colorOverride = value; QueueRedraw(); } }
        public float IconSize { get => _iconSize; set { _iconSize = value; QueueRedraw(); } }

        public VectorIconButton()
        {
            Flat = true;
            FocusMode = FocusModeEnum.None;
            CustomMinimumSize = new Vector2(36, 32);
            MouseDefaultCursorShape = CursorShape.PointingHand;

            foreach (var slot in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            {
                AddThemeStyleboxOverride(slot, new StyleBoxEmpty());
            }

            MouseEntered += QueueRedraw;
            MouseExited += QueueRedraw;
            FocusEntered += QueueRedraw;
            FocusExited += QueueRedraw;
        }

        public override void _Draw()
        {
            var s = Size;
            var mode = GetDrawMode();

            Color bg;
            Color? border = null;
            Color ink;

            if (_darkSurface)
            {
                if (Disabled)
                {
                    bg = new Color(0.16f, 0.11f, 0.07f, 0.45f);
                    ink = new Color("9B8C7B");
                }
                else if (_active)
                {
                    bg = new Color(0.22f, 0.15f, 0.10f, 0.96f);
                    border = ShopTheme.StageInkBrass;
                    ink = new Color("F2C98A");
                }
                else if (mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed)
                {
                    bg = new Color(0.10f, 0.07f, 0.05f, 0.96f);
                    ink = new Color("FFF6E6");
                }
                else if (mode == BaseButton.DrawMode.Hover)
                {
                    bg = new Color(0.24f, 0.17f, 0.11f, 0.94f);
                    ink = new Color("FFF6E6");
                }
                else
                {
                    bg = new Color(0.16f, 0.11f, 0.07f, 0.90f);
                    ink = new Color("E8DDCB");
                }

                if (HasFocus())
                {
                    border = ShopTheme.StageInkBrass;
                }
            }
            else
            {
                var baseSurface = _useStagePalette ? ShopTheme.StageSurface : Colors.Transparent;
                var hoverSurface = _useStagePalette ? ShopTheme.StageHover : ShopTheme.PaperHover;
                var baseBorder = _useStagePalette
                    ? (_hasNotice ? ShopTheme.StageRuleStrong : ShopTheme.StageRule)
                    : Colors.Transparent;

                if (Disabled)
                {
                    bg = _useStagePalette ? ShopTheme.StageDisabled : Colors.Transparent;
                    ink = ShopTheme.InkMuted;
                    border = _useStagePalette ? ShopTheme.StageRule : null;
                }
                else if (_active)
                {
                    bg = ShopTheme.StampRed;
                    border = ShopTheme.StageInkBrass;
                    ink = Colors.White;
                }
                else if (mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed)
                {
                    bg = _useStagePalette ? ShopTheme.StampRedPressed : ShopTheme.PaperRule;
                    border = _useStagePalette ? ShopTheme.StageRuleStrong : null;
                    ink = _useStagePalette ? Colors.White : ShopTheme.StampRedPressed;
                }
                else if (mode == BaseButton.DrawMode.Hover)
                {
                    bg = hoverSurface;
                    border = _useStagePalette ? ShopTheme.StageRuleStrong : null;
                    ink = _useStagePalette ? ShopTheme.Ink : ShopTheme.StampRed;
                }
                else
                {
                    bg = baseSurface;
                    border = _useStagePalette ? baseBorder : null;
                    ink = _useStagePalette ? (_hasNotice ? ShopTheme.StampRed : ShopTheme.Ink) : ShopTheme.InkSecondary;
                }

                if (HasFocus())
                {
                    border = ShopTheme.StampRed;
                }
            }

            if (bg.A > 0f)
            {
                DrawRect(new Rect2(Vector2.Zero, s), bg);
            }
            if (border is { A: > 0f } b)
            {
                DrawRect(new Rect2(0.5f, 0.5f, MathF.Max(1f, s.X - 1f), MathF.Max(1f, s.Y - 1f)), b, false, 1f);
            }

            var finalInk = _colorOverride ?? ink;
            var iconRect = new Rect2((s - new Vector2(_iconSize, _iconSize)) * 0.5f, new Vector2(_iconSize, _iconSize));
            ShopIcons.DrawIcon(this, _kind, iconRect, finalInk, DefaultStroke);

            if (_count > 0)
            {
                ShopIcons.DrawCountBadge(this, new Vector2(s.X - 10f, 9.5f), _count);
            }
        }
    }

    public partial class IconActionButton : Button
    {
        private ShopIconKind _iconKind;
        private float _iconSize = 16f;
        private float _iconGap = 6f;
        private bool _iconVisible = true;
        private int _basePadH = 14;
        private int _basePadV = 6;

        public ShopIconKind IconKind
        {
            get => _iconKind;
            set { _iconKind = value; QueueRedraw(); }
        }

        public float IconSize
        {
            get => _iconSize;
            set { _iconSize = MathF.Max(10f, value); RefreshContentMargins(); QueueRedraw(); }
        }

        public float IconGap
        {
            get => _iconGap;
            set { _iconGap = MathF.Max(2f, value); RefreshContentMargins(); QueueRedraw(); }
        }

        public bool IconVisible
        {
            get => _iconVisible;
            set { _iconVisible = value; RefreshContentMargins(); QueueRedraw(); }
        }

        public float EffectiveLeftMargin =>
            _iconVisible ? MathF.Max(30f, _basePadH + _iconSize + _iconGap) : _basePadH;

        public IconActionButton()
        {
            FocusMode = FocusModeEnum.None;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            MouseEntered += QueueRedraw;
            MouseExited += QueueRedraw;
        }

        public void ApplyStampStyle(int padH = 14, int padV = 6, int fontSize = 15)
        {
            _basePadH = padH;
            _basePadV = padV;
            ShopTheme.StyleStampButton(this, padH, padV, fontSize);
            RefreshContentMargins();
            QueueRedraw();
        }

        public void ApplyPaperStyle(int padH = 12, int padV = 6, int fontSize = 14)
        {
            _basePadH = padH;
            _basePadV = padV;
            ShopTheme.StylePaperButton(this, padH, padV, fontSize);
            RefreshContentMargins();
            QueueRedraw();
        }

        public void ApplyStageStyle(
            bool active = false,
            bool hasNotice = false,
            int padH = 10,
            int padV = 4,
            int fontSize = 13,
            Font? font = null)
        {
            _basePadH = padH;
            _basePadV = padV;
            ShopTheme.StyleStageButton(this, active, hasNotice, padH, padV, fontSize, font);
            // Ensure pressed text on StampRedPressed has high contrast.
            AddThemeColorOverride("font_pressed_color", Colors.White);
            AddThemeColorOverride("font_hover_pressed_color", Colors.White);
            RefreshContentMargins();
            QueueRedraw();
        }

        public void ApplyModeTabStyle(
            bool active,
            Color? activeBg = null,
            Color? activeHoverBg = null,
            Color? activeBorder = null,
            int padH = 14,
            int padV = 5,
            int fontSize = 14,
            bool paperInactive = false)
        {
            _basePadH = padH;
            _basePadV = padV;
            if (active)
            {
                var bg = activeBg ?? new Color("35241A");
                var hover = activeHoverBg ?? bg;
                var border = activeBorder ?? ShopTheme.StageInkBrass;
                AddThemeFontOverride("font", ShopTheme.FontSemibold);
                AddThemeFontSizeOverride("font_size", fontSize);
                AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(bg, border, ShopTheme.RadiusSmall, padH, padV, 1));
                AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(hover, border, ShopTheme.RadiusSmall, padH, padV, 1));
                AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(bg, border, ShopTheme.RadiusSmall, padH, padV, 1));
                AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(hover, ShopTheme.StampRed, ShopTheme.RadiusSmall, padH, padV, 1));
                AddThemeStyleboxOverride("disabled", ShopTheme.MakeBox(ShopTheme.StageDisabled, ShopTheme.StageRule, ShopTheme.RadiusSmall, padH, padV, 1));
                AddThemeColorOverride("font_color", ShopTheme.PaperBg);
                AddThemeColorOverride("font_hover_color", Colors.White);
                AddThemeColorOverride("font_pressed_color", ShopTheme.PaperBg);
                AddThemeColorOverride("font_hover_pressed_color", ShopTheme.PaperBg);
                AddThemeColorOverride("font_disabled_color", ShopTheme.InkMuted);
            }
            else if (paperInactive)
            {
                ShopTheme.StylePaperButton(this, padH, padV, fontSize);
            }
            else
            {
                ShopTheme.StyleStageButton(this, active: false, hasNotice: false, padH: padH, padV: padV, fontSize: fontSize);
                AddThemeColorOverride("font_pressed_color", Colors.White);
                AddThemeColorOverride("font_hover_pressed_color", Colors.White);
            }

            RefreshContentMargins();
            QueueRedraw();
        }

        private void RefreshContentMargins()
        {
            float leftMargin = EffectiveLeftMargin;
            foreach (var slot in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            {
                if (GetThemeStylebox(slot) is StyleBox sb)
                {
                    sb.ContentMarginLeft = leftMargin;
                    sb.ContentMarginRight = _basePadH;
                    sb.ContentMarginTop = _basePadV;
                    sb.ContentMarginBottom = _basePadV;
                }
            }
        }

        public override void _Draw()
        {
            if (!_iconVisible) return;

            var mode = GetDrawMode();
            var ink = Disabled
                ? GetThemeColor("font_disabled_color")
                : mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed
                    ? GetThemeColor("font_pressed_color")
                    : mode == BaseButton.DrawMode.Hover
                        ? GetThemeColor("font_hover_color")
                        : GetThemeColor("font_color");

            float leftMargin = EffectiveLeftMargin;
            float iconX = _basePadH;

            if (Alignment == HorizontalAlignment.Center && !string.IsNullOrEmpty(Text))
            {
                var font = GetThemeFont("font") ?? ShopTheme.FontRegular;
                int fontSize = GetThemeFontSize("font_size");
                float textW = font.GetStringSize(Text, HorizontalAlignment.Left, -1, fontSize).X;
                float availW = MathF.Max(0f, Size.X - leftMargin - _basePadH);
                float textLeft = leftMargin + MathF.Max(0f, (availW - textW) * 0.5f);
                iconX = MathF.Max(_basePadH, textLeft - _iconGap - _iconSize);
            }
            else if (Alignment == HorizontalAlignment.Right && !string.IsNullOrEmpty(Text))
            {
                var font = GetThemeFont("font") ?? ShopTheme.FontRegular;
                int fontSize = GetThemeFontSize("font_size");
                float textW = font.GetStringSize(Text, HorizontalAlignment.Left, -1, fontSize).X;
                float textLeft = MathF.Max(leftMargin, Size.X - _basePadH - textW);
                iconX = MathF.Max(_basePadH, textLeft - _iconGap - _iconSize);
            }

            float iconY = (Size.Y - _iconSize) * 0.5f;
            float stroke = _iconSize <= 14f ? 1.5f : 1.65f;
            ShopIcons.DrawIcon(this, _iconKind, new Rect2(iconX, iconY, _iconSize, _iconSize), ink, stroke);
        }
    }
}
