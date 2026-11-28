using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Left Finite Grid Warehouse Panel (visible during Counter Trade visits)
    private PanelContainer _wallRack = null!;
    private Label _rackStockCountLabel = null!;
    private ShopIcons.IconActionButton _pendingDeliveryBtn = null!;
    private WarehouseGridControl _warehouseGrid = null!;
    private Label _inspectNameLabel = null!;
    private Label _inspectMetaLabel = null!;
    private Label _inspectPriceLabel = null!;
    private HBoxContainer? _inspectBox;
    private ScrollContainer _rackDrawerScroll = null!;
    private MarginContainer _rackDrawerPad = null!;
    private VBoxContainer _rackDrawerBox = null!;
    private VBoxContainer _rackCommBox = null!;
    private ShopIcons.IconActionButton _rackCommToggle = null!;
    private Control _rackCommNoticeDot = null!;
    private HFlowContainer _rackCommFlow = null!;
    private bool _commExpanded;
    private VBoxContainer _rackMemorialSection = null!;
    private ShopIcons.IconActionButton _rackMemorialToggle = null!;
    private HFlowContainer _rackMemorialFlow = null!;
    private bool _memorialExpanded;
    private SessionChangeKind _wallRackDirty = SessionChangeKind.All;

    // Topmost Drag-and-Drop Controller
    private ShopDragController _dragController = null!;

    private void BuildDragController()
    {
        _dragController = new ShopDragController
        {
            Name = "ShopDragController",
            IsBlocked = () => !Visible || _isUiHidden || IsOverlayBlockingInput?.Invoke() == true
        };
        _dragController.DroppedOnWarehouse += OnItemDroppedOnWarehouse;
        _dragController.DroppedOnCounter += OnItemDroppedOnCounter;
        _dragController.DroppedOnTrash += OnItemDroppedOnTrash;
        _uiRoot.AddChild(_dragController);
    }

    private void BuildLeftWallRack()
    {
        _wallRack = new PanelContainer
        {
            Name = "ShopWarehousePanel",
            Position = new Vector2(20, 52),
            CustomMinimumSize = new Vector2(380, 0),
            Size = new Vector2(380, 0),
            Visible = false
        };
        _wallRack.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 8, 8, 12, 1, ShopTheme.RadiusPanel, withShadow: true));
        _uiRoot.AddChild(_wallRack);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 5);
        _wallRack.AddChild(vbox);

        var stockHeader = new HBoxContainer();
        stockHeader.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(stockHeader);

        var (stockTitleRow, _, _) = ShopIcons.IconMetricChip(
            ShopIconKind.Warehouse,
            "仓库",
            fontSize: 14,
            iconColor: ShopTheme.StageInk,
            textColor: ShopTheme.StageInk,
            font: ShopTheme.FontSemibold,
            iconSize: 15f,
            heading: true);
        stockTitleRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stockHeader.AddChild(stockTitleRow);

        _pendingDeliveryBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Pending,
            "+1",
            "PendingDeliveryButton",
            stamp: true,
            padH: 8,
            padV: 4,
            fontSize: 12,
            minWidth: 56,
            minHeight: 32,
            iconSize: 13f,
            iconGap: 4f,
            tooltip: "收进暂存货品");
        _pendingDeliveryBtn.Visible = false;
        _pendingDeliveryBtn.Pressed += () => _session?.TryDrainPendingDeliveries();
        stockHeader.AddChild(_pendingDeliveryBtn);

        _rackStockCountLabel = ShopTheme.MakeLabel("0/30 · 0件", 12, ShopTheme.StageInkMuted);
        _rackStockCountLabel.VerticalAlignment = VerticalAlignment.Center;
        stockHeader.AddChild(_rackStockCountLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _warehouseGrid = new WarehouseGridControl
        {
            Name = "ShopWarehouseGrid",
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        _warehouseGrid.ItemHovered += OnWarehouseItemHovered;
        _warehouseGrid.ItemSelected += OnWarehouseItemSelected;
        vbox.AddChild(_warehouseGrid);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Compact single-line hover/selected item inspector (zero guide prose)
        var inspectBox = new HBoxContainer
        {
            Name = "WarehouseInspector",
            CustomMinimumSize = new Vector2(0, 22),
            Visible = false
        };
        inspectBox.AddThemeConstantOverride("separation", 6);
        _inspectBox = inspectBox;
        vbox.AddChild(inspectBox);

        _inspectNameLabel = ShopTheme.MakeHeading("", 13, ShopTheme.StageInk);
        _inspectNameLabel.VerticalAlignment = VerticalAlignment.Center;
        inspectBox.AddChild(_inspectNameLabel);

        _inspectMetaLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkBrass);
        _inspectMetaLabel.VerticalAlignment = VerticalAlignment.Center;
        inspectBox.AddChild(_inspectMetaLabel);

        _inspectPriceLabel = ShopTheme.MakeLabel("", 12, ShopTheme.StageInkMuted);
        _inspectPriceLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _inspectPriceLabel.VerticalAlignment = VerticalAlignment.Center;
        _inspectPriceLabel.ClipText = true;
        _inspectPriceLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        inspectBox.AddChild(_inspectPriceLabel);

        _rackDrawerScroll = new ScrollContainer
        {
            Name = "ShopRackDrawerScroll",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false
        };
        vbox.AddChild(_rackDrawerScroll);

        _rackDrawerPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
        _rackDrawerScroll.AddChild(_rackDrawerPad);

        _rackDrawerBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rackDrawerBox.AddThemeConstantOverride("separation", 5);
        _rackDrawerPad.AddChild(_rackDrawerBox);

        _rackCommBox = new VBoxContainer { Visible = false };
        _rackCommBox.AddThemeConstantOverride("separation", 4);
        _rackDrawerBox.AddChild(_rackCommBox);

        _rackCommBox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _rackCommToggle = ShopIcons.CreateActionButton(
            ShopIconKind.ChevronRight,
            "委托 (0)",
            "RackCommToggle",
            active: false,
            padH: 8,
            padV: 4,
            fontSize: 13,
            minHeight: 32,
            iconSize: 13f,
            tooltip: "展开进行中委托",
            alignment: HorizontalAlignment.Left);
        _rackCommToggle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rackCommToggle.Pressed += () =>
        {
            _commExpanded = !_commExpanded;
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        };
        _rackCommBox.AddChild(_rackCommToggle);

        _rackCommNoticeDot = new Control
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -20f,
            OffsetRight = -8f,
            OffsetTop = -6f,
            OffsetBottom = 6f,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _rackCommNoticeDot.Draw += () =>
        {
            _rackCommNoticeDot.DrawCircle(_rackCommNoticeDot.Size * 0.5f, 3.8f, ShopTheme.StampRed);
        };
        _rackCommToggle.AddChild(_rackCommNoticeDot);

        _rackCommFlow = new HFlowContainer
        {
            Name = "RackCommFlow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _rackCommFlow.AddThemeConstantOverride("h_separation", 6);
        _rackCommFlow.AddThemeConstantOverride("v_separation", 4);
        _rackCommBox.AddChild(_rackCommFlow);

        _rackMemorialSection = new VBoxContainer
        {
            Name = "ShopMemorialSection",
            Visible = false
        };
        _rackMemorialSection.AddThemeConstantOverride("separation", 4);
        _rackDrawerBox.AddChild(_rackMemorialSection);

        _rackMemorialSection.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _rackMemorialToggle = ShopIcons.CreateActionButton(
            ShopIconKind.ChevronRight,
            "留念 (0)",
            "RackMemorialToggle",
            active: false,
            padH: 8,
            padV: 4,
            fontSize: 13,
            minHeight: 32,
            iconSize: 13f,
            tooltip: "展开留念库",
            alignment: HorizontalAlignment.Left);
        _rackMemorialToggle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rackMemorialToggle.Pressed += () =>
        {
            _memorialExpanded = !_memorialExpanded;
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        };
        _rackMemorialSection.AddChild(_rackMemorialToggle);

        _rackMemorialFlow = new HFlowContainer
        {
            Name = "ShopMemorialFlow",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _rackMemorialFlow.AddThemeConstantOverride("h_separation", 5);
        _rackMemorialFlow.AddThemeConstantOverride("v_separation", 4);
        _rackMemorialSection.AddChild(_rackMemorialFlow);
    }

    private void RefreshWallRack(GameState st, SessionChangeKind changes)
    {
        bool full = changes == SessionChangeKind.All;

        if (full || (changes & SessionChangeKind.Inventory) != 0)
        {
            int usedCells = _session.Economy.GetOccupiedCellCount(st);
            int totalCells = _session.Economy.GetTotalCellCount(st);
            _rackStockCountLabel.Text = $"{usedCells}/{totalCells} · {st.WarehouseItems.Count}件";
            _rackStockCountLabel.AddThemeColorOverride(
                "font_color",
                usedCells >= totalCells ? ShopTheme.DangerInk : ShopTheme.StageInkMuted);

            _pendingDeliveryBtn.Visible = st.PendingDeliveryItemIds.Count > 0;
            if (_pendingDeliveryBtn.Visible)
            {
                _pendingDeliveryBtn.Text = $"+{st.PendingDeliveryItemIds.Count}";
            }

            _warehouseGrid.Refresh();
            RefreshInspectorFromCurrentSelection();

            ClearContainer(_rackMemorialFlow);
            var memorials = _session.GetMemorialItems();
            _rackMemorialSection.Visible = memorials.Count > 0;
            _rackMemorialToggle.Text = $"留念 ({memorials.Count})";
            foreach (var entry in memorials)
            {
                var def = _session.Data.GetItem(entry.ItemId);
                var name = def?.Name ?? entry.ItemId;
                var icon = ShopTheme.MakeItemIconWidget(entry.ItemId, name, 28, isMemorial: true, onDarkSurface: true);
                icon.Name = $"ShopMemorialTile_{entry.ItemId}";
                icon.TooltipText = def is not null ? $"{def.Name} · 第 {entry.AcquiredDay} 日\n{def.Description}" : name;
                icon.MouseDefaultCursorShape = CursorShape.PointingHand;
                var capturedDef = def;
                var capturedDay = entry.AcquiredDay;
                icon.MouseEntered += () => SetMemorialInspectorContent(capturedDef, capturedDay);
                icon.MouseExited += RefreshInspectorFromCurrentSelection;
                icon.GuiInput += ev =>
                {
                    if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        SetMemorialInspectorContent(capturedDef, capturedDay);
                        AcceptEvent();
                    }
                };
                _rackMemorialFlow.AddChild(icon);
            }
        }

        if (full || (changes & SessionChangeKind.Commissions) != 0)
        {
            ClearContainer(_rackCommFlow);
            var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();
            _rackCommBox.Visible = active.Count > 0;
            bool hasReadyComm = false;
            if (active.Count > 0)
            {
                foreach (var comm in active)
                {
                    var recipe = _session.Data.GetCommission(comm.RecipeId);
                    var outItem = recipe is not null ? _session.Data.GetItem(recipe.OutputItemId) : null;
                    int rem = Math.Max(0, comm.DueDay - st.Day);
                    bool ready = comm.DueDay <= st.Day;
                    if (ready) hasReadyComm = true;

                    var chipBtn = new Button
                    {
                        Text = ready
                            ? $"{outItem?.Name ?? recipe?.Title ?? comm.RecipeId} · 待领"
                            : $"{outItem?.Name ?? recipe?.Title ?? comm.RecipeId} · 委托{rem}日",
                        CustomMinimumSize = new Vector2(0, 32),
                        FocusMode = FocusModeEnum.None
                    };
                    ShopTheme.StyleStageButton(chipBtn, active: ready, hasNotice: true, padH: 7, padV: 4, fontSize: 12);
                    chipBtn.AddThemeColorOverride("font_pressed_color", Colors.White);
                    chipBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
                    _rackCommFlow.AddChild(chipBtn);
                }
            }
            _rackCommToggle.Text = $"委托 ({active.Count})";
            _rackCommNoticeDot.Visible = hasReadyComm;
        }

        UpdateRackFoldVisuals();
        ScheduleRackLayoutUpdate();
    }

    private void ScheduleRackLayoutUpdate()
    {
        if (IsInsideTree())
        {
            Callable.From(UpdateRackFoldVisuals).CallDeferred();
        }
    }

    private void UpdateRackFoldVisuals()
    {
        if (_rackCommToggle is not null && _rackCommFlow is not null)
        {
            _rackCommFlow.Visible = _commExpanded;
            _rackCommToggle.IconKind = _commExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _rackCommToggle.TooltipText = _commExpanded ? "收起委托" : "展开进行中委托";
        }
        if (_rackMemorialToggle is not null && _rackMemorialFlow is not null)
        {
            _rackMemorialFlow.Visible = _memorialExpanded;
            _rackMemorialToggle.IconKind = _memorialExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
            _rackMemorialToggle.TooltipText = _memorialExpanded ? "收起留念库" : "展开留念库";
        }
        if (_rackDrawerScroll is not null && _rackDrawerBox is not null && _wallRack is not null)
        {
            bool hasSections = (_rackCommBox?.Visible ?? false) || (_rackMemorialSection?.Visible ?? false);
            if (!hasSections)
            {
                _rackDrawerScroll.Visible = false;
                _rackDrawerScroll.CustomMinimumSize = Vector2.Zero;
                _rackDrawerScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
                if (_rackDrawerPad is not null) _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
            }
            else
            {
                _rackDrawerScroll.Visible = true;
                if (!_commExpanded && !_memorialExpanded)
                {
                    if (_rackDrawerPad is not null) _rackDrawerPad.AddThemeConstantOverride("margin_right", 0);
                    _rackDrawerScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
                    _rackDrawerScroll.CustomMinimumSize = Vector2.Zero;
                }
                else if (_wallRack.IsVisibleInTree())
                {
                    float viewportH = GetViewportRect().Size.Y;
                    if (viewportH <= 0f) viewportH = 720f;
                    // _wallRack top is 52f; _avgLayer top during trade visits is (viewportH - 124f); reserve >= 8px clearance (<= 588f at 720p).
                    float maxRackH = MathF.Max(240f, viewportH - 184f);
                    float scrollMinY = _rackDrawerScroll.GetCombinedMinimumSize().Y;
                    float rackMinY = _wallRack.GetCombinedMinimumSize().Y;
                    float chromeH = MathF.Max(0f, rackMinY - scrollMinY);
                    float maxDrawerH = MathF.Max(32f, maxRackH - chromeH);
                    float contentH = MathF.Max(0f, _rackDrawerBox.GetCombinedMinimumSize().Y);
                    bool needsScroll = contentH > maxDrawerH;

                    if (_rackDrawerPad is not null)
                    {
                        _rackDrawerPad.AddThemeConstantOverride("margin_right", needsScroll ? 6 : 0);
                    }
                    if (needsScroll)
                    {
                        contentH = MathF.Max(0f, _rackDrawerBox.GetCombinedMinimumSize().Y);
                    }
                    _rackDrawerScroll.VerticalScrollMode = needsScroll
                        ? ScrollContainer.ScrollMode.Auto
                        : ScrollContainer.ScrollMode.Disabled;
                    _rackDrawerScroll.CustomMinimumSize = needsScroll
                        ? new Vector2(0f, maxDrawerH)
                        : Vector2.Zero;
                }
            }
        }
        if (_wallRack is not null && _warehouseGrid is not null)
        {
            float panelW = Math.Max(380f, _warehouseGrid.CustomMinimumSize.X + 24f);
            _wallRack.CustomMinimumSize = new Vector2(panelW, 0);
            _wallRack.ResetSize();
        }
    }

    private void OnWarehouseItemHovered(WarehouseItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            RefreshInspectorFromCurrentSelection();
        }
    }

    private void OnWarehouseItemSelected(WarehouseItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            SetInspectorContent(null, 0, 0);
        }
    }

    private void OnCounterItemHovered(CounterItem? item, ItemDef? def)
    {
        if (item is not null && def is not null)
        {
            SetInspectorContent(def, item.Width, item.Height);
        }
        else
        {
            RefreshInspectorFromCurrentSelection();
        }
    }

    private void RefreshInspectorFromCurrentSelection()
    {
        if (_session is null) return;
        var selId = _warehouseGrid.SelectedInstanceId;
        if (!string.IsNullOrEmpty(selId))
        {
            var item = _session.Economy.GetWarehouseItem(_session.State, selId);
            var def = item is not null ? _session.Data.GetItem(item.ItemId) : null;
            if (item is not null && def is not null)
            {
                SetInspectorContent(def, item.Width, item.Height);
                return;
            }
        }
        SetInspectorContent(null, 0, 0);
    }

    private void SetInspectorBoxVisible(bool visible)
    {
        if (_inspectBox is null) return;
        bool changed = _inspectBox.Visible != visible;
        _inspectBox.Visible = visible;
        if (changed)
        {
            UpdateRackFoldVisuals();
            ScheduleRackLayoutUpdate();
        }
    }

    private void SetInspectorContent(ItemDef? def, int width, int height)
    {
        if (_inspectNameLabel is null) return;
        SetInspectorBoxVisible(def is not null);
        if (def is null)
        {
            return;
        }

        _inspectNameLabel.Text = def.Name;
        _inspectMetaLabel.Text = $"{width}×{height} · {CategoryLabel(def.Category)}";
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _inspectPriceLabel.Text = $"售 ¥{def.SellPrice}";
    }

    private void SetMemorialInspectorContent(ItemDef? def, int acquiredDay)
    {
        if (_inspectNameLabel is null || def is null) return;
        SetInspectorBoxVisible(true);
        _inspectNameLabel.Text = def.Name;
        _inspectMetaLabel.Text = $"第 {acquiredDay} 日";
        _inspectPriceLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _inspectPriceLabel.Text = def.Description;
    }

    private void OnItemDroppedOnWarehouse(DragPayload payload, int cellX, int cellY)
    {
        if (_session is null) return;

        if (payload.Source == DragSourceKind.Warehouse)
        {
            var existing = _session.Economy.GetWarehouseItem(_session.State, payload.InstanceId);
            if (existing is not null && existing.X == cellX && existing.Y == cellY)
            {
                return;
            }
            _session.MoveWarehouseItem(payload.InstanceId, cellX, cellY);
        }
        else
        {
            _session.MoveCounterToWarehouse(cellX, cellY);
        }
    }

    private void OnItemDroppedOnCounter(DragPayload payload)
    {
        if (_session is null || payload.Source == DragSourceKind.Counter) return;

        if (_session.State.CounterItem is null)
        {
            _session.MoveWarehouseToCounter(payload.InstanceId);
        }
        else
        {
            var res = _session.SwapWarehouseAndCounter(payload.InstanceId);
            if (!res.Success)
            {
                _counterSlot.PlayRejectShake(res.ErrorCode == ActionErrorCode.WarehouseFull ? "仓库已满" : null);
            }
        }
    }

    private void OnItemDroppedOnTrash(DragPayload payload)
    {
        if (_session is null) return;

        var res = payload.Source == DragSourceKind.Warehouse
            ? _session.DiscardWarehouseItem(payload.InstanceId)
            : _session.DiscardCounterItem();
        if (res.Success)
        {
            _trashBin.PlayDiscardFeedback();
        }
    }
}
