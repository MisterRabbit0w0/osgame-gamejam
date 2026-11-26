using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI.Views;

public enum DragSourceKind
{
    Warehouse,
    Counter
}

public sealed record DragPayload(
    DragSourceKind Source,
    string InstanceId,
    string ItemId,
    ItemDef ItemDef,
    int Width,
    int Height,
    Vector2 GrabOffsetPixels);

public partial class ShopDragController : Control
{
    private const float DragThresholdPx = 5f;

    public Func<bool>? IsBlocked { get; set; }

    public event Action<DragPayload, int, int>? DroppedOnWarehouse;
    public event Action<DragPayload>? DroppedOnCounter;
    public event Action<DragPayload>? DroppedOnTrash;

    private WarehouseGridControl? _warehouse;
    private CounterSlotControl? _counter;
    private TrashBinControl? _trash;

    private DragPayload? _pending;
    private DragPayload? _active;
    private Vector2 _pressPos;
    private Vector2 _currentMousePos;
    private bool _isDragging;

    private bool _hoverTrash;
    private bool _hoverCounter;
    private bool _hoverWarehouse;
    private int _previewCellX = -1;
    private int _previewCellY = -1;
    private bool _previewValid;

    public bool IsDragging => _isDragging && _active is not null;
    public DragPayload? ActivePayload => _isDragging ? _active : null;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void BindTargets(
        WarehouseGridControl? warehouse,
        CounterSlotControl? counter,
        TrashBinControl? trash)
    {
        _warehouse = warehouse;
        _counter = counter;
        _trash = trash;
    }

    public void BeginPointerPress(
        DragSourceKind source,
        string instanceId,
        string itemId,
        ItemDef itemDef,
        int width,
        int height,
        Vector2 globalMousePos,
        Vector2? grabOffsetInGridPixels)
    {
        if (IsBlocked?.Invoke() == true) return;
        CancelDrag();

        Vector2 grabOffset;
        if (grabOffsetInGridPixels.HasValue)
        {
            grabOffset = grabOffsetInGridPixels.Value;
        }
        else
        {
            var sizePx = GetGhostSize(width, height);
            grabOffset = sizePx * 0.5f;
        }

        _pending = new DragPayload(source, instanceId, itemId, itemDef, width, height, grabOffset);
        _pressPos = globalMousePos;
        _currentMousePos = globalMousePos;
        _isDragging = false;
    }

    public void CancelDrag()
    {
        bool hadState = _pending is not null || _active is not null || _isDragging;
        _pending = null;
        _active = null;
        _isDragging = false;
        ClearHoverTargets();
        if (hadState)
        {
            NotifyTargetsDragState(null);
            QueueRedraw();
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree() || IsBlocked?.Invoke() == true)
        {
            if (_pending is not null || _isDragging)
            {
                CancelDrag();
            }
            return;
        }

        if (_pending is null && !_isDragging) return;

        if (@event is InputEventMouseMotion mm)
        {
            _currentMousePos = mm.Position;

            if (!_isDragging && _pending is not null)
            {
                if (_currentMousePos.DistanceTo(_pressPos) >= DragThresholdPx)
                {
                    _active = _pending;
                    _pending = null;
                    _isDragging = true;
                    NotifyTargetsDragState(_active);
                }
            }

            if (_isDragging && _active is not null)
            {
                UpdateDropTargetPreview(_currentMousePos);
                QueueRedraw();
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed && _isDragging)
            {
                CancelDrag();
                GetViewport().SetInputAsHandled();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
            {
                if (_isDragging && _active is not null)
                {
                    _currentMousePos = mb.Position;
                    UpdateDropTargetPreview(_currentMousePos);

                    var payload = _active;
                    bool dropTrash = _hoverTrash;
                    bool dropCounter = _hoverCounter;
                    bool dropWarehouse = _hoverWarehouse;
                    int cellX = _previewCellX;
                    int cellY = _previewCellY;

                    CancelDrag();

                    if (dropTrash)
                    {
                        DroppedOnTrash?.Invoke(payload);
                    }
                    else if (dropCounter)
                    {
                        DroppedOnCounter?.Invoke(payload);
                    }
                    else if (dropWarehouse)
                    {
                        DroppedOnWarehouse?.Invoke(payload, cellX, cellY);
                    }

                    GetViewport().SetInputAsHandled();
                }
                else if (_pending is not null)
                {
                    _pending = null;
                }
            }
            return;
        }

        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } && _isDragging)
        {
            CancelDrag();
            GetViewport().SetInputAsHandled();
        }
    }

    private Vector2 GetGhostSize(int width, int height)
    {
        if (_warehouse is not null)
        {
            return _warehouse.GetItemPixelSize(width, height);
        }
        const float fallbackCell = 54f;
        const float fallbackGap = 4f;
        return new Vector2(
            width * fallbackCell + (width - 1) * fallbackGap,
            height * fallbackCell + (height - 1) * fallbackGap);
    }

    private void NotifyTargetsDragState(DragPayload? active)
    {
        _warehouse?.SetDraggedSource(active is { Source: DragSourceKind.Warehouse } ? active.InstanceId : null);
        _counter?.SetDraggingOut(active is { Source: DragSourceKind.Counter });
        _trash?.SetDragActive(active is not null);
    }

    private void ClearHoverTargets()
    {
        _hoverTrash = false;
        _hoverCounter = false;
        _hoverWarehouse = false;
        _previewCellX = -1;
        _previewCellY = -1;
        _previewValid = false;

        _trash?.SetDropHover(false);
        _counter?.SetDropHover(CounterDropHoverState.None);
        _warehouse?.ClearDropPreview();
    }

    private void UpdateDropTargetPreview(Vector2 globalMousePos)
    {
        ClearHoverTargets();
        if (_active is null) return;

        if (_trash is not null && _trash.IsVisibleInTree() && _trash.GetGlobalRect().Grow(6f).HasPoint(globalMousePos))
        {
            _hoverTrash = true;
            _trash.SetDropHover(true);
            return;
        }

        if (_counter is not null && _counter.IsVisibleInTree() && _counter.GetGlobalRect().Grow(6f).HasPoint(globalMousePos))
        {
            _hoverCounter = true;
            if (_active.Source == DragSourceKind.Counter)
            {
                _counter.SetDropHover(CounterDropHoverState.None);
            }
            else if (_counter.IsOccupied)
            {
                bool canSwap = _warehouse?.CanSwapWithCounter(_active.InstanceId) ?? true;
                _counter.SetDropHover(canSwap ? CounterDropHoverState.Swap : CounterDropHoverState.Blocked);
            }
            else
            {
                _counter.SetDropHover(CounterDropHoverState.Valid);
            }
            return;
        }

        if (_warehouse is not null && _warehouse.IsVisibleInTree() &&
            _warehouse.TryComputeDropCell(globalMousePos, _active.GrabOffsetPixels, _active.Width, _active.Height, out int cx, out int cy))
        {
            string? ignoreId = _active.Source == DragSourceKind.Warehouse ? _active.InstanceId : null;
            bool valid = _warehouse.CanPlacePreview(_active.Width, _active.Height, cx, cy, ignoreId);
            _hoverWarehouse = true;
            _previewCellX = cx;
            _previewCellY = cy;
            _previewValid = valid;
            _warehouse.SetDropPreview(cx, cy, _active.Width, _active.Height, valid);
        }
    }

    public override void _Draw()
    {
        if (!_isDragging || _active is null) return;

        var ghostSize = GetGhostSize(_active.Width, _active.Height);
        var localPos = _currentMousePos - GetGlobalRect().Position - _active.GrabOffsetPixels;
        var rect = new Rect2(localPos, ghostSize);

        // Crisp drop shadow beneath dragged piece
        DrawRect(new Rect2(rect.Position + new Vector2(4, 6), rect.Size), new Color(0f, 0f, 0f, 0.34f));

        Color border = _hoverTrash
            ? ShopTheme.DropInvalidBorder
            : _hoverWarehouse
                ? (_previewValid ? ShopTheme.DropValidBorder : ShopTheme.DropInvalidBorder)
                : ShopTheme.StageInkBrass;

        DrawRect(rect, new Color(ShopTheme.IconTileBg.R, ShopTheme.IconTileBg.G, ShopTheme.IconTileBg.B, 0.94f));
        DrawRect(rect, border, false, 2f);

        var tex = AssetCatalog.GetItemIcon(_active.ItemId);
        if (tex is not null)
        {
            var pad = 6f;
            var avail = new Vector2(Math.Max(8f, rect.Size.X - pad * 2f), Math.Max(8f, rect.Size.Y - pad * 2f));
            var texSize = tex.GetSize();
            float scale = Math.Min(avail.X / Math.Max(1f, texSize.X), avail.Y / Math.Max(1f, texSize.Y));
            var drawSize = texSize * scale;
            var drawPos = rect.Position + (rect.Size - drawSize) * 0.5f;
            DrawTextureRect(tex, new Rect2(drawPos, drawSize), false, new Color(1f, 1f, 1f, 0.96f));
        }
        else
        {
            var glyph = string.IsNullOrEmpty(_active.ItemDef.Name) ? "物" : _active.ItemDef.Name[..1];
            DrawString(
                ShopTheme.FontSemibold,
                rect.Position + new Vector2(0, rect.Size.Y * 0.60f),
                glyph,
                HorizontalAlignment.Center,
                rect.Size.X,
                20,
                new Color(ShopTheme.InkSecondary.R, ShopTheme.InkSecondary.G, ShopTheme.InkSecondary.B, 0.96f));
        }

        // Compact footprint badge in top-left corner of ghost
        string sizeText = $"{_active.Width}×{_active.Height}";
        var badgeRect = new Rect2(rect.Position + new Vector2(3, 3), new Vector2(28, 15));
        DrawRect(badgeRect, new Color(0.11f, 0.08f, 0.06f, 0.86f));
        DrawString(
            ShopTheme.FontSemibold,
            badgeRect.Position + new Vector2(0, 12),
            sizeText,
            HorizontalAlignment.Center,
            badgeRect.Size.X,
            10,
            ShopTheme.PaperBg);
    }
}
