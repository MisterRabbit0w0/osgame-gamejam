using Godot;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Right continuous wooden cabinet storage (6x8)
    private PanelContainer _wallRack = null!;
    private ScrollContainer _rackScroll = null!;
    private VBoxContainer _rackBody = null!;
    private Button _overflowButton = null!;
    private StorageBoard _cabinetBoard = null!;
    private readonly StorageInteraction _storage = new();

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
        _uiRoot.AddChild(_wallRack);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        _wallRack.AddChild(vbox);

        var stockHeader = new HBoxContainer();
        vbox.AddChild(stockHeader);

        _overflowButton = new Button { Visible = false, FocusMode = FocusModeEnum.None };
        WoodSurface.StyleButton(_overflowButton, 12);
        _overflowButton.Pressed += () => OpenStorageOverflowRequested?.Invoke();
        stockHeader.AddChild(_overflowButton);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _rackScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(_rackScroll);

        var scrollPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scrollPad.AddThemeConstantOverride("margin_right", 8);
        scrollPad.AddThemeConstantOverride("margin_bottom", 2);
        _rackScroll.AddChild(scrollPad);

        var scrollBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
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
            CellSize = 56,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id
        };
        _rackBody.AddChild(_cabinetBoard);
        _rackScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _rackScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _rackScroll.ClipContents = true;
        _cabinetBoard.RefreshSize();
    }

    private void RefreshWallRack(GameState st)
    {
        // The wooden UI supports multiple counter items; the economy's single counter is transactional.
        if (st.CounterItem is { } owned)
        {
            var stored = _session.Economy.TryStoreCounterItemInWarehouse(st, _session.Data);
            if (!stored.Success)
            {
                st.PendingDeliveryItemIds.Add(owned.ItemId);
                st.CounterItem = null;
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
        _storage.Layout.Sync();
        _counterBoard.RefreshSize();
        _cabinetBoard.RefreshSize();
        int overflowCount = _storage.Layout.UnplacedEntries.Count(e => !e.IsOffer);
        _overflowButton.Visible = overflowCount > 0;
        _overflowButton.Text = $"待整理 {overflowCount}";
    }
}
