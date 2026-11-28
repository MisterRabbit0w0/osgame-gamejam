using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public enum OverlayMode
{
    None,
    Inventory,
    Commissions,
    PaperAndMail,
    Ledger,
    Backlog,
    Settlement,
    Newspaper,
    Letters
}

public partial class OverlaysView : Control
{
    private GameSession _session = null!;
    private DialogueHistory? _history;
    private OverlayMode _mode = OverlayMode.None;
    private string? _openLetterId;
    private readonly HashSet<string> _expandedReadMailIds = new(StringComparer.Ordinal);
    private readonly HashSet<int> _expandedLedgerDays = new();

    private ColorRect _scrim = null!;
    private PanelContainer _modalCard = null!;
    private HBoxContainer _tabBar = null!;
    private Label _singleTitleLabel = null!;
    private HBoxContainer _cashChip = null!;
    private Label _cashChipLabel = null!;
    private ShopIcons.VectorIconButton _closeBtn = null!;
    private ColorRect _headerRule = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _contentBox = null!;
    private HBoxContainer _splitHost = null!;
    private VBoxContainer _staticBox = null!;
    private VBoxContainer _footerBox = null!;

    private ShopDragController _overlayDrag = null!;
    private WarehouseGridControl? _overlayGrid;
    private CounterSlotControl? _overlayCounter;
    private TrashBinControl? _overlayTrash;
    private Label? _overlayInspectName;
    private Label? _overlayInspectPrice;
    private Label? _overlayInspectDesc;

    public OverlayMode CurrentMode => _mode;
    public bool IsOpen => Visible && _mode != OverlayMode.None;
    public Func<bool>? IsBlockedByTopModal { get; set; }
#if DEBUG
    internal WarehouseGridControl? OverlayWarehouseGrid => _overlayGrid;
    internal CounterSlotControl? OverlayCounterSlot => _overlayCounter;
    internal TrashBinControl? OverlayTrashBin => _overlayTrash;
#endif

    public void Bind(GameSession session, DialogueHistory? history = null)
    {
        _session = session;
        _history = history;
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        Visible = false;

        _scrim = new ColorRect { Color = new Color(0.20f, 0.15f, 0.10f, 0.34f) };
        _scrim.GuiInput += OnScrimGuiInput;
        AddChild(_scrim);
        ShopTheme.FillParent(_scrim);

        var center = new CenterContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(center);
        ShopTheme.FillParent(center);

        _modalCard = new PanelContainer
        {
            CustomMinimumSize = new Vector2(920, 540),
            Modulate = new Color(1f, 1f, 1f, 0.97f)
        };
        center.AddChild(_modalCard);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        _modalCard.AddChild(vbox);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(header);

        _tabBar = new HBoxContainer();
        _tabBar.AddThemeConstantOverride("separation", 6);
        header.AddChild(_tabBar);

        _singleTitleLabel = ShopTheme.MakeHeading("", 20, ShopTheme.Ink);
        header.AddChild(_singleTitleLabel);

        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        (_cashChip, _, _cashChipLabel) = ShopIcons.IconMetricChip(
            ShopIconKind.Coin,
            "",
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            tooltip: "现金",
            heading: true);
        header.AddChild(_cashChip);

        _closeBtn = ShopIcons.IconButton(ShopIconKind.Close, "OverlayCloseButton", "关闭", width: 36f, height: 32f);
        _closeBtn.Pressed += Close;
        header.AddChild(_closeBtn);

        _headerRule = ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1);
        vbox.AddChild(_headerRule);

        _scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(_scroll);

        var scrollPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        scrollPad.AddThemeConstantOverride("margin_right", 8);
        scrollPad.AddThemeConstantOverride("margin_bottom", 6);
        _scroll.AddChild(scrollPad);

        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _contentBox.AddThemeConstantOverride("separation", 10);
        scrollPad.AddChild(_contentBox);

        _splitHost = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Visible = false
        };
        _splitHost.AddThemeConstantOverride("separation", 22);
        vbox.AddChild(_splitHost);

        _staticBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _staticBox.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(_staticBox);

        _footerBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _footerBox.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(_footerBox);

        _overlayDrag = new ShopDragController
        {
            Name = "OverlayDragController",
            IsBlocked = () => !IsOpen || _mode != OverlayMode.Inventory || IsBlockedByTopModal?.Invoke() == true
        };
        _overlayDrag.DroppedOnWarehouse += OnOverlayDroppedOnWarehouse;
        _overlayDrag.DroppedOnCounter += OnOverlayDroppedOnCounter;
        _overlayDrag.DroppedOnTrash += OnOverlayDroppedOnTrash;
        AddChild(_overlayDrag);
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || _mode == OverlayMode.Settlement) return;
        if (IsBlockedByTopModal?.Invoke() == true) return;
        if (_overlayDrag?.IsDragging == true) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || _mode == OverlayMode.Settlement) return;
        if (IsBlockedByTopModal?.Invoke() == true) return;
        if (_overlayDrag?.IsDragging == true) return;

        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnScrimGuiInput(InputEvent @event)
    {
        if (_mode == OverlayMode.Settlement) return;
        if (_overlayDrag?.IsDragging == true) return;
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Close();
            AcceptEvent();
        }
    }

    public void Open(OverlayMode mode)
    {
        _mode = mode;
        Visible = mode != OverlayMode.None;
        _expandedReadMailIds.Clear();
        _expandedLedgerDays.Clear();
        Opened?.Invoke();
        _scroll.ScrollVertical = 0;

        if (mode == OverlayMode.Newspaper && !_session.State.Story.ReadPaperDays.Contains(_session.State.Day))
        {
            _session.ReadTodayPaper(notify: false);
        }
        else if (mode == OverlayMode.Letters)
        {
            _openLetterId = null;
            var mails = _session.PressAndMail.GetAvailableMails(_session.State, _session.Data);
            if (mails.Count == 1)
            {
                OpenLetter(mails[0]);
                _closeBtn.GrabFocus();
                return;
            }
        }

        Refresh();
        if (mode is OverlayMode.Newspaper or OverlayMode.Letters)
        {
            _closeBtn.GrabFocus();
        }
    }

    public event Action? Opened;
    public event Action? Closed;

    public void Close()
    {
        if (_mode == OverlayMode.Settlement) return;
        _overlayDrag?.CancelDrag();
        _expandedReadMailIds.Clear();
        _expandedLedgerDays.Clear();
        _mode = OverlayMode.None;
        Visible = false;
        Closed?.Invoke();
    }

    public void ForceClose()
    {
        _overlayDrag?.CancelDrag();
        _expandedReadMailIds.Clear();
        _expandedLedgerDays.Clear();
        _mode = OverlayMode.None;
        Visible = false;
        Closed?.Invoke();
    }

    public void Refresh()
    {
        if (!Visible || _session is null) return;

        _overlayDrag?.CancelDrag();
        _overlayGrid = null;
        _overlayCounter = null;
        _overlayTrash = null;
        _overlayInspectName = null;
        _overlayInspectPrice = null;
        _overlayInspectDesc = null;
        _overlayDrag?.BindTargets(null, null, null);

        ShopTheme.ClearChildrenImmediate(_contentBox);
        ShopTheme.ClearChildrenImmediate(_splitHost);
        ShopTheme.ClearChildrenImmediate(_staticBox);
        ShopTheme.ClearChildrenImmediate(_footerBox);

        bool isSplitMode = _mode is OverlayMode.Inventory or OverlayMode.PaperAndMail or OverlayMode.Ledger;
        bool isSettlement = _mode == OverlayMode.Settlement;
        _scroll.Visible = !isSplitMode && !isSettlement;
        _splitHost.Visible = isSplitMode;
        _staticBox.Visible = isSettlement;
        _footerBox.Visible = isSettlement;

        bool isAvgDark = _mode == OverlayMode.Backlog;
        bool isReading = _mode is OverlayMode.Newspaper or OverlayMode.Letters;
        bool isTabbedWorkbench = _mode is OverlayMode.Inventory or OverlayMode.Commissions or OverlayMode.PaperAndMail or OverlayMode.Ledger;

        if (isAvgDark)
        {
            _modalCard.CustomMinimumSize = new Vector2(880, 520);
            _modalCard.Size = new Vector2(880, 520);
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 24, 18, 18, 24, 1, ShopTheme.RadiusPanel, withShadow: true));
            _closeBtn.UseStagePalette = true;
            _headerRule.Color = ShopTheme.StageRule;
        }
        else if (isSettlement)
        {
            _modalCard.CustomMinimumSize = new Vector2(540, 0);
            _modalCard.Size = Vector2.Zero;
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 24, 20, 20, 24, 1, ShopTheme.RadiusPanel, withShadow: true));
            _closeBtn.UseStagePalette = false;
            _headerRule.Color = ShopTheme.PaperRuleStrong;
        }
        else if (isReading)
        {
            var pageSize = new Vector2(672, _mode == OverlayMode.Letters ? 365 : 285);
            _modalCard.CustomMinimumSize = pageSize;
            _modalCard.Size = pageSize;
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 28, 20, 26, 28, 1, ShopTheme.RadiusSmall, withShadow: true));
            _closeBtn.UseStagePalette = false;
            _headerRule.Color = ShopTheme.PaperRuleStrong;
        }
        else
        {
            _modalCard.CustomMinimumSize = new Vector2(920, 480);
            _modalCard.Size = new Vector2(920, 480);
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 22, 18, 18, 22, 1, ShopTheme.RadiusPanel, withShadow: true));
            _closeBtn.UseStagePalette = false;
            _headerRule.Color = ShopTheme.PaperRuleStrong;
        }

        _tabBar.Visible = false;
        _singleTitleLabel.Visible = !isTabbedWorkbench && _mode != OverlayMode.Newspaper;
        _singleTitleLabel.AddThemeFontOverride("font", isSettlement ? ShopTheme.SettlementTitleFont : ShopTheme.FontSemibold);
        _singleTitleLabel.AddThemeFontSizeOverride("font_size", isSettlement ? 26 : 21);
        _headerRule.Visible = _mode != OverlayMode.Newspaper;
        _closeBtn.Visible = !isSettlement;
        _closeBtn.FocusMode = isReading ? FocusModeEnum.All : FocusModeEnum.None;
        if (!isReading && _closeBtn.HasFocus())
        {
            _closeBtn.ReleaseFocus();
        }
        _cashChip.Visible = _mode != OverlayMode.Backlog && !isSettlement && !isReading;
        _cashChipLabel.Text = ShopTheme.FormatMoney(_session.State.Cash);
        _cashChipLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);

        if (isTabbedWorkbench)
        {
            RebuildWorkbenchTabs();
        }

        switch (_mode)
        {
            case OverlayMode.Inventory:
                RenderInventory();
                break;
            case OverlayMode.Commissions:
                RenderCommissions();
                break;
            case OverlayMode.PaperAndMail:
                RenderPaperAndMail();
                break;
            case OverlayMode.Newspaper:
                AddNewspaperContents(_contentBox, 24, 18);
                break;
            case OverlayMode.Letters:
                _singleTitleLabel.Text = "来信";
                _singleTitleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                RenderLetters();
                break;
            case OverlayMode.Ledger:
                RenderLiveLedger();
                break;
            case OverlayMode.Backlog:
                _singleTitleLabel.Text = "对话记录";
                _singleTitleLabel.AddThemeColorOverride("font_color", ShopTheme.StageInk);
                RenderBacklog();
                break;
            case OverlayMode.Settlement:
                _singleTitleLabel.Text = $"第 {_session.State.Day} 日 · 打烊结算";
                _singleTitleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                RenderSettlement();
                break;
        }
    }

    private void RebuildWorkbenchTabs()
    {
        ShopTheme.ClearChildrenImmediate(_tabBar);

        var st = _session.State;
        int usedCells = _session.Economy.GetOccupiedCellCount(st);
        int totalCells = _session.Economy.GetTotalCellCount(st);
        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        int unread = (st.Story.ReadPaperDays.Contains(st.Day) ? 0 : 1)
                     + mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                        (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));

        AddTabButton(ShopIconKind.Warehouse, $"仓库 {usedCells}/{totalCells}", OverlayMode.Inventory);
        AddTabButton(ShopIconKind.Commission, activeComm > 0 ? $"委托 {activeComm}" : "委托", OverlayMode.Commissions);
        AddTabButton(ShopIconKind.Mailbox, unread > 0 ? $"报箱 {unread}" : "报箱", OverlayMode.PaperAndMail);
        AddTabButton(ShopIconKind.Ledger, "账本", OverlayMode.Ledger);
    }

    private void AddTabButton(ShopIconKind icon, string label, OverlayMode targetMode)
    {
        bool active = _mode == targetMode;
        var btn = ShopIcons.CreateActionButton(
            icon,
            label,
            $"WorkbenchTab_{targetMode}",
            padH: 14,
            padV: 5,
            fontSize: 14,
            minWidth: 116,
            minHeight: 34,
            iconSize: 15f);
        btn.ApplyModeTabStyle(
            active,
            activeBg: ShopTheme.Ink,
            activeHoverBg: ShopTheme.Ink,
            activeBorder: ShopTheme.Ink,
            padH: 14,
            padV: 5,
            fontSize: 14,
            paperInactive: true);
        btn.Pressed += () => Open(targetMode);
        _tabBar.AddChild(btn);
    }

    private void RenderInventory()
    {
        var st = _session.State;
        int usedCells = _session.Economy.GetOccupiedCellCount(st);
        int totalCells = _session.Economy.GetTotalCellCount(st);
        int totalSellValue = _session.Economy.GetInventorySellValue(st, _session.Data);

        // Left Column: Finite Grid Warehouse
        var leftCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 8);
        _splitHost.AddChild(leftCol);

        var leftHead = new HBoxContainer();
        leftHead.AddThemeConstantOverride("separation", 10);
        leftCol.AddChild(leftHead);

        var (leftTitleRow, _, _) = ShopIcons.IconMetricChip(
            ShopIconKind.Warehouse,
            $"仓库 {st.WarehouseWidth}×{st.WarehouseHeight}",
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true);
        leftHead.AddChild(leftTitleRow);
        leftHead.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (st.PendingDeliveryItemIds.Count > 0)
        {
            var drainBtn = ShopIcons.CreateActionButton(
                ShopIconKind.Pending,
                $"暂存 +{st.PendingDeliveryItemIds.Count}",
                "OverlayPendingDeliveryButton",
                stamp: true,
                padH: 8,
                padV: 3,
                fontSize: 12,
                minWidth: 88,
                minHeight: 32,
                iconSize: 14f);
            drainBtn.Pressed += () => _session.TryDrainPendingDeliveries();
            leftHead.AddChild(drainBtn);
        }

        var capLbl = ShopTheme.MakeLabel($"{usedCells}/{totalCells} · {st.WarehouseItems.Count}件", 14, ShopTheme.InkSecondary);
        capLbl.VerticalAlignment = VerticalAlignment.Center;
        leftHead.AddChild(capLbl);

        _overlayGrid = new WarehouseGridControl
        {
            Name = "OverlayWarehouseGrid",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin
        };
        _overlayGrid.Bind(_session, _overlayDrag, cellSize: 54f);
        _overlayGrid.ItemHovered += (item, def) => UpdateOverlayInspector(def, item?.Width ?? 0, item?.Height ?? 0);
        _overlayGrid.ItemSelected += (item, def) => UpdateOverlayInspector(def, item?.Width ?? 0, item?.Height ?? 0);
        _overlayGrid.Refresh();
        leftCol.AddChild(_overlayGrid);

        // Vertical divider
        _splitHost.AddChild(new ColorRect
        {
            Color = ShopTheme.PaperRule,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        });

        // Right Column: Counter Slot + Trash Bin + Compact Item Details + Memorials
        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 10);
        _splitHost.AddChild(rightCol);

        var summaryRow = new HBoxContainer();
        summaryRow.AddThemeConstantOverride("separation", 12);
        rightCol.AddChild(summaryRow);

        var memorials = _session.GetMemorialItems();
        summaryRow.AddChild(ShopIcons.IconMetricChip(
            ShopIconKind.Coin,
            $"¥{totalSellValue}",
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 15f,
            tooltip: "估值",
            heading: true).Row);
        summaryRow.AddChild(ShopIcons.IconMetricChip(
            ShopIconKind.Box,
            $"{st.TotalOwnedItemCount} 件",
            fontSize: 14,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 14f,
            tooltip: "商品").Row);
        if (memorials.Count > 0)
        {
            summaryRow.AddChild(ShopIcons.IconMetricChip(
                ShopIconKind.Memorial,
                $"{memorials.Count} 件",
                fontSize: 14,
                iconColor: ShopTheme.InkMuted,
                textColor: ShopTheme.InkMuted,
                iconSize: 14f,
                tooltip: "留念库").Row);
        }

        var counterRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        counterRow.AddThemeConstantOverride("separation", 10);
        rightCol.AddChild(counterRow);

        _overlayCounter = new CounterSlotControl
        {
            Name = "OverlayCounterSlot",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 124)
        };
        _overlayCounter.Bind(_session, _overlayDrag);
        _overlayCounter.CounterHovered += (item, def) => UpdateOverlayInspector(def, item?.Width ?? 0, item?.Height ?? 0);
        _overlayCounter.Refresh(_session.CheckCounterForCurrentVisit(), isBuyingVisit: false);
        counterRow.AddChild(_overlayCounter);

        _overlayTrash = new TrashBinControl
        {
            Name = "OverlayTrashBin",
            CustomMinimumSize = new Vector2(96, 124)
        };
        counterRow.AddChild(_overlayTrash);

        _overlayDrag.BindTargets(_overlayGrid, _overlayCounter, _overlayTrash);

        rightCol.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        // Compact Inspector panel (fixed layout, zero explanatory copy)
        var inspectPanel = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 74)
        };
        inspectPanel.AddThemeConstantOverride("separation", 4);
        rightCol.AddChild(inspectPanel);

        _overlayInspectName = ShopTheme.MakeHeading("", 16, ShopTheme.Ink);
        inspectPanel.AddChild(_overlayInspectName);

        _overlayInspectPrice = ShopTheme.MakeLabel("", 14, ShopTheme.InkSecondary);
        inspectPanel.AddChild(_overlayInspectPrice);

        _overlayInspectDesc = ShopTheme.MakeLabel("", 14, ShopTheme.InkMuted);
        _overlayInspectDesc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        inspectPanel.AddChild(_overlayInspectDesc);

        if (st.CounterItem is { } ci && _session.Data.GetItem(ci.ItemId) is { } cDef)
        {
            UpdateOverlayInspector(cDef, ci.Width, ci.Height);
        }
        else if (st.WarehouseItems.Count > 0 && _session.Data.GetItem(st.WarehouseItems[0].ItemId) is { } firstDef)
        {
            UpdateOverlayInspector(firstDef, st.WarehouseItems[0].Width, st.WarehouseItems[0].Height);
        }
        else if (memorials.Count > 0 && _session.Data.GetItem(memorials[0].ItemId) is { } firstMemDef)
        {
            UpdateOverlayMemorialInspector(firstMemDef, memorials[0].AcquiredDay);
        }

        if (memorials.Count > 0)
        {
            var memSection = new VBoxContainer
            {
                Name = "OverlayMemorialSection",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            memSection.AddThemeConstantOverride("separation", 6);
            rightCol.AddChild(memSection);

            memSection.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

            var memHeader = new HBoxContainer();
            memHeader.AddThemeConstantOverride("separation", 8);
            memHeader.AddChild(ShopIcons.IconMetricChip(
                ShopIconKind.Memorial,
                "留念库",
                fontSize: 14,
                iconColor: ShopTheme.Ink,
                textColor: ShopTheme.Ink,
                font: ShopTheme.FontSemibold,
                iconSize: 14f,
                heading: true).Row);
            memHeader.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            memHeader.AddChild(ShopTheme.MakeLabel($"{memorials.Count} 件", 12, ShopTheme.InkMuted));
            memSection.AddChild(memHeader);

            var memFlow = new HFlowContainer
            {
                Name = "OverlayMemorialFlow",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            memFlow.AddThemeConstantOverride("h_separation", 10);
            memFlow.AddThemeConstantOverride("v_separation", 6);
            memSection.AddChild(memFlow);

            foreach (var entry in memorials)
            {
                var def = _session.Data.GetItem(entry.ItemId);
                if (def is null) continue;

                var mRow = new HBoxContainer
                {
                    Name = $"OverlayMemorialItem_{entry.ItemId}",
                    MouseFilter = MouseFilterEnum.Stop,
                    MouseDefaultCursorShape = CursorShape.PointingHand
                };
                mRow.AddThemeConstantOverride("separation", 8);
                var iconWidget = ShopTheme.MakeItemIconWidget(def.Id, def.Name, 36, isMemorial: true);
                iconWidget.MouseFilter = MouseFilterEnum.Ignore;
                mRow.AddChild(iconWidget);

                var metaCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                metaCol.AddThemeConstantOverride("separation", 1);
                var nameLbl = ShopTheme.MakeLabel(def.Name, 14, ShopTheme.Ink);
                nameLbl.MouseFilter = MouseFilterEnum.Ignore;
                metaCol.AddChild(nameLbl);
                var dayLbl = ShopTheme.MakeLabel($"第 {entry.AcquiredDay} 日", 12, ShopTheme.InkMuted);
                dayLbl.MouseFilter = MouseFilterEnum.Ignore;
                metaCol.AddChild(dayLbl);
                mRow.AddChild(metaCol);

                var capturedDef = def;
                var capturedDay = entry.AcquiredDay;
                mRow.MouseEntered += () => UpdateOverlayMemorialInspector(capturedDef, capturedDay);
                mRow.GuiInput += ev =>
                {
                    if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        UpdateOverlayMemorialInspector(capturedDef, capturedDay);
                        AcceptEvent();
                    }
                };
                memFlow.AddChild(mRow);
            }
        }
    }

    private void UpdateOverlayInspector(ItemDef? def, int width, int height)
    {
        if (_overlayInspectName is null || _overlayInspectPrice is null || _overlayInspectDesc is null) return;
        if (def is null)
        {
            _overlayInspectName.Text = "";
            _overlayInspectPrice.Text = "";
            _overlayInspectDesc.Text = "";
            return;
        }

        if (def.IsNonSellableKeepsake)
        {
            UpdateOverlayMemorialInspector(def, 1);
            return;
        }

        int margin = def.SellPrice - def.BuyPrice;
        _overlayInspectName.Text = $"{def.Name} · {width}×{height} · {ShopView.CategoryLabel(def.Category)}";
        _overlayInspectPrice.Text = $"进 ¥{def.BuyPrice} · 售 ¥{def.SellPrice} · 利 {ShopTheme.FormatSignedMoney(margin)}";
        _overlayInspectDesc.Text = def.Description;
    }

    private void UpdateOverlayMemorialInspector(ItemDef def, int acquiredDay)
    {
        if (_overlayInspectName is null || _overlayInspectPrice is null || _overlayInspectDesc is null) return;
        _overlayInspectName.Text = $"{def.Name} · {ShopView.CategoryLabel(def.Category)}";
        _overlayInspectPrice.Text = $"留念库 · 第 {acquiredDay} 日";
        _overlayInspectDesc.Text = def.Description;
    }

    private void OnOverlayDroppedOnWarehouse(DragPayload payload, int cellX, int cellY)
    {
        if (_session is null) return;
        if (payload.Source == DragSourceKind.Warehouse)
        {
            var existing = _session.Economy.GetWarehouseItem(_session.State, payload.InstanceId);
            if (existing is not null && existing.X == cellX && existing.Y == cellY) return;
            _session.MoveWarehouseItem(payload.InstanceId, cellX, cellY);
        }
        else
        {
            _session.MoveCounterToWarehouse(cellX, cellY);
        }
    }

    private void OnOverlayDroppedOnCounter(DragPayload payload)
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
                _overlayCounter?.PlayRejectShake(res.ErrorCode == ActionErrorCode.WarehouseFull ? "仓库已满" : null);
            }
        }
    }

    private void OnOverlayDroppedOnTrash(DragPayload payload)
    {
        if (_session is null) return;
        var res = payload.Source == DragSourceKind.Warehouse
            ? _session.DiscardWarehouseItem(payload.InstanceId)
            : _session.DiscardCounterItem();
        if (res.Success)
        {
            _overlayTrash?.PlayDiscardFeedback();
        }
    }

    private void RenderCommissions()
    {
        var st = _session.State;
        var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();

        if (active.Count > 0)
        {
            _contentBox.AddChild(ShopTheme.MakeHeading("在途委托", 16, ShopTheme.Ink));
            _contentBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

            foreach (var c in active)
            {
                var recipe = _session.Data.GetCommission(c.RecipeId);
                var remain = Math.Max(0, c.DueDay - st.Day);
                var outId = recipe?.OutputItemId ?? string.Empty;
                var outItem = string.IsNullOrEmpty(outId) ? null : _session.Data.GetItem(outId);

                var activeRow = new PanelContainer();
                activeRow.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 8, 1));
                _contentBox.AddChild(activeRow);

                var hbox = new HBoxContainer();
                hbox.AddThemeConstantOverride("separation", 12);
                activeRow.AddChild(hbox);

                if (outItem is not null)
                {
                    hbox.AddChild(ShopTheme.MakeItemIconWidget(outItem.Id, outItem.Name, 36));
                }

                var titleLbl = ShopTheme.MakeHeading(outItem?.Name ?? recipe?.Title ?? c.RecipeId, 16, ShopTheme.Ink);
                titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                hbox.AddChild(titleLbl);

                var (craftsmanChip, _, _) = ShopIcons.IconMetricChip(
                    ShopIconKind.Craftsman,
                    recipe?.CraftsmanName ?? "",
                    fontSize: 14,
                    iconColor: ShopTheme.InkMuted,
                    textColor: ShopTheme.InkMuted,
                    iconSize: 14f);
                hbox.AddChild(craftsmanChip);

                if (c.DueDay <= st.Day)
                {
                    var claimBtn = ShopIcons.CreateActionButton(
                        ShopIconKind.Box,
                        "领取",
                        $"ClaimCommissionButton_{c.InstanceId}",
                        stamp: true,
                        padH: 10,
                        padV: 4,
                        fontSize: 13,
                        minWidth: 88,
                        minHeight: 32,
                        iconSize: 14f);
                    var commId = c.InstanceId;
                    claimBtn.Pressed += () => _session.ClaimCommission(commId);
                    hbox.AddChild(claimBtn);
                }
                else
                {
                    var (dueChip, _, _) = ShopIcons.IconMetricChip(
                        ShopIconKind.Clock,
                        $"第 {c.DueDay} 日交货 · 剩 {remain} 日",
                        fontSize: 14,
                        iconColor: ShopTheme.PineInk,
                        textColor: ShopTheme.PineInk,
                        font: ShopTheme.FontSemibold,
                        iconSize: 14f,
                        heading: true);
                    hbox.AddChild(dueChip);
                }
            }

            _contentBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        }

        _contentBox.AddChild(ShopTheme.MakeHeading("可派委托", 16, ShopTheme.Ink));
        _contentBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        foreach (var recipe in _session.Commissions.GetAvailableRecipes(st, _session.Data))
        {
            var check = _session.Commissions.CanStartCommission(st, _session.Data, recipe.Id);
            var outItem = _session.Data.GetItem(recipe.OutputItemId);
            var outName = outItem?.Name ?? recipe.Title;

            var rowContainer = new PanelContainer();
            rowContainer.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 12, 1));
            _contentBox.AddChild(rowContainer);

            var mainRow = new HBoxContainer();
            mainRow.AddThemeConstantOverride("separation", 18);
            rowContainer.AddChild(mainRow);

            mainRow.AddChild(ShopTheme.MakeItemIconWidget(recipe.OutputItemId, outName, 48));

            // Left-center: Output details & craftsman description
            var leftCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            leftCol.AddThemeConstantOverride("separation", 3);
            mainRow.AddChild(leftCol);

            var headerLine = new HBoxContainer();
            headerLine.AddThemeConstantOverride("separation", 10);
            leftCol.AddChild(headerLine);

            headerLine.AddChild(ShopTheme.MakeHeading(outName, 16, ShopTheme.Ink));
            headerLine.AddChild(ShopIcons.IconMetricChip(
                ShopIconKind.Coin,
                $"售 ¥{outItem?.SellPrice ?? 0}",
                fontSize: 14,
                iconColor: ShopTheme.InkSecondary,
                textColor: ShopTheme.InkSecondary,
                iconSize: 14f).Row);
            headerLine.AddChild(ShopIcons.IconMetricChip(
                ShopIconKind.Clock,
                $"{recipe.LeadDays} 日",
                fontSize: 14,
                iconColor: ShopTheme.InkSecondary,
                textColor: ShopTheme.InkSecondary,
                iconSize: 14f).Row);
            headerLine.AddChild(ShopIcons.IconMetricChip(
                ShopIconKind.Craftsman,
                recipe.CraftsmanName,
                fontSize: 14,
                iconColor: ShopTheme.InkSecondary,
                textColor: ShopTheme.InkSecondary,
                iconSize: 14f).Row);

            var desc = ShopTheme.MakeLabel(recipe.Description, 14, ShopTheme.InkMuted);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            leftCol.AddChild(desc);

            mainRow.AddChild(ShopTheme.MakeVRule(ShopTheme.PaperRule, 46));

            // Right-center: Clean tabular material & fee checklist (no nested boxes, never wraps mid-arrow)
            var reqCol = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(216, 0),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            reqCol.AddThemeConstantOverride("separation", 3);
            mainRow.AddChild(reqCol);

            foreach (var inp in recipe.Inputs)
            {
                var inName = _session.Data.GetItem(inp.ItemId)?.Name ?? inp.ItemId;
                var own = _session.Economy.GetItemCount(st, inp.ItemId);
                bool enough = own >= inp.Quantity;

                var rLine = new HBoxContainer();
                var (inChip, _, _) = ShopIcons.IconMetricChip(
                    ShopIconKind.Box,
                    inName,
                    fontSize: 14,
                    iconColor: ShopTheme.InkSecondary,
                    textColor: ShopTheme.InkSecondary,
                    iconSize: 14f);
                inChip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                rLine.AddChild(inChip);

                var qLbl = ShopTheme.MakeHeading($"{own} / {inp.Quantity}", 14, enough ? ShopTheme.PineInk : ShopTheme.DangerInk);
                rLine.AddChild(qLbl);
                reqCol.AddChild(rLine);
            }

            if (recipe.Fee > 0)
            {
                var feeLine = new HBoxContainer();
                var (fChip, _, _) = ShopIcons.IconMetricChip(
                    ShopIconKind.Coin,
                    "工费",
                    fontSize: 14,
                    iconColor: ShopTheme.InkMuted,
                    textColor: ShopTheme.InkMuted,
                    iconSize: 14f);
                fChip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                feeLine.AddChild(fChip);

                var fVal = ShopTheme.MakeHeading($"¥{recipe.Fee}", 14, st.Cash >= recipe.Fee ? ShopTheme.Ink : ShopTheme.DangerInk);
                feeLine.AddChild(fVal);
                reqCol.AddChild(feeLine);
            }

            // Right: Dispatch CTA
            var btn = ShopIcons.CreateActionButton(
                ShopIconKind.Commission,
                check.Success ? $"派发 -¥{recipe.Fee}" : ShopTheme.CompactCommissionReason(check.UnavailableKind),
                $"StartCommissionButton_{recipe.Id}",
                stamp: true,
                padH: 12,
                padV: 6,
                fontSize: 14,
                minWidth: 124,
                minHeight: 38,
                iconSize: 15f);
            btn.Disabled = !check.Success;
            btn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var id = recipe.Id;
            btn.Pressed += () => _session.StartCommission(id);
            mainRow.AddChild(btn);
        }
    }

    private void RenderPaperAndMail()
    {
        var st = _session.State;
        bool alreadyRead = st.Story.ReadPaperDays.Contains(st.Day);

        // Left Column: Pinned Newspaper Sheet (never pushed off-screen by long mail lists)
        var pv = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(384, 0),
            SizeFlagsHorizontal = SizeFlags.Fill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        pv.AddThemeConstantOverride("separation", 8);
        _splitHost.AddChild(pv);

        AddNewspaperContents(pv, 18, 15);

        var readPaperBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Newspaper,
            alreadyRead ? "今日已阅" : "翻阅镇报",
            "ReadPaperButton",
            stamp: true,
            padH: 14,
            padV: 6,
            fontSize: 14,
            minHeight: 38,
            iconSize: 15f);
        readPaperBtn.Disabled = alreadyRead;
        readPaperBtn.Pressed += () => _session.ReadTodayPaper();
        pv.AddChild(readPaperBtn);

        _splitHost.AddChild(new ColorRect
        {
            Color = ShopTheme.PaperRule,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        });

        // Right Column: Independently scrollable Letters pane
        var mailPane = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mailPane.AddThemeConstantOverride("separation", 6);
        _splitHost.AddChild(mailPane);

        mailPane.AddChild(ShopIcons.IconMetricChip(
            ShopIconKind.Mailbox,
            "柜台来信",
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true).Row);
        mailPane.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));

        // Host lets the scroll view keep its own size while edge fades sit on top of it,
        // so long letters fade out instead of being sliced by the panel border.
        var mailScrollHost = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        mailPane.AddChild(mailScrollHost);

        var mailScroll = new ScrollContainer
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        mailScrollHost.AddChild(mailScroll);

        mailScrollHost.AddChild(MakeScrollFade(top: true));
        mailScrollHost.AddChild(MakeScrollFade(top: false));

        var mailPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        mailPad.AddThemeConstantOverride("margin_right", 10);
        mailPad.AddThemeConstantOverride("margin_bottom", 8);
        mailScroll.AddChild(mailPad);

        var mailCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        mailCol.AddThemeConstantOverride("separation", 0);
        mailPad.AddChild(mailCol);

        var mails = _session.PressAndMail
            .GetAvailableMails(st, _session.Data)
            .OrderByDescending(IsLetterPending)
            .ToList();

        foreach (var mail in mails)
        {
            bool pending = IsLetterPending(mail);
            var mailEntry = new PanelContainer();
            mailEntry.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, pending ? 12 : 6, 1));
            mailCol.AddChild(mailEntry);

            var mv = new VBoxContainer();
            mv.AddThemeConstantOverride("separation", 6);
            mailEntry.AddChild(mv);

            if (pending)
            {
                AddLetterContents(mv, mail);
            }
            else
            {
                bool isExpanded = _expandedReadMailIds.Contains(mail.Id);
                int displayDay = _session.PressAndMail.GetMailDisplayDay(st, mail);
                var headerBtn = ShopIcons.CreateActionButton(
                    isExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight,
                    $"{mail.Title} · {mail.Sender} · 第 {displayDay} 日",
                    $"MailAccordionHeader_{mail.Id}",
                    paper: true,
                    padH: 10,
                    padV: 5,
                    fontSize: ShopTheme.TextSm,
                    minHeight: 34,
                    iconSize: 14f,
                    tooltip: isExpanded ? "收起信件" : "展开信件",
                    alignment: HorizontalAlignment.Left);
                headerBtn.ClipText = true;
                headerBtn.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                headerBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                mv.AddChild(headerBtn);

                var bodyWrap = new MarginContainer
                {
                    Name = $"MailAccordionBody_{mail.Id}",
                    Visible = isExpanded
                };
                bodyWrap.AddThemeConstantOverride("margin_left", 12);
                bodyWrap.AddThemeConstantOverride("margin_top", 4);
                bodyWrap.AddThemeConstantOverride("margin_bottom", 4);
                mv.AddChild(bodyWrap);

                var bodyCol = new VBoxContainer();
                bodyCol.AddThemeConstantOverride("separation", 6);
                bodyWrap.AddChild(bodyCol);

                var bodyLbl = ShopTheme.MakeLabel(mail.Body, 14, ShopTheme.InkSecondary, ShopTheme.FontSerif);
                bodyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                bodyLbl.AddThemeConstantOverride("line_spacing", 4);
                bodyCol.AddChild(bodyLbl);

                if (!string.IsNullOrWhiteSpace(mail.AttachedItemId))
                {
                    var attachedDef = _session.Data.GetItem(mail.AttachedItemId);
                    var attachedName = attachedDef?.Name ?? mail.AttachedItemId;
                    var attRow = new HBoxContainer();
                    attRow.AddThemeConstantOverride("separation", 8);
                    attRow.AddChild(ShopIcons.IconGlyph(ShopIconKind.Paperclip, 14f, ShopTheme.InkMuted));
                    attRow.AddChild(ShopTheme.MakeItemIconWidget(mail.AttachedItemId, attachedName, 22));
                    var attLbl = ShopTheme.MakeLabel($"{attachedName} · 已收", 13, ShopTheme.InkMuted);
                    attLbl.VerticalAlignment = VerticalAlignment.Center;
                    attRow.AddChild(attLbl);
                    bodyCol.AddChild(attRow);
                }

                var mid = mail.Id;
                headerBtn.Pressed += () =>
                {
                    bool nowExpanded;
                    if (_expandedReadMailIds.Contains(mid))
                    {
                        _expandedReadMailIds.Remove(mid);
                        nowExpanded = false;
                    }
                    else
                    {
                        _expandedReadMailIds.Add(mid);
                        nowExpanded = true;
                    }
                    bodyWrap.Visible = nowExpanded;
                    headerBtn.IconKind = nowExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
                    headerBtn.TooltipText = nowExpanded ? "收起信件" : "展开信件";
                };
            }
        }
    }

    private static Control MakeScrollFade(bool top)
    {
        var c = ShopTheme.PaperBg;
        var gradient = new Gradient
        {
            Colors = new[]
            {
                new Color(c.R, c.G, c.B, top ? 1f : 0f),
                new Color(c.R, c.G, c.B, top ? 0f : 1f)
            },
            Offsets = new[] { 0f, 1f }
        };
        var tex = new GradientTexture2D
        {
            Gradient = gradient,
            FillFrom = new Vector2(0f, 0f),
            FillTo = new Vector2(0f, 1f),
            Width = 16,
            Height = 24
        };
        return new TextureRect
        {
            Texture = tex,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = top ? 0f : 1f,
            AnchorBottom = top ? 0f : 1f,
            OffsetTop = top ? 0f : -26f,
            OffsetBottom = top ? 20f : 0f,
            GrowVertical = top ? GrowDirection.End : GrowDirection.Begin,
            MouseFilter = MouseFilterEnum.Ignore
        };
    }

    private void AddNewspaperContents(VBoxContainer page, int headlineSize, int bodySize)
    {
        var paper = _session.PressAndMail.GetTodayPaper(_session.State, _session.Data);
        page.AddChild(ShopTheme.MakeNewspaperMasthead(paper.SubHeadline));

        var rulesBox = new VBoxContainer();
        rulesBox.AddThemeConstantOverride("separation", 2);
        rulesBox.AddChild(ShopTheme.MakeRule(ShopTheme.Ink, 2));
        rulesBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        page.AddChild(rulesBox);

        var headline = ShopTheme.MakeHeading(paper.Headline, headlineSize, ShopTheme.Ink, ShopTheme.FontSerif);
        headline.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(headline);

        var body = ShopTheme.MakeLabel(paper.Body, bodySize, ShopTheme.InkSecondary, ShopTheme.FontSerif);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddThemeConstantOverride("line_spacing", 5);
        page.AddChild(body);
    }

    private void RenderLetters()
    {
        var st = _session.State;
        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        var selected = mails.FirstOrDefault(mail => mail.Id == _openLetterId);

        if (selected is not null)
        {
            _singleTitleLabel.Text = selected.Title;
            if (mails.Count > 1)
            {
                var back = ShopIcons.CreateActionButton(
                    ShopIconKind.ArrowIn,
                    "全部来信",
                    "AllLettersBackButton",
                    paper: true,
                    padH: 12,
                    padV: 5,
                    fontSize: 14,
                    minWidth: 104,
                    minHeight: 32,
                    iconSize: 14f);
                back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                back.Pressed += () =>
                {
                    _openLetterId = null;
                    _scroll.ScrollVertical = 0;
                    Refresh();
                };
                _contentBox.AddChild(back);
            }

            AddLetterContents(_contentBox, selected);
            return;
        }

        foreach (var mail in mails.OrderByDescending(IsLetterPending))
        {
            string marker = !_session.State.Story.ReadMailIds.Contains(mail.Id) ? " · 未阅"
                : HasUnclaimedAttachment(mail) ? " · 附物待领" : "";
            var button = ShopIcons.CreateActionButton(
                HasUnclaimedAttachment(mail) ? ShopIconKind.Paperclip : ShopIconKind.Mailbox,
                $"{mail.Title} · {mail.Sender}{marker}",
                $"LetterEntryButton_{mail.Id}",
                paper: true,
                padH: 12,
                padV: 6,
                fontSize: 15,
                minHeight: 42,
                iconSize: 16f,
                alignment: HorizontalAlignment.Left);
            button.Pressed += () => OpenLetter(mail);
            _contentBox.AddChild(button);
        }
    }

    private bool HasUnclaimedAttachment(MailDef mail) =>
        !string.IsNullOrWhiteSpace(mail.AttachedItemId) &&
        !_session.State.Story.ClaimedMailAttachments.Contains(mail.Id);

    private bool IsLetterPending(MailDef mail) =>
        !_session.State.Story.ReadMailIds.Contains(mail.Id) || HasUnclaimedAttachment(mail);

    private void OpenLetter(MailDef mail)
    {
        _openLetterId = mail.Id;
        _scroll.ScrollVertical = 0;
        if (!_session.State.Story.ReadMailIds.Contains(mail.Id))
        {
            _session.ReadMail(mail.Id, claimAttachment: false);
        }
        Refresh();
    }

    private void AddLetterContents(VBoxContainer mv, MailDef mail)
    {
        bool isReading = _mode == OverlayMode.Letters;
        bool isRead = _session.State.Story.ReadMailIds.Contains(mail.Id);
        bool hasUnclaimed = HasUnclaimedAttachment(mail);

        var displayDay = _session.PressAndMail.GetMailDisplayDay(_session.State, mail);
        var senderMeta = ShopTheme.MakeLabel($"第 {displayDay} 日 · {mail.Sender}", 12, ShopTheme.InkMuted);
        senderMeta.VerticalAlignment = VerticalAlignment.Center;
        if (isReading)
        {
            mv.AddChild(senderMeta);
        }
        else
        {
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 10);
            mv.AddChild(top);

            var titleLbl = ShopTheme.MakeHeading(mail.Title, 16, ShopTheme.Ink);
            titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            titleLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            top.AddChild(titleLbl);
            top.AddChild(senderMeta);
        }

        var bodyLbl = ShopTheme.MakeLabel(mail.Body, isReading ? 17 : 14, ShopTheme.InkSecondary, ShopTheme.FontSerif);
        bodyLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        bodyLbl.AddThemeConstantOverride("line_spacing", isReading ? 8 : 4);
        mv.AddChild(bodyLbl);

        if (isReading && string.IsNullOrWhiteSpace(mail.AttachedItemId)) return;

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 10);
        mv.AddChild(footer);

        if (!string.IsNullOrWhiteSpace(mail.AttachedItemId))
        {
            var attachedDef = _session.Data.GetItem(mail.AttachedItemId);
            var attachedName = attachedDef?.Name ?? mail.AttachedItemId;
            footer.AddChild(ShopIcons.IconGlyph(
                ShopIconKind.Paperclip,
                15f,
                hasUnclaimed ? ShopTheme.StampRed : ShopTheme.InkMuted));
            footer.AddChild(ShopTheme.MakeItemIconWidget(mail.AttachedItemId, attachedName, 26));
            var attText = hasUnclaimed ? $"{attachedName} · 待领" : $"{attachedName} · 已收";
            var attLbl = ShopTheme.MakeLabel(attText, 14, hasUnclaimed ? ShopTheme.StampRed : ShopTheme.InkMuted);
            attLbl.VerticalAlignment = VerticalAlignment.Center;
            footer.AddChild(attLbl);
        }

        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (!isRead || hasUnclaimed)
        {
            var mailBtn = ShopIcons.CreateActionButton(
                hasUnclaimed ? ShopIconKind.Paperclip : ShopIconKind.Mailbox,
                hasUnclaimed ? (isReading ? "收下附物" : "拆信收物") : "拆阅",
                $"MailActionButton_{mail.Id}",
                stamp: true,
                padH: 12,
                padV: 4,
                fontSize: 13,
                minWidth: 108,
                minHeight: 32,
                iconSize: 14f);
            var mid = mail.Id;
            mailBtn.Pressed += () => _session.ReadMail(mid);
            footer.AddChild(mailBtn);
        }
        else
        {
            footer.AddChild(ShopTheme.MakeLabel("已阅", 12, ShopTheme.InkMuted));
        }
    }

    private void RenderLiveLedger()
    {
        var st = _session.State;
        var today = st.TodayLedger;
        int util = _session.Data.Config.DailyUtilityCost;
        int projected = st.Cash - (st.Phase == GamePhase.ClosingSettlement ? 0 : util);

        // Left: Pinned Today's live receipt
        var tv = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(310, 0),
            SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        tv.AddThemeConstantOverride("separation", 8);
        _splitHost.AddChild(tv);

        tv.AddChild(ShopIcons.IconMetricChip(
            ShopIconKind.Ledger,
            $"第 {st.Day} 日 · 今日流水",
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true).Row);
        tv.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        AddReceiptRow(tv, "已接待顾客", $"{today.CustomersServed} 客 / 成交 {today.TradesCompleted} 笔", ShopTheme.Ink);
        AddReceiptRow(tv, "期初现金", ShopTheme.FormatMoney(today.StartingCash), ShopTheme.Ink);
        AddReceiptRow(tv, "售出收入", ShopTheme.FormatInflow(today.SalesIncome), today.SalesIncome > 0 ? ShopTheme.PineInk : ShopTheme.InkMuted);
        AddReceiptRow(tv, "收购支出", ShopTheme.FormatOutflow(today.PurchaseExpense), today.PurchaseExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
        AddReceiptRow(tv, "委托工费", ShopTheme.FormatOutflow(today.CommissionExpense), today.CommissionExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
        AddReceiptRow(
            tv,
            "其他往来",
            ShopTheme.FormatSignedMoney(today.OtherDelta),
            today.OtherDelta > 0 ? ShopTheme.PineInk : (today.OtherDelta < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted));
        AddReceiptRow(tv, "打烊水电", ShopTheme.FormatOutflow(util), ShopTheme.InkSecondary);
        tv.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        AddReceiptRow(
            tv,
            "预计打烊结余",
            ShopTheme.FormatMoney(projected),
            projected < 0 ? ShopTheme.DangerInk : ShopTheme.Ink,
            bold: true);

        _splitHost.AddChild(new ColorRect
        {
            Color = ShopTheme.PaperRule,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        });

        // Right: Independently scrollable Past days tabular ledger
        var hv = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        hv.AddThemeConstantOverride("separation", 0);
        _splitHost.AddChild(hv);

        hv.AddChild(ShopTheme.MakeHeading("往日账目", 16, ShopTheme.Ink));
        hv.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var colHead = new HBoxContainer();
        colHead.AddChild(MakeFixedCell("日期", 84, ShopTheme.InkMuted, 14, HorizontalAlignment.Left));
        colHead.AddChild(MakeExpandCell("接待与成交", ShopTheme.InkMuted, 14));
        colHead.AddChild(MakeFixedCell("收支", 112, ShopTheme.InkMuted, 14, HorizontalAlignment.Right));
        colHead.AddChild(MakeFixedCell("净收支", 76, ShopTheme.InkMuted, 14, HorizontalAlignment.Right));
        colHead.AddChild(MakeFixedCell("打烊结余", 88, ShopTheme.InkMuted, 14, HorizontalAlignment.Right));
        hv.AddChild(colHead);
        hv.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        hv.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));

        if (st.LedgerHistory.Count == 0)
        {
            hv.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
            hv.AddChild(ShopTheme.MakeLabel("尚无往日结算记录。", 14, ShopTheme.InkMuted));
        }
        else
        {
            var histScroll = new ScrollContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            hv.AddChild(histScroll);

            var histPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            histPad.AddThemeConstantOverride("margin_right", 8);
            histPad.AddThemeConstantOverride("margin_bottom", 6);
            histScroll.AddChild(histPad);

            var histRows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            histRows.AddThemeConstantOverride("separation", 0);
            histPad.AddChild(histRows);

            foreach (var l in st.LedgerHistory.AsEnumerable().Reverse())
            {
                int delta = l.EndingCash - l.StartingCash;
                bool isExpanded = _expandedLedgerDays.Contains(l.Day);

                var rowWrap = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                rowWrap.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 0, 4, 1));
                histRows.AddChild(rowWrap);

                var rowCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                rowCol.AddThemeConstantOverride("separation", 4);
                rowWrap.AddChild(rowCol);

                var rowBtn = new Button
                {
                    Name = $"LedgerDayRow_{l.Day}",
                    CustomMinimumSize = new Vector2(0, 34),
                    FocusMode = FocusModeEnum.None,
                    MouseDefaultCursorShape = CursorShape.PointingHand,
                    TooltipText = isExpanded ? "收起明细" : "查看明细",
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                rowBtn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
                rowBtn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(ShopTheme.PaperSubtle, Colors.Transparent, ShopTheme.RadiusSmall, 0, 0, 0));
                rowBtn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(ShopTheme.PaperHover, Colors.Transparent, ShopTheme.RadiusSmall, 0, 0, 0));
                rowBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                rowCol.AddChild(rowBtn);

                var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                ShopTheme.FillParent(row);
                rowBtn.AddChild(row);

                var dayCell = new HBoxContainer
                {
                    CustomMinimumSize = new Vector2(84, 0),
                    MouseFilter = MouseFilterEnum.Ignore,
                    SizeFlagsVertical = SizeFlags.ShrinkCenter
                };
                dayCell.AddThemeConstantOverride("separation", 4);
                var chevron = ShopIcons.IconGlyph(
                    isExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight,
                    12f,
                    ShopTheme.InkMuted);
                dayCell.AddChild(chevron);
                var dayLbl = ShopTheme.MakeHeading($"第 {l.Day:00} 日", 14, ShopTheme.Ink);
                dayLbl.VerticalAlignment = VerticalAlignment.Center;
                dayCell.AddChild(dayLbl);
                row.AddChild(dayCell);

                var summaryLbl = MakeExpandCell($"{l.CustomersServed} 客 · 成交 {l.TradesCompleted} 笔", ShopTheme.InkSecondary, 14);
                row.AddChild(summaryLbl);
                int outTotal = l.PurchaseExpense + l.CommissionExpense + l.UtilityCost;
                var inOutLbl = MakeFixedCell(
                    $"+¥{l.SalesIncome} / -¥{outTotal}",
                    112,
                    ShopTheme.InkMuted,
                    13,
                    HorizontalAlignment.Right);
                row.AddChild(inOutLbl);
                Color deltaNormalColor = delta > 0 ? ShopTheme.PineInk : (delta < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted);
                var deltaLbl = MakeFixedCell(
                    ShopTheme.FormatSignedMoney(delta),
                    76,
                    deltaNormalColor,
                    13,
                    HorizontalAlignment.Right,
                    bold: true);
                row.AddChild(deltaLbl);
                Color endNormalColor = l.EndingCash < 0 ? ShopTheme.DangerInk : ShopTheme.Ink;
                var endLbl = MakeFixedCell(
                    ShopTheme.FormatMoney(l.EndingCash),
                    88,
                    endNormalColor,
                    14,
                    HorizontalAlignment.Right,
                    bold: true);
                row.AddChild(endLbl);

                void ApplyRowColors(bool pressed)
                {
                    chevron.IconColor = pressed ? ShopTheme.Ink : ShopTheme.InkMuted;
                    summaryLbl.AddThemeColorOverride("font_color", pressed ? ShopTheme.Ink : ShopTheme.InkSecondary);
                    inOutLbl.AddThemeColorOverride("font_color", pressed ? ShopTheme.Ink : ShopTheme.InkMuted);
                    deltaLbl.AddThemeColorOverride("font_color", pressed ? ShopTheme.Ink : deltaNormalColor);
                    endLbl.AddThemeColorOverride("font_color", pressed ? ShopTheme.Ink : endNormalColor);
                }
                bool isPressed = false;
                rowBtn.ButtonDown += () => { isPressed = true; ApplyRowColors(true); };
                rowBtn.ButtonUp += () => { isPressed = false; ApplyRowColors(false); };
                rowBtn.MouseEntered += () =>
                {
                    if (isPressed || rowBtn.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed)
                    {
                        ApplyRowColors(true);
                    }
                };
                rowBtn.MouseExited += () => ApplyRowColors(false);

                var detailPanel = new PanelContainer
                {
                    Name = $"LedgerDayDetail_{l.Day}",
                    Visible = isExpanded,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                detailPanel.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakePanelPadding(ShopTheme.PaperSubtle, ShopTheme.PaperRule, 12, 8, 8, 12, 1, ShopTheme.RadiusSmall));
                rowCol.AddChild(detailPanel);

                var grid = new GridContainer
                {
                    Columns = 3,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                grid.AddThemeConstantOverride("h_separation", 16);
                grid.AddThemeConstantOverride("v_separation", 4);
                detailPanel.AddChild(grid);

                AddLedgerDetailCell(grid, "期初", ShopTheme.FormatMoney(l.StartingCash), ShopTheme.Ink);
                AddLedgerDetailCell(grid, "售出", ShopTheme.FormatInflow(l.SalesIncome), l.SalesIncome > 0 ? ShopTheme.PineInk : ShopTheme.InkMuted);
                AddLedgerDetailCell(grid, "收购", ShopTheme.FormatOutflow(l.PurchaseExpense), l.PurchaseExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
                AddLedgerDetailCell(grid, "委托", ShopTheme.FormatOutflow(l.CommissionExpense), l.CommissionExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
                AddLedgerDetailCell(
                    grid,
                    "其他",
                    ShopTheme.FormatSignedMoney(l.OtherDelta),
                    l.OtherDelta > 0 ? ShopTheme.PineInk : (l.OtherDelta < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted));
                AddLedgerDetailCell(grid, "水电", ShopTheme.FormatOutflow(l.UtilityCost), ShopTheme.InkSecondary);

                int dayKey = l.Day;
                rowBtn.Pressed += () =>
                {
                    bool nowExpanded;
                    if (_expandedLedgerDays.Contains(dayKey))
                    {
                        _expandedLedgerDays.Remove(dayKey);
                        nowExpanded = false;
                    }
                    else
                    {
                        _expandedLedgerDays.Add(dayKey);
                        nowExpanded = true;
                    }
                    detailPanel.Visible = nowExpanded;
                    chevron.Kind = nowExpanded ? ShopIconKind.ChevronDown : ShopIconKind.ChevronRight;
                    rowBtn.TooltipText = nowExpanded ? "收起明细" : "查看明细";
                };
            }
        }
    }

    private static void AddLedgerDetailCell(GridContainer grid, string key, string value, Color valColor)
    {
        var cell = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cell.AddThemeConstantOverride("separation", 6);
        var keyLbl = ShopTheme.MakeLabel(key, ShopTheme.TextXs, ShopTheme.InkMuted);
        keyLbl.VerticalAlignment = VerticalAlignment.Center;
        cell.AddChild(keyLbl);

        var valLbl = ShopTheme.MakeHeading(value, ShopTheme.TextSm, valColor);
        valLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;
        valLbl.VerticalAlignment = VerticalAlignment.Center;
        cell.AddChild(valLbl);
        grid.AddChild(cell);
    }

    private static Label MakeFixedCell(string text, float width, Color color, int size, HorizontalAlignment align, bool bold = false)
    {
        var lbl = bold ? ShopTheme.MakeHeading(text, size, color) : ShopTheme.MakeLabel(text, size, color);
        lbl.CustomMinimumSize = new Vector2(width, 0);
        lbl.HorizontalAlignment = align;
        return lbl;
    }

    private static Label MakeExpandCell(string text, Color color, int size)
    {
        var lbl = ShopTheme.MakeLabel(text, size, color);
        lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return lbl;
    }

    private void RenderBacklog()
    {
        if (_history is null || _history.Entries.Count == 0)
        {
            _contentBox.AddChild(ShopTheme.MakeLabel("暂无对话记录。", 16, ShopTheme.StageInkMuted));
            return;
        }

        var listCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        listCol.AddThemeConstantOverride("separation", 0);
        _contentBox.AddChild(listCol);

        int lastDay = -1;
        foreach (var entry in _history.Entries)
        {
            if (entry.Day != lastDay)
            {
                if (lastDay != -1)
                {
                    listCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
                }
                var dayHdr = ShopTheme.MakeLabel($"第 {entry.Day} 日", 12, ShopTheme.StageInkMuted);
                listCol.AddChild(dayHdr);
                listCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
                listCol.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
                lastDay = entry.Day;
            }

            var rowWrap = new PanelContainer();
            rowWrap.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBottomBorderBox(
                    Colors.Transparent,
                    new Color(ShopTheme.StageRule.R, ShopTheme.StageRule.G, ShopTheme.StageRule.B, 0.45f),
                    2,
                    9,
                    1));
            listCol.AddChild(rowWrap);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 16);
            rowWrap.AddChild(hbox);

            var spkColor = entry.Kind switch
            {
                LogEntryKind.Trade or LogEntryKind.Notice => ShopTheme.StageInkMuted,
                _ => entry.Speaker == "阿林" ? ShopTheme.StageInkBrass : ShopTheme.StageInk
            };

            var spk = ShopTheme.MakeHeading(entry.Speaker, 16, spkColor);
            spk.CustomMinimumSize = new Vector2(88, 0);
            spk.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            hbox.AddChild(spk);

            var txtColor = entry.Kind switch
            {
                LogEntryKind.Choice or LogEntryKind.Trade => ShopTheme.StageInkMuted,
                LogEntryKind.Notice => ShopTheme.InkSecondary,
                _ => ShopTheme.StageInk
            };
            var txt = ShopTheme.MakeLabel(entry.Text, 16, txtColor);
            txt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            txt.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            txt.AddThemeConstantOverride("line_spacing", 4);
            hbox.AddChild(txt);
        }

        Callable.From(() =>
        {
            if (IsInstanceValid(_scroll))
            {
                _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
            }
        }).CallDeferred();
    }

    private void RenderSettlement()
    {
        var ledger = _session.State.TodayLedger;
        var st = _session.State;
        int net = ledger.EndingCash - ledger.StartingCash;

        var rv = new VBoxContainer();
        rv.AddThemeConstantOverride("separation", 6);
        _staticBox.AddChild(rv);

        AddReceiptRow(rv, "接待与成交", $"{ledger.CustomersServed} 客 / 成交 {ledger.TradesCompleted} 笔", ShopTheme.Ink);
        rv.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));
        AddReceiptRow(rv, "期初现金", ShopTheme.FormatMoney(ledger.StartingCash), ShopTheme.Ink);
        AddReceiptRow(rv, "售出收入", ShopTheme.FormatInflow(ledger.SalesIncome), ledger.SalesIncome > 0 ? ShopTheme.PineInk : ShopTheme.InkMuted);
        AddReceiptRow(rv, "收购支出", ShopTheme.FormatOutflow(ledger.PurchaseExpense), ledger.PurchaseExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
        AddReceiptRow(rv, "委托工费", ShopTheme.FormatOutflow(ledger.CommissionExpense), ledger.CommissionExpense > 0 ? ShopTheme.InkSecondary : ShopTheme.InkMuted);
        AddReceiptRow(
            rv,
            "其他往来",
            ShopTheme.FormatSignedMoney(ledger.OtherDelta),
            ledger.OtherDelta > 0 ? ShopTheme.PineInk : (ledger.OtherDelta < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted));
        AddReceiptRow(rv, "每日水电", ShopTheme.FormatOutflow(ledger.UtilityCost), ShopTheme.InkSecondary);
        rv.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        AddReceiptRow(
            rv,
            "今日净收支",
            ShopTheme.FormatSignedMoney(net),
            net > 0 ? ShopTheme.PineInk : (net < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted));
        AddReceiptRow(
            rv,
            "打烊结余",
            ShopTheme.FormatMoney(ledger.EndingCash),
            ledger.EndingCash < 0 ? ShopTheme.DangerInk : ShopTheme.Ink,
            bold: true);

        var noteBox = new PanelContainer();
        noteBox.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperSubtle, ShopTheme.PaperRule, 14, 10, 10, 14, 1, ShopTheme.RadiusSmall));
        _staticBox.AddChild(noteBox);

        var noteCol = new VBoxContainer();
        noteCol.AddThemeConstantOverride("separation", 3);
        noteBox.AddChild(noteCol);
        noteCol.AddChild(ShopTheme.MakeLabel("今日手记", 14, ShopTheme.InkMuted));

        var reflect = ShopTheme.MakeLabel(_session.GetSonEveningReflection(), 16, ShopTheme.InkSecondary);
        reflect.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        reflect.AddThemeConstantOverride("line_spacing", 3);
        noteCol.AddChild(reflect);

        bool bankrupt = st.Cash < _session.Data.Config.BankruptcyThreshold;
        bool lastDay = st.Day >= _session.Data.Config.TotalDays && !bankrupt;

        var nextText = bankrupt
            ? "查看结局"
            : lastDay
                ? "满二十日 · 迎接父亲归来"
                : $"进入第 {st.Day + 1} 日";

        var proceedBtn = new Button
        {
            Text = nextText,
            CustomMinimumSize = new Vector2(0, 42)
        };
        ShopTheme.StyleStampButton(proceedBtn, 16, 8, 15);
        proceedBtn.Pressed += () =>
        {
            _mode = OverlayMode.None;
            Visible = false;
            _session.ProceedFromSettlement();
        };
        _footerBox.AddChild(proceedBtn);
    }

    private static void AddReceiptRow(VBoxContainer parent, string key, string val, Color valColor, bool bold = false)
    {
        var row = new HBoxContainer();
        var kLbl = bold
            ? ShopTheme.MakeHeading(key, 20, ShopTheme.Ink)
            : ShopTheme.MakeLabel(key, 16, ShopTheme.InkSecondary);
        kLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(kLbl);

        var vLbl = bold
            ? ShopTheme.MakeHeading(val, 20, valColor)
            : ShopTheme.MakeHeading(val, 16, valColor);
        vLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(vLbl);

        parent.AddChild(row);
    }
}
