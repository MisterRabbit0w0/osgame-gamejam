using Godot;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Right continuous wooden cabinet storage (6x5)
    private PanelContainer _wallRack = null!;
    private ScrollContainer _rackScroll = null!;
    private VBoxContainer _rackBody = null!;
    private Button _overflowButton = null!;
    private StorageTrashDropZone _dragTrashZone = null!;
    private StorageBoard _cabinetBoard = null!;
    private ItemDetailCard _itemDetailCard = null!;
    private readonly StorageInteraction _storage = new();
#if DEBUG
    private bool _previewTrashZoneForCapture;
    internal void SetTrashZonePreviewForCapture(bool visible)
    {
        _previewTrashZoneForCapture = visible;
        if (_dragTrashZone is not null) _dragTrashZone.Visible = visible;
    }
#endif

    private void BuildCabinetRack()
    {
        _wallRack = new PanelContainer
        {
            Position = new Vector2(20, 54),
            CustomMinimumSize = new Vector2(222, 0),
            Size = new Vector2(222, 0),
            Visible = false
        };
        _wallRack.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 10, 10, 10, 1, ShopTheme.RadiusPanel));
        _wallRack.GuiInput += @event =>
        {
            if (IsItemDetailOpen && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                DismissItemDetail(playSfx: true);
                _wallRack.AcceptEvent();
            }
        };
        _uiRoot.AddChild(_wallRack);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        _wallRack.AddChild(vbox);

        var stockHeader = new HBoxContainer();
        vbox.AddChild(stockHeader);

        _overflowButton = new Button
        {
            Name = "StorageOverflowButton",
            Visible = false,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.Arrow
        };
        WoodSurface.StyleButton(_overflowButton, 12, WoodButtonTone.ConfirmDanger);
        stockHeader.AddChild(_overflowButton);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _rackScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(_rackScroll);

        var scrollPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        scrollPad.AddThemeConstantOverride("margin_right", 4);
        scrollPad.AddThemeConstantOverride("margin_bottom", 2);
        _rackScroll.AddChild(scrollPad);

        var scrollBody = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        scrollBody.AddThemeConstantOverride("separation", 8);
        scrollPad.AddChild(scrollBody);

        _rackBody = scrollBody;
    }

    private void AttachCabinetBoard()
    {
        _wallRack.AnchorLeft = 0.67f;
        _wallRack.AnchorRight = 1;
        _wallRack.AnchorTop = 0.15f;
        _wallRack.AnchorBottom = 0.89f;
        _wallRack.OffsetLeft = 0;
        _wallRack.OffsetRight = 0;
        _wallRack.OffsetTop = 0;
        _wallRack.OffsetBottom = 0;
        _wallRack.CustomMinimumSize = Vector2.Zero;
        _wallRack.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("BBA080"), 14, 12));

        _cabinetBoard = new StorageBoard
        {
            Name = "CabinetStorage",
            Area = "cabinet",
            Interaction = _storage,
            CellSize = 58,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id
        };
        _rackBody.AddChild(_cabinetBoard);
        _rackScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _rackScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _rackScroll.ClipContents = true;
        _cabinetBoard.RefreshSize();

        // Drag-only wooden discard drop zone tucked into the lower cabinet shelf margin (zero idle clutter)
        _dragTrashZone = new StorageTrashDropZone
        {
            Name = "CabinetDragTrashZone",
            Visible = false,
            CanAcceptKey = CanDiscardEntryKey,
            DropDiscarded = OnDiscardItemRequested
        };
        _rackBody.AddChild(_dragTrashZone);
    }

    private bool CanDiscardEntryKey(string entryKey)
    {
        if (_session is null || !_session.CanManageInventory || string.IsNullOrWhiteSpace(entryKey)) return false;
        if (entryKey.StartsWith("memorial:", StringComparison.Ordinal) ||
            entryKey.StartsWith("offer:", StringComparison.Ordinal) ||
            entryKey.StartsWith("story_offer:", StringComparison.Ordinal))
        {
            return false;
        }

        if (_session.State.CounterItem is { } counter &&
            string.Equals(counter.InstanceId, entryKey, StringComparison.Ordinal))
        {
            return !_session.Economy.IsMemorialStorageItem(_session.Data, counter.ItemId);
        }

        if (_session.Economy.GetWarehouseItem(_session.State, entryKey) is { } w)
        {
            return !_session.Economy.IsMemorialStorageItem(_session.Data, w.ItemId);
        }

        const string pendingPrefix = "pending:";
        if (entryKey.StartsWith(pendingPrefix, StringComparison.Ordinal))
        {
            int hashIdx = entryKey.LastIndexOf('#');
            if (hashIdx > pendingPrefix.Length &&
                hashIdx < entryKey.Length - 1 &&
                int.TryParse(entryKey.AsSpan(hashIdx + 1), out int ordinal) &&
                ordinal >= 0)
            {
                string pendingItemId = entryKey[pendingPrefix.Length..hashIdx];
                int matches = _session.State.PendingDeliveryItemIds.Count(id =>
                    string.Equals(id, pendingItemId, StringComparison.Ordinal));
                return ordinal < matches && !_session.Economy.IsMemorialStorageItem(_session.Data, pendingItemId);
            }
        }

        return false;
    }

    private bool TryDiscardOwnedEntry(string entryKey) =>
        _session.DiscardOwnedEntry(entryKey).Success;

    private void OnDiscardItemRequested(string entryKey)
    {
        if (!CanDiscardEntryKey(entryKey)) return;
        DismissItemDetail(playSfx: false);
        if (TryDiscardOwnedEntry(entryKey))
        {
            RefreshWallRack(_session.State);
            RefreshCounterButtons();
        }
    }

    private sealed partial class StorageTrashDropZone : PanelContainer
    {
        public Func<string, bool>? CanAcceptKey { get; set; }
        public Action<string>? DropDiscarded { get; set; }
        private bool _hovering;

        public override void _Ready()
        {
            CustomMinimumSize = new Vector2(0, 42);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            ApplyStyle(hovered: false);

            var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            row.AddChild(ShopIcons.IconGlyph(ShopIconKind.Trash, 16f, new Color("F6CFC7"), 1.7f));
            var lbl = ShopTheme.MakeHeading("丢弃", 14, new Color("F6CFC7"));
            lbl.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(lbl);
            AddChild(row);
        }

        public override bool _CanDropData(Vector2 atPosition, Variant data)
        {
            bool ok = data.VariantType == Variant.Type.String && (CanAcceptKey?.Invoke(data.AsString()) ?? false);
            if (_hovering != ok)
            {
                _hovering = ok;
                ApplyStyle(ok);
            }
            return ok;
        }

        public override void _DropData(Vector2 atPosition, Variant data)
        {
            _hovering = false;
            ApplyStyle(false);
            if (data.VariantType == Variant.Type.String)
            {
                DropDiscarded?.Invoke(data.AsString());
            }
        }

        public override void _Notification(int what)
        {
            if (what is (int)NotificationMouseExit or (int)NotificationDragEnd && _hovering)
            {
                _hovering = false;
                ApplyStyle(false);
            }
        }

        private void ApplyStyle(bool hovered)
        {
            var bg = hovered ? new Color(0.68f, 0.22f, 0.16f, 0.72f) : new Color(0.32f, 0.15f, 0.11f, 0.56f);
            var border = hovered ? ShopTheme.DropInvalidBorder : new Color("A85544");
            AddThemeStyleboxOverride("panel", ShopTheme.MakeBox(bg, border, ShopTheme.RadiusSmall, 12, 6, hovered ? 2 : 1));
        }
    }

    private void RefreshWallRack(GameState st)
    {
        // The wooden UI supports multiple counter items; the economy's single counter is transactional.
        string? counterOriginKey = null;
        if (st.CounterItem is { } owned)
        {
            bool hadSavedPlacement = st.StoragePlacements.ContainsKey(owned.InstanceId);
            var stored = _session.Economy.TryStoreCounterItemInWarehouse(st, _session.Data);
            if (stored.Success)
            {
                if (!hadSavedPlacement)
                {
                    counterOriginKey = owned.InstanceId;
                }
            }
            else
            {
                int pendingOrdinal = st.PendingDeliveryItemIds.Count(id =>
                    string.Equals(id, owned.ItemId, StringComparison.Ordinal));
                string pendingKey = $"pending:{owned.ItemId}#{pendingOrdinal}";
                st.PendingDeliveryItemIds.Add(owned.ItemId);
                st.CounterItem = null;
                if (st.StoragePlacements.Remove(owned.InstanceId, out var counterPlace))
                {
                    st.StoragePlacements[pendingKey] = counterPlace;
                }
                else
                {
                    counterOriginKey = pendingKey;
                }
            }
        }
        if (!ReferenceEquals(_storage.Layout.State, st))
        {
            _storage.Cancel();
            _storage.Layout = new StorageLayout(st, _session.Data.GetItem);
        }
        var storyTrade = ResolveActiveStoryTrade();
        _storage.Layout.ActiveStoryOffer = storyTrade is { Direction: StoryTradeDirection.BuyFromNpc }
            ? (storyTrade.OfferKey, storyTrade.ItemId)
            : null;

        if (st.Phase == GamePhase.CustomerServe &&
            st.CurrentVisit is { Kind: VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending, RequestItemId: { } reqItemId })
        {
            _storage.RequestedItemId = reqItemId;
            _storage.RequestedQuantity = 1;
        }
        else if (storyTrade is { Direction: StoryTradeDirection.SellToNpc, AcceptChoice.IsAvailable: true })
        {
            _storage.RequestedItemId = storyTrade.ItemId;
            _storage.RequestedQuantity = Math.Max(1, storyTrade.Quantity);
        }
        else
        {
            _storage.RequestedItemId = null;
            _storage.RequestedQuantity = 0;
        }

        _storage.Layout.Sync();
        if (!string.IsNullOrEmpty(counterOriginKey))
        {
            var originEntry = _storage.Layout.Entries.FirstOrDefault(
                e => !e.IsOffer && string.Equals(e.Key, counterOriginKey, StringComparison.Ordinal));
            if (originEntry is not null &&
                (!st.StoragePlacements.TryGetValue(originEntry.Key, out var cur) || cur.Area != "counter") &&
                _storage.Layout.FindSpace(originEntry, "counter") is { } counterSpace)
            {
                st.StoragePlacements[originEntry.Key] = counterSpace;
                _storage.Layout.Sync();
            }
        }
        _counterBoard.RefreshSize();
        _cabinetBoard.RefreshSize();
        var overflowEntries = _storage.Layout.UnplacedEntries
            .Where(e => !e.IsOffer && !e.Key.StartsWith("memorial:", StringComparison.Ordinal))
            .ToList();
        _overflowButton.Visible = overflowEntries.Count > 0;
        _overflowButton.Text = $"待整理 {overflowEntries.Count}";
        _overflowButton.TooltipText = overflowEntries.Count > 0
            ? string.Join("、", overflowEntries.Select(e => _session.Data.GetItem(e.ItemId)?.Name ?? e.ItemId))
            : string.Empty;
    }

    private void BuildItemDetailCard()
    {
        _itemDetailCard = new ItemDetailCard();
        _itemDetailCard.CloseRequested += () => DismissItemDetail(playSfx: true);
        _itemDetailCard.DiscardRequested += OnDiscardItemRequested;
        _uiRoot.AddChild(_itemDetailCard);
    }

    internal void DismissItemDetail(bool playSfx = false)
    {
        bool wasOpen = _itemDetailCard is { Visible: true } || _storage.InspectedKey is not null;
        _storage.InspectedKey = null;
        _itemDetailCard?.HideCard();
        if (wasOpen)
        {
            _storage.Redraw();
            if (playSfx)
            {
                Sfx.Play(SfxId.UiClick);
            }
        }
    }

    private void OnStorageItemClicked(StorageBoard board, StorageEntry entry, Rect2 itemLocalRect)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (IsStorageDragging) return;

        if (_itemDetailCard.IsOpen &&
            string.Equals(_itemDetailCard.InspectedEntryKey, entry.Key, StringComparison.Ordinal))
        {
            DismissItemDetail(playSfx: true);
            return;
        }

        var model = BuildItemDetailViewModel(entry);
        if (model is null)
        {
            DismissItemDetail(playSfx: false);
            return;
        }

        bool wasOpen = _itemDetailCard.IsOpen;
        _storage.InspectedKey = entry.Key;
        _storage.Redraw();

        var anchorItemGlobalRect = new Rect2(board.GetGlobalRect().Position + itemLocalRect.Position, itemLocalRect.Size);
        _itemDetailCard.Present(model, anchorItemGlobalRect, board.Area);

        if (wasOpen)
        {
            Sfx.Play(SfxId.UiClick);
        }
        else
        {
            Sfx.Play(SfxId.Paper, -3f, 1.08f);
        }
    }

    private void SyncItemDetailAfterRefresh()
    {
        if (_itemDetailCard is not { IsOpen: true } || _itemDetailCard.InspectedEntryKey is not { } key)
        {
            return;
        }

        var entry = _storage.Layout.Entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.Ordinal));
        if (entry is null || !_session.State.StoragePlacements.ContainsKey(key))
        {
            DismissItemDetail(playSfx: false);
            return;
        }

        var model = BuildItemDetailViewModel(entry);
        if (model is null)
        {
            DismissItemDetail(playSfx: false);
            return;
        }

        _itemDetailCard.RefreshContent(model);
    }

    private ItemDetailViewModel? BuildItemDetailViewModel(StorageEntry entry)
    {
        var def = _session.Data.GetItem(entry.ItemId);
        if (def is null) return null;

        var st = _session.State;
        bool isKeepsake = def.IsNonSellableKeepsake;
        int ownedCount = isKeepsake
            ? (st.MemorialIds.Contains(def.Id) ? 1 : 0)
            : _session.Economy.GetItemCount(st, def.Id);

        var storyTrade = ResolveActiveStoryTrade();
        bool isRequested = !entry.IsOffer &&
                           !isKeepsake &&
                           ((st.Phase == GamePhase.CustomerServe &&
                             st.CurrentVisit is { Kind: VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending } visit &&
                             string.Equals(visit.RequestItemId, def.Id, StringComparison.Ordinal)) ||
                            (storyTrade is { Direction: StoryTradeDirection.SellToNpc } &&
                             string.Equals(storyTrade.ItemId, def.Id, StringComparison.Ordinal)));

        int buyPrice = def.BuyPrice;
        bool isCustomOfferPrice = false;
        if (entry.IsOffer &&
            storyTrade is { Direction: StoryTradeDirection.BuyFromNpc } &&
            string.Equals(storyTrade.OfferKey, entry.Key, StringComparison.Ordinal))
        {
            int storyCost = Math.Abs(storyTrade.CashDelta);
            if (storyCost != def.BuyPrice)
            {
                buyPrice = storyCost;
                isCustomOfferPrice = true;
            }
        }

        var (gridW, gridH) = _storage.Layout.Footprint(entry, rotated: false);

        var commissionOutputs = _session.Commissions
            .GetAvailableRecipes(st, _session.Data)
            .Where(r => r.Inputs.Any(inp => string.Equals(inp.ItemId, def.Id, StringComparison.Ordinal)))
            .Select(r => _session.Data.GetItem(r.OutputItemId)?.Name ?? r.Title)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new ItemDetailViewModel(
            EntryKey: entry.Key,
            ItemId: def.Id,
            Name: def.Name,
            CategoryLabel: CategoryLabel(def.Category),
            Description: def.Description,
            BuyPrice: buyPrice,
            SellPrice: def.SellPrice,
            GridWidth: gridW,
            GridHeight: gridH,
            OwnedCount: ownedCount,
            IsOffer: entry.IsOffer,
            IsKeepsake: isKeepsake,
            IsRequestedByVisitor: isRequested,
            IsCustomOfferPrice: isCustomOfferPrice,
            CommissionOutputs: commissionOutputs,
            CanDiscard: CanDiscardEntryKey(entry.Key));
    }
}
