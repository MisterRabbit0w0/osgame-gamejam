using Godot;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public sealed class StorageInteraction
{
    public StorageLayout Layout { get; set; } = null!;
    public List<StorageBoard> Boards { get; } = new();
    public string? DragKey { get; set; }
    public string? InspectedKey { get; set; }
    public string? RequestedItemId { get; set; }
    public int RequestedQuantity { get; set; }
    public string? RecentDropKey { get; set; }
    public float RecentDropTimer { get; set; }
    public bool Rotated { get; set; }
    public Vector2I GrabCell { get; set; }
    public Func<bool>? IsBlocked { get; set; }
    public Action? LayoutChanged { get; set; }
    public Action<StorageBoard, StorageEntry, Rect2>? ItemClicked { get; set; }
    public Action? EmptyClicked { get; set; }
    public Action? DragStarted { get; set; }

    public void Redraw()
    {
        foreach (var board in Boards)
        {
            board.QueueRedraw();
        }
    }

    public void Cancel()
    {
        DragKey = null;
        foreach (var board in Boards)
        {
            board.ResetPressTracking();
#if DEBUG
            board.SimulatedLocalPointer = null;
#endif
        }
        Redraw();
    }
}

/// <summary>A continuous timber surface. Grid lines guide placement; they are not separate slots.</summary>
public partial class StorageBoard : Control
{
    public string Area { get; set; } = "cabinet";
    public StorageInteraction Interaction { get; set; } = null!;
    public float CellSize { get; set; } = 58;
    public Func<string, string>? ItemName { get; set; }

#if DEBUG
    internal Vector2? SimulatedLocalPointer { get; set; }

    internal bool SimulateBeginDragAt(Vector2 localPosition)
    {
        foreach (var board in Interaction.Boards)
        {
            board.SimulatedLocalPointer = ReferenceEquals(board, this) ? localPosition : null;
        }
        var data = _GetDragData(localPosition);
        return data.VariantType == Variant.Type.String && !string.IsNullOrEmpty(data.AsString());
    }

    internal void SimulateHoverAt(Vector2 localPosition)
    {
        foreach (var board in Interaction.Boards)
        {
            board.SimulatedLocalPointer = ReferenceEquals(board, this) ? localPosition : null;
        }
        if (Interaction.IsBlocked?.Invoke() == true)
        {
            TooltipText = "";
            return;
        }
        if (Interaction.DragKey is null)
        {
            var entry = HitTest(localPosition);
            TooltipText = entry is null || string.Equals(entry.Key, Interaction.InspectedKey, StringComparison.Ordinal)
                ? ""
                : TooltipFor(entry);
        }
        Interaction.Redraw();
    }

    internal bool SimulateDropAt(Vector2 localPosition)
    {
        if (Interaction.DragKey is not { } key) return false;
        foreach (var board in Interaction.Boards)
        {
            board.SimulatedLocalPointer = ReferenceEquals(board, this) ? localPosition : null;
        }
        bool placed = _CanDropData(localPosition, key);
        _DropData(localPosition, key);
        return placed;
    }
#endif

    private const float ClickMaxDistancePx = 10f;
    private readonly StyleBoxTexture _wood = WoodSurface.Make(new Color("C9AD88"), 0, 0);
    private static readonly Dictionary<string, Texture2D?> Cutouts = new();
    private bool _hasLeftPress;
    private bool _dragStartedSincePress;
    private Vector2 _pressLocalPos;
    private string? _pressedEntryKey;

    internal void ResetPressTracking()
    {
        _hasLeftPress = false;
        _dragStartedSincePress = false;
        _pressedEntryKey = null;
    }

    private int Columns => Area == "counter" ? StorageLayout.CounterColumns : StorageLayout.CabinetColumns;
    private int Rows => Area == "counter" ? StorageLayout.CounterRows : Interaction.Layout.CabinetRows;
    public Rect2 GridRect => new(new Vector2(5, 5), new Vector2(Columns, Rows) * CellSize);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Interaction.Boards.Add(this);
        RefreshSize();
    }

    public void RefreshSize()
    {
        CustomMinimumSize = new Vector2(Columns, Rows) * CellSize + Vector2.One * 10;
        QueueRedraw();
    }

    private bool HasPointerOverBoard()
    {
#if DEBUG
        if (SimulatedLocalPointer is { } sim)
        {
            return new Rect2(Vector2.Zero, Size).HasPoint(sim) || GridRect.Grow(5).HasPoint(sim);
        }
        if (Interaction.Boards.Any(b => b.SimulatedLocalPointer.HasValue))
        {
            return false;
        }
#endif
        return GetGlobalRect().HasPoint(GetGlobalMousePosition());
    }

    private Vector2 GetEffectiveLocalMousePosition()
    {
#if DEBUG
        if (SimulatedLocalPointer is { } sim)
        {
            return sim;
        }
#endif
        return GetLocalMousePosition();
    }

    public override void _Process(double delta)
    {
        if (Interaction.IsBlocked?.Invoke() == true)
        {
            TooltipText = "";
            return;
        }
        if (Interaction.RecentDropTimer > 0f && Area == "cabinet")
        {
            Interaction.RecentDropTimer = MathF.Max(0f, Interaction.RecentDropTimer - (float)delta);
            if (Interaction.RecentDropTimer <= 0f)
            {
                Interaction.RecentDropKey = null;
            }
            Interaction.Redraw();
        }
        if (Interaction.DragKey is not null)
        {
            QueueRedraw();
        }
        else
        {
            var entry = HitTest(GetEffectiveLocalMousePosition());
            TooltipText = entry is null || string.Equals(entry.Key, Interaction.InspectedKey, StringComparison.Ordinal)
                ? ""
                : TooltipFor(entry);
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (Interaction.IsBlocked?.Invoke() == true) return;
        if (Interaction.DragKey is null) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            Sfx.Play(SfxId.ItemPick, -3f, 0.88f);
            Interaction.Cancel();
            GetViewport().GuiCancelDrag();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Only the board under the pointer handles rotation, so two boards cannot rotate twice.
        if (!HasPointerOverBoard()) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R })
        {
            Interaction.Rotated = !Interaction.Rotated;
            Interaction.GrabCell = new Vector2I(Interaction.GrabCell.Y, Interaction.GrabCell.X);
            Sfx.Play(SfxId.ItemRotate);
            Interaction.Redraw();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) return;
        AcceptEvent();

        if (Interaction.IsBlocked?.Invoke() == true)
        {
            ResetPressTracking();
            return;
        }

        if (mb.Pressed)
        {
            _hasLeftPress = true;
            _pressLocalPos = mb.Position;
            _pressedEntryKey = HitTest(mb.Position)?.Key;
            _dragStartedSincePress = false;
            return;
        }

        bool hadPress = _hasLeftPress;
        string? pressedKey = _pressedEntryKey;
        Vector2 pressPos = _pressLocalPos;
        bool dragged = _dragStartedSincePress;
        ResetPressTracking();

        if (!hadPress || dragged || Interaction.DragKey is not null) return;
        if (mb.Position.DistanceTo(pressPos) > ClickMaxDistancePx) return;

        var releasedEntry = HitTest(mb.Position);
        if (releasedEntry is not null && string.Equals(releasedEntry.Key, pressedKey, StringComparison.Ordinal))
        {
            Interaction.ItemClicked?.Invoke(this, releasedEntry, ItemRect(releasedEntry.Key));
        }
        else if (pressedKey is null && releasedEntry is null)
        {
            Interaction.EmptyClicked?.Invoke();
        }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Interaction.IsBlocked?.Invoke() == true) return default;
        var entry = HitTest(atPosition);
        if (entry is null || entry.IsOffer) return default;
        _dragStartedSincePress = true;
        _hasLeftPress = false;
        _pressedEntryKey = null;
        Interaction.DragStarted?.Invoke();
        var p = Interaction.Layout.State.StoragePlacements[entry.Key];
        Interaction.DragKey = entry.Key;
        Interaction.Rotated = p.Rotated;
        Interaction.GrabCell = new Vector2I(
            Mathf.FloorToInt((atPosition.X - 5) / CellSize) - p.X,
            Mathf.FloorToInt((atPosition.Y - 5) / CellSize) - p.Y);
        if (IsInsideTree() && GetViewport().GuiIsDragging())
        {
            SetDragPreview(new StorageDragPreview { Board = this, Entry = entry, MouseFilter = MouseFilterEnum.Ignore });
        }
        Sfx.Play(SfxId.ItemPick);
        Interaction.Redraw();
        return entry.Key;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        return Interaction.IsBlocked?.Invoke() != true &&
               Interaction.DragKey is not null &&
               data.VariantType == Variant.Type.String &&
               data.AsString() == Interaction.DragKey &&
               Interaction.Layout.CanPlace(Interaction.DragKey, Proposed(atPosition));
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        bool moved = _CanDropData(atPosition, data) &&
                     Interaction.Layout.TryMove(data.AsString(), Proposed(atPosition));
        if (moved)
        {
            Interaction.RecentDropKey = data.AsString();
            Interaction.RecentDropTimer = 0.18f;
        }
        Sfx.Play(moved ? SfxId.ItemPlace : SfxId.UiInvalid);
        Interaction.Cancel();
        foreach (var board in Interaction.Boards) board.RefreshSize();
        Interaction.LayoutChanged?.Invoke();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationDragEnd && Interaction is not null)
        {
            Interaction.Cancel();
        }
    }

    public StoragePlacement Proposed(Vector2 atPosition) => new()
    {
        Area = Area,
        X = Mathf.FloorToInt((atPosition.X - 5) / CellSize) - Interaction.GrabCell.X,
        Y = Mathf.FloorToInt((atPosition.Y - 5) / CellSize) - Interaction.GrabCell.Y,
        Rotated = Interaction.Rotated
    };

    public Rect2 ItemRect(string key)
    {
        var p = Interaction.Layout.State.StoragePlacements[key];
        var entry = Interaction.Layout.Entries.First(e => e.Key == key);
        var (w, h) = Interaction.Layout.Footprint(entry, p.Rotated);
        return new Rect2(new Vector2(p.X, p.Y) * CellSize + new Vector2(5, 5), new Vector2(w, h) * CellSize);
    }

    private StorageEntry? HitTest(Vector2 position)
    {
        foreach (var e in Interaction.Layout.Entries)
        {
            if (Interaction.Layout.State.StoragePlacements.TryGetValue(e.Key, out var p) &&
                p.Area == Area &&
                ItemRect(e.Key).HasPoint(position))
            {
                return e;
            }
        }
        return null;
    }

    private string TooltipFor(StorageEntry entry)
    {
        var name = ItemName?.Invoke(entry.ItemId) ?? entry.ItemId;
        return ShopTheme.ItemTooltip(entry.ItemId, name);
    }

    public override void _Draw()
    {
        if (Interaction?.Layout is null) return;
        var grid = GridRect;
        DrawStyleBox(_wood, new Rect2(Vector2.Zero, grid.Size + Vector2.One * 10));
        DrawRect(grid, new Color("583B24"), false, 3);
        var gridInk = new Color(0.20f, 0.12f, 0.065f, 0.23f);
        for (int x = 1; x < Columns; x++)
        {
            DrawLine(grid.Position + new Vector2(x * CellSize, 0), grid.Position + new Vector2(x * CellSize, grid.Size.Y), gridInk, 1);
        }
        for (int y = 1; y < Rows; y++)
        {
            DrawLine(grid.Position + new Vector2(0, y * CellSize), grid.Position + new Vector2(grid.Size.X, y * CellSize), gridInk, 1);
        }

        string? reqId = Interaction.RequestedItemId;
        int reqQty = Interaction.RequestedQuantity;
        bool hasSellRequest = !string.IsNullOrEmpty(reqId) && reqQty > 0;
        int counterMatched = 0;
        bool counterHasIssue = false;

        foreach (var entry in Interaction.Layout.Entries)
        {
            if (!Interaction.Layout.State.StoragePlacements.TryGetValue(entry.Key, out var p) || p.Area != Area) continue;
            var rect = ItemRect(entry.Key).Grow(-3);
            bool isDragged = entry.Key == Interaction.DragKey;
            bool isInspected = !isDragged && string.Equals(entry.Key, Interaction.InspectedKey, StringComparison.Ordinal);
            float alpha = isDragged ? 0.25f : 1f;

            bool isMemorial = Interaction.Layout.IsMemorial(entry);
            bool isCabinetMatch = hasSellRequest && Area == "cabinet" && !entry.IsOffer && !isMemorial &&
                                  string.Equals(entry.ItemId, reqId, StringComparison.Ordinal);
            bool isCounterMatch = false;
            bool isCounterIssue = false;
            if (hasSellRequest && Area == "counter" && !entry.IsOffer && !isMemorial)
            {
                if (string.Equals(entry.ItemId, reqId, StringComparison.Ordinal) && counterMatched < reqQty)
                {
                    isCounterMatch = true;
                    counterMatched++;
                }
                else
                {
                    isCounterIssue = true;
                    counterHasIssue = true;
                }
            }

            Color fillColor = isInspected
                ? new Color(0.98f, 0.88f, 0.64f, 0.28f)
                : isCounterIssue
                    ? new Color(0.85f, 0.39f, 0.32f, 0.24f * alpha)
                    : (isCabinetMatch || isCounterMatch)
                        ? new Color(0.49f, 0.77f, 0.52f, 0.18f * alpha)
                        : new Color(0.96f, 0.81f, 0.56f, 0.10f * alpha);

            DrawRect(rect, fillColor);
            DrawRect(rect, new Color(0.34f, 0.22f, 0.12f, 0.40f * alpha), false, 1);

            var paintRect = rect.Grow(-4);
            if (!isDragged && Interaction.RecentDropTimer > 0f &&
                string.Equals(entry.Key, Interaction.RecentDropKey, StringComparison.Ordinal))
            {
                float progress = 1f - (Interaction.RecentDropTimer / 0.18f);
                float settleGrow = MathF.Sin(progress * MathF.PI) * 3.5f;
                paintRect = paintRect.Grow(settleGrow);
            }
            PaintItem(this, entry.ItemId, paintRect, p.Rotated, alpha);

            if (entry.IsOffer)
            {
                DrawRect(rect, new Color("E1BC6E"), false, 2);
                DrawCircle(rect.Position + new Vector2(7, 7), 3, new Color("E1BC6E"));
            }
            if (isCabinetMatch && !isDragged)
            {
                DrawRect(rect, new Color("7CC485"), false, 2.5f);
                var dotCenter = new Vector2(rect.End.X - 7f, rect.Position.Y + 7f);
                DrawCircle(dotCenter, 4.8f, new Color("1D2A1D"));
                DrawCircle(dotCenter, 3.2f, new Color("7CC485"));
            }
            else if (isCounterMatch && !isDragged)
            {
                DrawRect(rect, new Color("7CC485"), false, 2.5f);
                var c = new Vector2(rect.End.X - 9f, rect.Position.Y + 9f);
                DrawCircle(c, 7.2f, new Color("1D2A1D"));
                DrawPolyline(new[] { c + new Vector2(-3.5f, 0.2f), c + new Vector2(-0.8f, 3.0f), c + new Vector2(3.8f, -2.6f) }, new Color("8CE096"), 2.0f, antialiased: true);
            }
            else if (isCounterIssue && !isDragged)
            {
                DrawRect(rect, new Color("E06B58"), false, 2.5f);
                var c = new Vector2(rect.End.X - 9f, rect.Position.Y + 9f);
                DrawCircle(c, 7.2f, new Color("311612"));
                DrawLine(c + new Vector2(-3f, -3f), c + new Vector2(3f, 3f), new Color("F48D7B"), 2.0f, antialiased: true);
                DrawLine(c + new Vector2(3f, -3f), c + new Vector2(-3f, 3f), new Color("F48D7B"), 2.0f, antialiased: true);
            }
            if (isInspected)
            {
                DrawRect(rect, ShopTheme.StageInkBrass, false, 2.5f);
            }
        }

        if (hasSellRequest && Area == "counter")
        {
            if (counterHasIssue)
            {
                DrawRect(grid.Grow(-1.5f), new Color("E06B58"), false, 2.5f);
            }
            else if (counterMatched == reqQty)
            {
                DrawRect(grid.Grow(-1.5f), new Color("7CC485"), false, 2.5f);
            }

            if (reqQty > 1)
            {
                for (int i = 0; i < reqQty; i++)
                {
                    var pipCenter = new Vector2(grid.End.X - 11f - (reqQty - 1 - i) * 14f, grid.End.Y - 11f);
                    DrawCircle(pipCenter, 5.5f, new Color("261B14"));
                    if (i < counterMatched)
                    {
                        DrawCircle(pipCenter, 3.8f, new Color("7CC485"));
                    }
                    else
                    {
                        DrawArc(pipCenter, 3.6f, 0f, Mathf.Tau, 16, new Color("D9B06A"), 1.6f, antialiased: true);
                    }
                }
            }
        }

        if (Interaction.DragKey is { } key && HasPointerOverBoard())
        {
            var proposed = Proposed(GetEffectiveLocalMousePosition());
            var entry = Interaction.Layout.Entries.FirstOrDefault(e => e.Key == key);
            if (entry is null) return;
            var (w, h) = Interaction.Layout.Footprint(entry, proposed.Rotated);
            var rect = new Rect2(new Vector2(proposed.X, proposed.Y) * CellSize + grid.Position, new Vector2(w, h) * CellSize);
            var ink = Interaction.Layout.CanPlace(key, proposed) ? new Color("ABC17B") : new Color("D57A57");
            DrawRect(rect, new Color(ink, 0.25f));
            DrawRect(rect, ink, false, 2);
        }
    }

    public static void PaintItem(CanvasItem canvas, string itemId, Rect2 rect, bool rotated, float alpha = 1)
    {
        var texture = Cutout(itemId);
        if (texture is null) return;
        var source = texture.GetSize();
        var available = rotated ? new Vector2(rect.Size.Y, rect.Size.X) : rect.Size;
        var size = source * Mathf.Min(available.X / source.X, available.Y / source.Y);
        canvas.DrawSetTransform(rect.GetCenter(), rotated ? Mathf.Pi / 2 : 0);
        canvas.DrawTextureRect(texture, new Rect2(-size / 2, size), false, new Color(1, 1, 1, alpha));
        canvas.DrawSetTransform(Vector2.Zero);
    }

    private static Texture2D? Cutout(string id)
    {
        if (Cutouts.TryGetValue(id, out var cached)) return cached;
        var source = AssetCatalog.GetItemIcon(id);
        if (source is null) return Cutouts[id] = null;
        var image = source.GetImage();
        image.Convert(Image.Format.Rgba8);
        if (image.GetWidth() > 256) image.Resize(256, 256, Image.Interpolation.Lanczos);
        int width = image.GetWidth(), height = image.GetHeight();
        var background = image.GetPixel(0, 0);
        var visited = new bool[width * height];
        var queue = new Queue<Vector2I>();
        for (int x = 0; x < width; x++) { queue.Enqueue(new(x, 0)); queue.Enqueue(new(x, height - 1)); }
        for (int y = 0; y < height; y++) { queue.Enqueue(new(0, y)); queue.Enqueue(new(width - 1, y)); }
        while (queue.TryDequeue(out var p))
        {
            if (p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height || visited[p.Y * width + p.X]) continue;
            visited[p.Y * width + p.X] = true;
            var color = image.GetPixel(p.X, p.Y);
            if (color.A > 0.05f && (background.A < 0.05f ||
                Math.Abs(color.R - background.R) + Math.Abs(color.G - background.G) + Math.Abs(color.B - background.B) > 0.25f)) continue;
            image.SetPixel(p.X, p.Y, Colors.Transparent);
            queue.Enqueue(p + Vector2I.Left);
            queue.Enqueue(p + Vector2I.Right);
            queue.Enqueue(p + Vector2I.Up);
            queue.Enqueue(p + Vector2I.Down);
        }
        var used = image.GetUsedRect();
        if (used.HasArea()) image = image.GetRegion(used);
        return Cutouts[id] = ImageTexture.CreateFromImage(image);
    }
}

public partial class StorageDragPreview : Control
{
    public StorageBoard Board { get; set; } = null!;
    public StorageEntry Entry { get; set; } = null!;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var interaction = Board.Interaction;
        var (w, h) = interaction.Layout.Footprint(Entry, interaction.Rotated);
        var size = new Vector2(w, h) * Board.CellSize;
        var offset = -(new Vector2(interaction.GrabCell.X, interaction.GrabCell.Y) + Vector2.One * 0.5f) * Board.CellSize;
        var rect = new Rect2(offset, size);
        DrawRect(rect, new Color(0.95f, 0.79f, 0.51f, 0.14f));
        StorageBoard.PaintItem(this, Entry.ItemId, rect.Grow(-7), interaction.Rotated, 0.9f);
    }
}
