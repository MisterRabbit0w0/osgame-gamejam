using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class WarehouseGridControl : Control
{
    public const float CellGap = 4f;
    private const float BoardPad = 6f;

    public event Action<WarehouseItem?, ItemDef?>? ItemHovered;
    public event Action<WarehouseItem?, ItemDef?>? ItemSelected;

    private GameSession? _session;
    private ShopDragController? _dragController;

    private int _gridWidth = 6;
    private int _gridHeight = 5;
    private float _cellSize = 54f;
    private string? _hoveredInstanceId;
    private string? _selectedInstanceId;
    private string? _draggedInstanceId;

    private bool _hasDropPreview;
    private int _previewX;
    private int _previewY;
    private int _previewW;
    private int _previewH;
    private bool _previewValid;

    private string? _highlightMatchItemId;
    private ItemCategory? _highlightMatchCategory;

    public float CellSize => _cellSize;
    public string? SelectedInstanceId => _selectedInstanceId;
    public string? HoveredInstanceId => _hoveredInstanceId;

    public void Bind(GameSession session, ShopDragController dragController, float cellSize = 54f)
    {
        _session = session;
        _dragController = dragController;
        _cellSize = cellSize;
        MouseFilter = MouseFilterEnum.Stop;
        UpdateDimensions();
    }

    public override void _Ready()
    {
        MouseExited += OnMouseExited;
    }

    public void SetRequestedHighlight(string? itemId, ItemCategory? category)
    {
        _highlightMatchItemId = itemId;
        _highlightMatchCategory = category;
        QueueRedraw();
    }

    public void Refresh()
    {
        if (_session is null) return;
        UpdateDimensions();

        if (_selectedInstanceId is not null &&
            _session.Economy.GetWarehouseItem(_session.State, _selectedInstanceId) is null)
        {
            _selectedInstanceId = null;
        }
        if (_hoveredInstanceId is not null &&
            _session.Economy.GetWarehouseItem(_session.State, _hoveredInstanceId) is null)
        {
            _hoveredInstanceId = null;
        }

        QueueRedraw();
    }

    public void SetDraggedSource(string? instanceId)
    {
        if (_draggedInstanceId == instanceId) return;
        _draggedInstanceId = instanceId;
        QueueRedraw();
    }

    public void SetDropPreview(int x, int y, int width, int height, bool valid)
    {
        _hasDropPreview = true;
        _previewX = x;
        _previewY = y;
        _previewW = width;
        _previewH = height;
        _previewValid = valid;
        QueueRedraw();
    }

    public void ClearDropPreview()
    {
        if (!_hasDropPreview) return;
        _hasDropPreview = false;
        QueueRedraw();
    }

    public Vector2 GetItemPixelSize(int width, int height) =>
        new(
            width * _cellSize + Math.Max(0, width - 1) * CellGap,
            height * _cellSize + Math.Max(0, height - 1) * CellGap);

    public Rect2 GetItemLocalRect(int x, int y, int width, int height)
    {
        float pitch = _cellSize + CellGap;
        return new Rect2(
            new Vector2(BoardPad + x * pitch, BoardPad + y * pitch),
            GetItemPixelSize(width, height));
    }

    public Vector2 GetCellCenterGlobal(int x, int y)
    {
        var localRect = GetItemLocalRect(x, y, 1, 1);
        return GetGlobalRect().Position + localRect.GetCenter();
    }

    public Vector2 GetItemCenterGlobal(string instanceId)
    {
        if (_session is null) return Vector2.Zero;
        var item = _session.Economy.GetWarehouseItem(_session.State, instanceId);
        if (item is null) return Vector2.Zero;
        var localRect = GetItemLocalRect(item.X, item.Y, item.Width, item.Height);
        return GetGlobalRect().Position + localRect.GetCenter();
    }

    public bool TryComputeDropCell(
        Vector2 globalMousePos,
        Vector2 grabOffsetPixels,
        int itemWidth,
        int itemHeight,
        out int cellX,
        out int cellY)
    {
        var globalRect = GetGlobalRect();
        if (!globalRect.Grow(8f).HasPoint(globalMousePos))
        {
            cellX = -1;
            cellY = -1;
            return false;
        }

        var localMouse = globalMousePos - globalRect.Position - new Vector2(BoardPad, BoardPad);
        float pitch = _cellSize + CellGap;
        var ghostTopLeft = localMouse - grabOffsetPixels;

        int rawX = Mathf.FloorToInt((ghostTopLeft.X + pitch * 0.5f) / pitch);
        int rawY = Mathf.FloorToInt((ghostTopLeft.Y + pitch * 0.5f) / pitch);

        int maxX = Math.Max(0, _gridWidth - itemWidth);
        int maxY = Math.Max(0, _gridHeight - itemHeight);
        cellX = Math.Clamp(rawX, 0, maxX);
        cellY = Math.Clamp(rawY, 0, maxY);
        return true;
    }

    public bool CanPlacePreview(int width, int height, int x, int y, string? ignoreInstanceId)
    {
        if (_session is null) return false;
        return _session.Economy.CanPlaceInWarehouse(_session.State, width, height, x, y, ignoreInstanceId);
    }

    public bool CanSwapWithCounter(string warehouseInstanceId)
    {
        if (_session is null) return false;
        var st = _session.State;
        if (st.CounterItem is null) return true;
        var source = _session.Economy.GetWarehouseItem(st, warehouseInstanceId);
        if (source is null) return false;
        var counter = st.CounterItem;
        if (_session.Economy.CanPlaceInWarehouse(st, counter.Width, counter.Height, source.X, source.Y, ignoreInstanceId: source.InstanceId))
        {
            return true;
        }
        return _session.Economy.TryFindFreeSlot(st, counter.Width, counter.Height, out _, out _, ignoreInstanceId: source.InstanceId);
    }

    private void UpdateDimensions()
    {
        if (_session is not null)
        {
            _gridWidth = Math.Max(2, _session.State.WarehouseWidth);
            _gridHeight = Math.Max(2, _session.State.WarehouseHeight);
        }

        float totalW = BoardPad * 2f + _gridWidth * _cellSize + (_gridWidth - 1) * CellGap;
        float totalH = BoardPad * 2f + _gridHeight * _cellSize + (_gridHeight - 1) * CellGap;
        CustomMinimumSize = new Vector2(totalW, totalH);
        Size = CustomMinimumSize;
    }

    private WarehouseItem? HitTestItem(Vector2 localPos)
    {
        if (_session is null) return null;
        foreach (var item in _session.State.WarehouseItems)
        {
            if (_session.Economy.IsMemorialStorageItem(_session.Data, item.ItemId)) continue;
            if (GetItemLocalRect(item.X, item.Y, item.Width, item.Height).HasPoint(localPos))
            {
                return item;
            }
        }
        return null;
    }

    private void OnMouseExited()
    {
        if (_hoveredInstanceId is not null)
        {
            _hoveredInstanceId = null;
            ItemHovered?.Invoke(null, null);
            QueueRedraw();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_session is null) return;

        if (@event is InputEventMouseMotion mm)
        {
            var hit = HitTestItem(mm.Position);
            MouseDefaultCursorShape = hit is not null ? CursorShape.PointingHand : CursorShape.Arrow;
            if (!string.Equals(_hoveredInstanceId, hit?.InstanceId, StringComparison.Ordinal))
            {
                _hoveredInstanceId = hit?.InstanceId;
                var def = hit is not null ? _session.Data.GetItem(hit.ItemId) : null;
                ItemHovered?.Invoke(hit, def);
                QueueRedraw();
            }
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            var hit = HitTestItem(mb.Position);
            if (hit is not null)
            {
                var def = _session.Data.GetItem(hit.ItemId);
                _selectedInstanceId = hit.InstanceId;
                ItemSelected?.Invoke(hit, def);
                QueueRedraw();

                if (def is not null && _dragController is not null)
                {
                    var itemRect = GetItemLocalRect(hit.X, hit.Y, hit.Width, hit.Height);
                    var grabOffset = mb.Position - itemRect.Position;
                    var globalPos = GetGlobalRect().Position + mb.Position;
                    _dragController.BeginPointerPress(
                        DragSourceKind.Warehouse,
                        hit.InstanceId,
                        hit.ItemId,
                        def,
                        hit.Width,
                        hit.Height,
                        globalPos,
                        grabOffset);
                }
                AcceptEvent();
            }
            else if (_selectedInstanceId is not null)
            {
                _selectedInstanceId = null;
                ItemSelected?.Invoke(null, null);
                QueueRedraw();
            }
        }
    }

    public override void _Draw()
    {
        var boardRect = new Rect2(Vector2.Zero, Size);
        DrawRect(boardRect, ShopTheme.GridBoardBg);
        DrawRect(boardRect, ShopTheme.StageRule, false, 1f);

        // 1. Draw recessed empty shelf cells
        float pitch = _cellSize + CellGap;
        for (int cy = 0; cy < _gridHeight; cy++)
        {
            for (int cx = 0; cx < _gridWidth; cx++)
            {
                var cellRect = new Rect2(
                    BoardPad + cx * pitch,
                    BoardPad + cy * pitch,
                    _cellSize,
                    _cellSize);
                DrawRect(cellRect, ShopTheme.GridCellEmpty);
                DrawRect(cellRect, ShopTheme.GridCellBorder, false, 1f);
                // Crisp subtle top inner shadow line for recessed shelf feel
                DrawLine(
                    cellRect.Position + new Vector2(1, 1),
                    cellRect.Position + new Vector2(cellRect.Size.X - 1, 1),
                    new Color(0f, 0f, 0f, 0.25f),
                    1f);
            }
        }

        if (_session is null) return;

        // 2. Draw occupied item tiles spanning true 1x1 / 1x2 / 2x1 / 2x2 rects
        foreach (var item in _session.State.WarehouseItems)
        {
            var def = _session.Data.GetItem(item.ItemId);
            if (def is null || _session.Economy.IsMemorialStorageItem(def)) continue;

            var rect = GetItemLocalRect(item.X, item.Y, item.Width, item.Height);
            bool isDragged = string.Equals(_draggedInstanceId, item.InstanceId, StringComparison.Ordinal);
            bool isHovered = string.Equals(_hoveredInstanceId, item.InstanceId, StringComparison.Ordinal);
            bool isSelected = string.Equals(_selectedInstanceId, item.InstanceId, StringComparison.Ordinal);
            bool matchesRequest = IsRequestedMatch(def);

            float alpha = isDragged ? 0.26f : 1.0f;

            // Tight contact shadow
            if (!isDragged)
            {
                DrawRect(new Rect2(rect.Position + new Vector2(1.5f, 2f), rect.Size), new Color(0f, 0f, 0f, 0.28f));
            }

            // Warm cream flat tile matching item sprites seamlessly
            var tileBg = new Color(ShopTheme.IconTileBg.R, ShopTheme.IconTileBg.G, ShopTheme.IconTileBg.B, alpha);
            DrawRect(rect, tileBg);

            // Subtle internal cell division lines on multi-cell tiles for clear footprint readability
            var innerRuleColor = new Color(ShopTheme.PaperRule.R, ShopTheme.PaperRule.G, ShopTheme.PaperRule.B, 0.45f * alpha);
            if (item.Width == 2)
            {
                float midX = rect.Position.X + _cellSize + CellGap * 0.5f;
                DrawLine(new Vector2(midX, rect.Position.Y + 4), new Vector2(midX, rect.End.Y - 4), innerRuleColor, 1f);
            }
            if (item.Height == 2)
            {
                float midY = rect.Position.Y + _cellSize + CellGap * 0.5f;
                DrawLine(new Vector2(rect.Position.X + 4, midY), new Vector2(rect.End.X - 4, midY), innerRuleColor, 1f);
            }

            // Item sprite aspect-centered inside the full spanned footprint
            var tex = AssetCatalog.GetItemIcon(item.ItemId);
            if (tex is not null)
            {
                float pad = item.Width == 2 && item.Height == 2 ? 4f : 2f;
                var availW = Math.Max(12f, rect.Size.X - pad * 2f);
                var availH = Math.Max(12f, rect.Size.Y - pad * 2f);
                var texSize = tex.GetSize();
                float scale = Math.Min(availW / Math.Max(1f, texSize.X), availH / Math.Max(1f, texSize.Y));
                var drawSize = texSize * scale;
                var drawPos = rect.Position + (rect.Size - drawSize) * 0.5f;
                DrawTextureRect(tex, new Rect2(drawPos, drawSize), false, new Color(1f, 1f, 1f, alpha));
            }
            else
            {
                var glyph = string.IsNullOrEmpty(def.Name) ? "物" : def.Name[..1];
                DrawString(
                    ShopTheme.FontSemibold,
                    rect.Position + new Vector2(0, rect.Size.Y * 0.58f),
                    glyph,
                    HorizontalAlignment.Center,
                    rect.Size.X,
                    20,
                    new Color(ShopTheme.InkSecondary.R, ShopTheme.InkSecondary.G, ShopTheme.InkSecondary.B, alpha));
            }

            // Multi-cell size micro-tag (top-left) so 1x2 / 2x1 / 2x2 is immediately scannable
            if (item.Width > 1 || item.Height > 1)
            {
                var tagRect = new Rect2(rect.Position + new Vector2(2, 2), new Vector2(26, 13));
                DrawRect(tagRect, new Color(0.14f, 0.10f, 0.07f, 0.78f * alpha));
                DrawString(
                    ShopTheme.FontSemibold,
                    tagRect.Position + new Vector2(0, 10.5f),
                    $"{item.Width}×{item.Height}",
                    HorizontalAlignment.Center,
                    tagRect.Size.X,
                    9,
                    new Color(ShopTheme.StageInk.R, ShopTheme.StageInk.G, ShopTheme.StageInk.B, alpha));
            }

            // Sell price micro-tag (bottom-right)
            if (def.SellPrice > 0)
            {
                string priceText = $"¥{def.SellPrice}";
                float tagW = priceText.Length >= 3 ? 28f : 22f;
                var priceRect = new Rect2(rect.End - new Vector2(tagW + 1, 14), new Vector2(tagW, 13));
                DrawRect(priceRect, new Color(0.12f, 0.08f, 0.06f, 0.84f * alpha));
                DrawString(
                    ShopTheme.FontSemibold,
                    priceRect.Position + new Vector2(0, 10.5f),
                    priceText,
                    HorizontalAlignment.Center,
                    priceRect.Size.X,
                    10,
                    new Color(ShopTheme.StageInkBrass.R, ShopTheme.StageInkBrass.G, ShopTheme.StageInkBrass.B, alpha));
            }

            // Subtle demand match corner pip during Sell visits
            if (matchesRequest && !isDragged)
            {
                var pipRect = new Rect2(rect.Position + new Vector2(rect.Size.X - 9, 3), new Vector2(6, 6));
                DrawRect(pipRect, ShopTheme.PineInk);
            }

            // Border priority: hover/select brass > request pine > warm paper rule
            Color borderColor;
            float borderWidth;
            if (isHovered || isSelected)
            {
                borderColor = ShopTheme.StageInkBrass;
                borderWidth = 2f;
            }
            else if (matchesRequest)
            {
                borderColor = ShopTheme.PineInk;
                borderWidth = 2f;
            }
            else
            {
                borderColor = ShopTheme.PaperRuleStrong;
                borderWidth = 1.5f;
            }
            DrawRect(rect, new Color(borderColor.R, borderColor.G, borderColor.B, alpha), false, borderWidth);
        }

        // 3. Draw green/red drag drop footprint preview on top
        if (_hasDropPreview)
        {
            var fill = _previewValid ? ShopTheme.DropValidFill : ShopTheme.DropInvalidFill;
            var border = _previewValid ? ShopTheme.DropValidBorder : ShopTheme.DropInvalidBorder;

            for (int dy = 0; dy < _previewH; dy++)
            {
                for (int dx = 0; dx < _previewW; dx++)
                {
                    int cx = _previewX + dx;
                    int cy = _previewY + dy;
                    if (cx < 0 || cy < 0 || cx >= _gridWidth || cy >= _gridHeight) continue;

                    var cellRect = new Rect2(
                        BoardPad + cx * pitch,
                        BoardPad + cy * pitch,
                        _cellSize,
                        _cellSize);
                    DrawRect(cellRect, fill);
                }
            }

            var previewSpan = GetItemLocalRect(_previewX, _previewY, _previewW, _previewH);
            DrawRect(previewSpan, border, false, 2f);
        }
    }

    private bool IsRequestedMatch(ItemDef def)
    {
        if (def.IsNonSellableKeepsake) return false;
        if (!string.IsNullOrWhiteSpace(_highlightMatchItemId))
        {
            return string.Equals(def.Id, _highlightMatchItemId, StringComparison.Ordinal);
        }
        if (_highlightMatchCategory.HasValue)
        {
            return def.Category == _highlightMatchCategory.Value;
        }
        return false;
    }
}
