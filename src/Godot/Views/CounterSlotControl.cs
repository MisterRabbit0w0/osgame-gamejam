using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public enum CounterDropHoverState
{
    None,
    Valid,
    Swap,
    Blocked
}

public partial class CounterSlotControl : Control
{
    public event Action<CounterItem?, ItemDef?>? CounterHovered;

    private GameSession? _session;
    private ShopDragController? _dragController;

    private CounterDropHoverState _dropHover = CounterDropHoverState.None;
    private CounterMatchStatus _matchStatus = CounterMatchStatus.NotSellingVisit;
    private bool _isBuyingVisit;
    private bool _isDraggingOut;
    private bool _isHovered;

    private float _shakeTimer;
    private float _shakeOffsetX;
    private float _errorFlashTimer;
    private string? _flashTag;

    public bool IsOccupied => _session?.State.CounterItem is not null;

    public void Bind(GameSession session, ShopDragController dragController)
    {
        _session = session;
        _dragController = dragController;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(220, 124);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseEntered += OnMouseEntered;
        MouseExited += OnMouseExited;
    }

    public void Refresh(CounterMatchStatus matchStatus, bool isBuyingVisit)
    {
        _matchStatus = matchStatus;
        _isBuyingVisit = isBuyingVisit;
        MouseDefaultCursorShape = IsOccupied ? CursorShape.PointingHand : CursorShape.Arrow;
        if (IsOccupied && _session?.State.CounterItem is { } counter && _session.Data.GetItem(counter.ItemId) is { } def)
        {
            TooltipText = $"{def.Name} · 售 ¥{def.SellPrice}";
        }
        else
        {
            TooltipText = isBuyingVisit ? "收购暂放位" : "出售柜台";
        }
        QueueRedraw();
    }

    public void SetDropHover(CounterDropHoverState state)
    {
        if (_dropHover == state) return;
        _dropHover = state;
        QueueRedraw();
    }

    public void SetDraggingOut(bool draggingOut)
    {
        if (_isDraggingOut == draggingOut) return;
        _isDraggingOut = draggingOut;
        QueueRedraw();
    }

    public void PlayRejectShake(string? terseTag = null)
    {
        _shakeTimer = 0.28f;
        _errorFlashTimer = 0.95f;
        _flashTag = terseTag;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool redraw = false;

        if (_shakeTimer > 0f)
        {
            _shakeTimer = Math.Max(0f, _shakeTimer - dt);
            float progress = _shakeTimer / 0.28f;
            _shakeOffsetX = _shakeTimer > 0f
                ? Mathf.Sin(progress * Mathf.Pi * 5f) * 6f * progress
                : 0f;
            redraw = true;
        }

        if (_errorFlashTimer > 0f)
        {
            _errorFlashTimer = Math.Max(0f, _errorFlashTimer - dt);
            if (_errorFlashTimer <= 0f)
            {
                _flashTag = null;
            }
            redraw = true;
        }

        if (redraw)
        {
            QueueRedraw();
        }
    }

    private void OnMouseEntered()
    {
        _isHovered = true;
        if (_session?.State.CounterItem is { } counter)
        {
            CounterHovered?.Invoke(counter, _session.Data.GetItem(counter.ItemId));
        }
        QueueRedraw();
    }

    private void OnMouseExited()
    {
        _isHovered = false;
        CounterHovered?.Invoke(null, null);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_session is null) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            var counter = _session.State.CounterItem;
            if (counter is not null && _dragController is not null)
            {
                var def = _session.Data.GetItem(counter.ItemId);
                if (def is not null)
                {
                    var globalPos = GetGlobalRect().Position + mb.Position;
                    _dragController.BeginPointerPress(
                        DragSourceKind.Counter,
                        counter.InstanceId,
                        counter.ItemId,
                        def,
                        counter.Width,
                        counter.Height,
                        globalPos,
                        grabOffsetInGridPixels: null);
                    AcceptEvent();
                }
            }
        }
    }

    public override void _Draw()
    {
        var rect = new Rect2(new Vector2(_shakeOffsetX, 0), Size);
        var counter = _session?.State.CounterItem;
        var def = counter is not null ? _session?.Data.GetItem(counter.ItemId) : null;
        if (def is not null && _session is not null && _session.Economy.IsMemorialStorageItem(def))
        {
            counter = null;
            def = null;
        }

        // Recessed wooden-countertop surface
        Color bg = ShopTheme.CounterRecessBg;
        Color border = ShopTheme.CounterRecessBorder;
        float borderWidth = 1.5f;

        if (_errorFlashTimer > 0f)
        {
            bg = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DangerInk, 0.06f);
            border = ShopTheme.DangerInk;
            borderWidth = 2f;
        }
        else if (_dropHover == CounterDropHoverState.Valid)
        {
            bg = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DropValidBorder, 0.14f);
            border = ShopTheme.PineInk;
            borderWidth = 2f;
        }
        else if (_dropHover == CounterDropHoverState.Swap)
        {
            bg = ShopTheme.CounterRecessBg.Lerp(ShopTheme.StageInkBrass, 0.14f);
            border = ShopTheme.StageInkBrass;
            borderWidth = 2f;
        }
        else if (_dropHover == CounterDropHoverState.Blocked)
        {
            bg = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DangerInk, 0.08f);
            border = ShopTheme.DangerInk;
            borderWidth = 2f;
        }
        else if (counter is not null)
        {
            if (_matchStatus == CounterMatchStatus.Matched)
            {
                border = ShopTheme.PineInk;
                borderWidth = 2f;
            }
            else if (_matchStatus == CounterMatchStatus.Mismatched)
            {
                border = ShopTheme.DangerInk;
                borderWidth = 2f;
            }
            else if (_isHovered)
            {
                border = ShopTheme.InkSecondary;
                borderWidth = 2f;
            }
        }

        DrawRect(rect, bg);
        DrawRect(rect, border, false, borderWidth);

        // Subtle inner counter edge shadow
        DrawLine(
            rect.Position + new Vector2(2, 2),
            rect.Position + new Vector2(rect.Size.X - 2, 2),
            new Color(0.20f, 0.12f, 0.06f, 0.18f),
            2f);

        // Top strip: directional vector icon on left + status icon/tag on right
        ShopIcons.DrawIcon(
            this,
            _isBuyingVisit ? ShopIconKind.ArrowIn : ShopIconKind.ArrowOut,
            new Rect2(rect.Position + new Vector2(9, 4), new Vector2(16, 16)),
            ShopTheme.InkSecondary,
            1.5f);

        string? statusTag = null;
        Color statusColor = ShopTheme.InkMuted;
        ShopIconKind? statusIcon = null;

        if (!string.IsNullOrEmpty(_flashTag))
        {
            statusTag = _flashTag;
            statusColor = ShopTheme.DangerInk;
            statusIcon = ShopIconKind.Warn;
        }
        else if (_dropHover == CounterDropHoverState.Swap)
        {
            statusTag = "互换";
            statusColor = ShopTheme.Ink;
        }
        else if (_dropHover == CounterDropHoverState.Blocked)
        {
            statusTag = "仓库已满";
            statusColor = ShopTheme.DangerInk;
            statusIcon = ShopIconKind.Warn;
        }
        else if (counter is not null)
        {
            if (_matchStatus == CounterMatchStatus.Matched)
            {
                statusTag = "可售";
                statusColor = ShopTheme.PineInk;
                statusIcon = ShopIconKind.Check;
            }
            else if (_matchStatus == CounterMatchStatus.Mismatched)
            {
                statusTag = "物品不符";
                statusColor = ShopTheme.DangerInk;
                statusIcon = ShopIconKind.Warn;
            }
        }

        if (statusIcon.HasValue)
        {
            ShopIcons.DrawIcon(
                this,
                statusIcon.Value,
                new Rect2(rect.Position + new Vector2(rect.Size.X - 24, 5), new Vector2(14, 14)),
                statusColor,
                1.6f);
        }

        if (!string.IsNullOrEmpty(statusTag))
        {
            float rightPad = statusIcon.HasValue ? 28f : 10f;
            DrawString(
                ShopTheme.FontSemibold,
                rect.Position + new Vector2(rect.Size.X - 100f - rightPad, 18),
                statusTag,
                HorizontalAlignment.Right,
                100f,
                12,
                statusColor);
        }

        // Content area below header
        var bodyRect = new Rect2(rect.Position + new Vector2(10, 26), new Vector2(rect.Size.X - 20, rect.Size.Y - 34));

        if (counter is null || def is null)
        {
            // Tactile etched empty slot frame (purely visual game affordance, zero guide text)
            DrawDashedSlotFrame(bodyRect, new Color(ShopTheme.PaperRuleStrong.R, ShopTheme.PaperRuleStrong.G, ShopTheme.PaperRuleStrong.B, 0.65f));
            return;
        }

        float alpha = _isDraggingOut ? 0.28f : 1.0f;

        // Item sprite tile (left side of counter body)
        float iconBoxSize = Math.Min(78f, bodyRect.Size.Y - 4f);
        var iconRect = new Rect2(
            bodyRect.Position.X,
            bodyRect.Position.Y + (bodyRect.Size.Y - iconBoxSize) * 0.5f,
            iconBoxSize,
            iconBoxSize);

        if (!_isDraggingOut)
        {
            DrawRect(new Rect2(iconRect.Position + new Vector2(2, 3), iconRect.Size), new Color(0f, 0f, 0f, 0.16f));
        }
        DrawRect(iconRect, new Color(ShopTheme.IconTileBg.R, ShopTheme.IconTileBg.G, ShopTheme.IconTileBg.B, alpha));
        DrawRect(iconRect, new Color(ShopTheme.PaperRuleStrong.R, ShopTheme.PaperRuleStrong.G, ShopTheme.PaperRuleStrong.B, alpha), false, 1.5f);

        var tex = AssetCatalog.GetItemIcon(counter.ItemId);
        if (tex is not null)
        {
            float pad = 2f;
            var avail = iconRect.Size - new Vector2(pad * 2f, pad * 2f);
            var texSize = tex.GetSize();
            float scale = Math.Min(avail.X / Math.Max(1f, texSize.X), avail.Y / Math.Max(1f, texSize.Y));
            var drawSize = texSize * scale;
            var drawPos = iconRect.Position + (iconRect.Size - drawSize) * 0.5f;
            DrawTextureRect(tex, new Rect2(drawPos, drawSize), false, new Color(1f, 1f, 1f, alpha));
        }
        else
        {
            var glyph = string.IsNullOrEmpty(def.Name) ? "物" : def.Name[..1];
            DrawString(
                ShopTheme.FontSemibold,
                iconRect.Position + new Vector2(0, iconRect.Size.Y * 0.62f),
                glyph,
                HorizontalAlignment.Center,
                iconRect.Size.X,
                28,
                new Color(ShopTheme.InkSecondary.R, ShopTheme.InkSecondary.G, ShopTheme.InkSecondary.B, alpha));
        }

        // Compact tabular info beside icon
        float textX = iconRect.End.X + 12f;
        float textW = Math.Max(40f, bodyRect.End.X - textX);
        var ink = new Color(ShopTheme.Ink.R, ShopTheme.Ink.G, ShopTheme.Ink.B, alpha);
        var sec = new Color(ShopTheme.InkSecondary.R, ShopTheme.InkSecondary.G, ShopTheme.InkSecondary.B, alpha);
        var muted = new Color(ShopTheme.InkMuted.R, ShopTheme.InkMuted.G, ShopTheme.InkMuted.B, alpha);

        DrawString(
            ShopTheme.FontSemibold,
            new Vector2(textX, bodyRect.Position.Y + 24),
            def.Name,
            HorizontalAlignment.Left,
            textW,
            16,
            ink);

        DrawString(
            ShopTheme.FontSemibold,
            new Vector2(textX, bodyRect.Position.Y + 48),
            $"售 ¥{def.SellPrice}",
            HorizontalAlignment.Left,
            textW,
            15,
            _matchStatus == CounterMatchStatus.Matched ? new Color(ShopTheme.PineInk.R, ShopTheme.PineInk.G, ShopTheme.PineInk.B, alpha) : ink);


        // Mini footprint grid visual indicator (1x1..2x2 blocks)
        float cellDot = 6f;
        float dotGap = 2f;
        float dotsX = bodyRect.End.X - (2 * cellDot + dotGap) - 2f;
        float dotsY = bodyRect.End.Y - (2 * cellDot + dotGap) - 2f;
        for (int gy = 0; gy < 2; gy++)
        {
            for (int gx = 0; gx < 2; gx++)
            {
                bool filled = gx < counter.Width && gy < counter.Height;
                var dRect = new Rect2(dotsX + gx * (cellDot + dotGap), dotsY + gy * (cellDot + dotGap), cellDot, cellDot);
                DrawRect(dRect, filled ? sec : new Color(muted.R, muted.G, muted.B, 0.25f * alpha));
            }
        }
    }

    private void DrawDashedSlotFrame(Rect2 rect, Color color)
    {
        const float dash = 7f;
        const float gap = 5f;
        DrawDashedLine(rect.Position, new Vector2(rect.End.X, rect.Position.Y), color, 1.5f, dash, gap);
        DrawDashedLine(new Vector2(rect.End.X, rect.Position.Y), rect.End, color, 1.5f, dash, gap);
        DrawDashedLine(rect.End, new Vector2(rect.Position.X, rect.End.Y), color, 1.5f, dash, gap);
        DrawDashedLine(new Vector2(rect.Position.X, rect.End.Y), rect.Position, color, 1.5f, dash, gap);
    }

    private void DrawDashedLine(Vector2 from, Vector2 to, Color color, float width, float dashLen, float gapLen)
    {
        var delta = to - from;
        float len = delta.Length();
        if (len <= 0.01f) return;
        var dir = delta / len;
        float pos = 0f;
        while (pos < len)
        {
            float end = Math.Min(len, pos + dashLen);
            DrawLine(from + dir * pos, from + dir * end, color, width);
            pos += dashLen + gapLen;
        }
    }
}
