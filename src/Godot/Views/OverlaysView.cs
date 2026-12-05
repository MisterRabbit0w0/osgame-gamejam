using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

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
    public event Action? Opened;
    public event Action? Closed;

    private GameSession _session = null!;
    private DialogueHistory? _history;
    private OverlayMode _mode = OverlayMode.None;

    private ColorRect _scrim = null!;
    private PanelContainer _modalCard = null!;
    private HBoxContainer _tabBar = null!;
    private Label _singleTitleLabel = null!;
    private Label _cashChipLabel = null!;
    private Button _closeBtn = null!;
    private ColorRect _headerRule = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _contentBox = null!;
    private HBoxContainer _splitHost = null!;
    private VBoxContainer _staticBox = null!;
    private VBoxContainer _footerBox = null!;
    private string? _armedCommissionRecipeId;
    private float _armedCommissionTimer;
    private string? _armedDiscardToken;
    private float _armedDiscardTimer;

    public OverlayMode CurrentMode => _mode;
    public bool IsOpen => Visible && _mode != OverlayMode.None;
    public Func<bool>? IsBlockedByTopModal { get; set; }
#if DEBUG
    internal Rect2 ModalCardGlobalRect => _modalCard?.GetGlobalRect() ?? new Rect2();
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

        _scrim = new ColorRect { Color = new Color(0.06f, 0.04f, 0.03f, 0.62f) };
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
            CustomMinimumSize = new Vector2(920, 540)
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

        _singleTitleLabel = ShopTheme.MakeHeading("", 21, ShopTheme.Ink);
        header.AddChild(_singleTitleLabel);

        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _cashChipLabel = ShopTheme.MakeHeading("", 16, ShopTheme.Ink);
        _cashChipLabel.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(_cashChipLabel);

        _closeBtn = new Button
        {
            Name = "OverlayCloseButton",
            Text = "关闭",
            TooltipText = "关闭",
            CustomMinimumSize = new Vector2(60, 32),
            FocusMode = FocusModeEnum.None
        };
        _closeBtn.Pressed += Close;
        _closeBtn.AddThemeColorOverride("font_focus_color", ShopTheme.Ink);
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
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        float dt = (float)delta;
        if (_armedCommissionRecipeId is not null)
        {
            _armedCommissionTimer -= dt;
            if (_armedCommissionTimer <= 0f)
            {
                ClearCommissionConfirmation();
                if (_mode == OverlayMode.Commissions)
                {
                    Refresh();
                }
            }
        }
        if (_armedDiscardToken is not null)
        {
            _armedDiscardTimer -= dt;
            if (_armedDiscardTimer <= 0f)
            {
                ClearDiscardConfirmation();
                if (_mode == OverlayMode.Inventory)
                {
                    Refresh();
                }
            }
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || _mode == OverlayMode.Settlement) return;
        if (IsBlockedByTopModal?.Invoke() == true) return;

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

        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnScrimGuiInput(InputEvent @event)
    {
        if (_mode == OverlayMode.Settlement) return;
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Close();
            AcceptEvent();
        }
    }

    public void Open(OverlayMode mode)
    {
        if (mode is OverlayMode.Newspaper or OverlayMode.Letters or OverlayMode.PaperAndMail) return;
        bool enteringSettlement = mode == OverlayMode.Settlement && _mode != OverlayMode.Settlement;
        if (_mode != mode)
        {
            ClearCommissionConfirmation();
            ClearDiscardConfirmation();
        }
        _mode = mode;
        Visible = mode != OverlayMode.None;
        _scroll.ScrollVertical = 0;
        if (Visible)
        {
            if (enteringSettlement)
            {
                Sfx.Play(SfxId.SettlementTally);
            }
            Opened?.Invoke();
        }
        Refresh();
    }

    public void Close()
    {
        if (_mode == OverlayMode.Settlement) return;
        if (!Visible && _mode == OverlayMode.None) return;
        ClearCommissionConfirmation();
        ClearDiscardConfirmation();
        _mode = OverlayMode.None;
        Visible = false;
        Sfx.Play(SfxId.UiClick);
        Closed?.Invoke();
    }

    public void ForceClose()
    {
        bool wasOpen = Visible || _mode != OverlayMode.None;
        ClearCommissionConfirmation();
        ClearDiscardConfirmation();
        _mode = OverlayMode.None;
        Visible = false;
        if (wasOpen)
        {
            Closed?.Invoke();
        }
    }

    private void ClearCommissionConfirmation()
    {
        _armedCommissionRecipeId = null;
        _armedCommissionTimer = 0f;
    }

    private void ClearDiscardConfirmation()
    {
        _armedDiscardToken = null;
        _armedDiscardTimer = 0f;
    }

    public void Refresh()
    {
        if (!Visible || _session is null) return;

        ShopTheme.ClearChildrenImmediate(_contentBox);
        ShopTheme.ClearChildrenImmediate(_splitHost);
        ShopTheme.ClearChildrenImmediate(_staticBox);
        ShopTheme.ClearChildrenImmediate(_footerBox);

        bool isSplitMode = _mode == OverlayMode.Ledger;
        bool isSettlement = _mode == OverlayMode.Settlement;
        _scroll.Visible = !isSplitMode && !isSettlement;
        _splitHost.Visible = isSplitMode;
        _staticBox.Visible = isSettlement;
        _footerBox.Visible = isSettlement;

        bool isTabbedWorkbench = _mode is OverlayMode.Inventory or OverlayMode.Commissions or OverlayMode.Ledger or OverlayMode.Backlog;

        if (isSettlement)
        {
            _modalCard.CustomMinimumSize = new Vector2(540, 0);
            _modalCard.Size = Vector2.Zero;
            var paper = TornPaperTooltip.CreateStyle();
            paper.ContentMarginLeft = 28;
            paper.ContentMarginRight = 28;
            paper.ContentMarginTop = 24;
            paper.ContentMarginBottom = 24;
            _modalCard.AddThemeStyleboxOverride("panel", paper);
        }
        else
        {
            _modalCard.CustomMinimumSize = new Vector2(940, 500);
            _modalCard.Size = new Vector2(940, 500);
            var paper = TornPaperTooltip.CreateStyle();
            paper.ContentMarginLeft = 30;
            paper.ContentMarginRight = 30;
            paper.ContentMarginTop = 24;
            paper.ContentMarginBottom = 24;
            _modalCard.AddThemeStyleboxOverride("panel", paper);
        }
        ShopTheme.StylePaperButton(_closeBtn, 12, 4, 13);
        _headerRule.Color = ShopTheme.PaperRuleStrong;

        _tabBar.Visible = isTabbedWorkbench;
        _singleTitleLabel.Visible = !isTabbedWorkbench;
        _headerRule.Visible = !isSettlement;
        _closeBtn.Visible = !isSettlement;
        _closeBtn.FocusMode = FocusModeEnum.None;
        _cashChipLabel.Visible = _mode != OverlayMode.Backlog && !isSettlement;
        _cashChipLabel.Text = $"现金  {ShopTheme.FormatMoney(_session.State.Cash)}";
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
            case OverlayMode.Ledger:
                RenderLiveLedger();
                break;
            case OverlayMode.Backlog:
                _singleTitleLabel.Text = "对话记录";
                _singleTitleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                RenderBacklog();
                break;
            case OverlayMode.Settlement:
                _singleTitleLabel.Text = $"第 {_session.State.Day} 日 打烊结算";
                _singleTitleLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
                _singleTitleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                RenderSettlement();
                break;
        }
    }

    private void RebuildWorkbenchTabs()
    {
        ShopTheme.ClearChildrenImmediate(_tabBar);

        var st = _session.State;
        var stockSnapshot = st.Inventory;
        int stockCount = stockSnapshot.Values.Sum();
        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        AddTabButton($"货架 {stockCount}", OverlayMode.Inventory);
        AddTabButton(activeComm > 0 ? $"委托 {activeComm}" : "委托", OverlayMode.Commissions);
        AddTabButton("流水", OverlayMode.Ledger);
        AddTabButton("记录", OverlayMode.Backlog);
    }

    private void AddTabButton(string label, OverlayMode targetMode)
    {
        bool active = _mode == targetMode;
        var btn = new Button
        {
            Name = $"OverlayTab_{targetMode}",
            Text = label,
            CustomMinimumSize = new Vector2(88, 34),
            FocusMode = FocusModeEnum.None
        };
        if (active)
        {
            btn.AddThemeFontOverride("font", ShopTheme.FontSemibold);
            btn.AddThemeFontSizeOverride("font_size", 14);
            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(ShopTheme.Ink, ShopTheme.Ink, ShopTheme.RadiusSmall, 14, 5, 1));
            btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(ShopTheme.Ink, ShopTheme.Ink, ShopTheme.RadiusSmall, 14, 5, 1));
            btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(ShopTheme.Ink, ShopTheme.Ink, ShopTheme.RadiusSmall, 14, 5, 1));
            btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(ShopTheme.Ink, ShopTheme.StampRed, ShopTheme.RadiusSmall, 14, 5, 1));
            btn.AddThemeColorOverride("font_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_hover_color", ShopTheme.StageInk);
        }
        else
        {
            ShopTheme.StylePaperButton(btn, 14, 5, 14);
        }
        btn.Pressed += () =>
        {
            if (_mode != targetMode)
            {
                Sfx.Play(SfxId.Paper);
                Open(targetMode);
            }
        };
        _tabBar.AddChild(btn);
    }

    private void RenderInventory()
    {
        var st = _session.State;
        var stockSnapshot = st.Inventory;
        int totalUnits = stockSnapshot.Values.Sum();
        int totalSellValue = _session.Economy.GetInventorySellValue(st, _session.Data);
        var memorials = _session.GetMemorialItems();
        bool canManage = _session.CanManageInventory;

        // Collect unplaced tradable entries (overflow) using the exact same placement keys as StorageLayout.Sync()
        var unplacedEntries = new List<(string ItemId, string EntryKey)>();
        if (st.CounterItem is { } counter && !string.IsNullOrWhiteSpace(counter.ItemId) &&
            (st.StoragePlacements is null || !st.StoragePlacements.ContainsKey(counter.InstanceId)))
        {
            unplacedEntries.Add((counter.ItemId, counter.InstanceId));
        }
        foreach (var w in st.WarehouseItems)
        {
            if (w is not null && !string.IsNullOrWhiteSpace(w.ItemId) &&
                (st.StoragePlacements is null || !st.StoragePlacements.ContainsKey(w.InstanceId)))
            {
                unplacedEntries.Add((w.ItemId, w.InstanceId));
            }
        }
        var pendingOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pid in st.PendingDeliveryItemIds)
        {
            if (string.IsNullOrWhiteSpace(pid)) continue;
            int idx = pendingOrdinals.GetValueOrDefault(pid);
            pendingOrdinals[pid] = idx + 1;
            string pendingKey = $"pending:{pid}#{idx}";
            if (st.StoragePlacements is null || !st.StoragePlacements.ContainsKey(pendingKey))
            {
                unplacedEntries.Add((pid, pendingKey));
            }
        }

        var summaryText = unplacedEntries.Count > 0
            ? $"货架现存 {totalUnits} 件   ·   待整理 {unplacedEntries.Count} 件   ·   转售总估值 ¥{totalSellValue}"
            : $"货架现存 {totalUnits} 件   ·   转售总估值 ¥{totalSellValue}   ·   留念库 {memorials.Count} 件";
        _contentBox.AddChild(ShopTheme.MakeLabel(summaryText, 13, ShopTheme.InkSecondary));
        _contentBox.AddChild(new PaperInkLine());

        if (unplacedEntries.Count > 0)
        {
            var pendingBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pendingBox.AddThemeConstantOverride("separation", 6);
            _contentBox.AddChild(pendingBox);

            pendingBox.AddChild(ShopTheme.MakeHeading($"待整理  {unplacedEntries.Count}", 14, ShopTheme.StampRed));

            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 10);
            flow.AddThemeConstantOverride("v_separation", 6);
            pendingBox.AddChild(flow);

            foreach (var grp in unplacedEntries.GroupBy(e => e.ItemId, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var def = _session.Data.GetItem(grp.Key);
                if (def is null) continue;
                int count = grp.Count();
                string entryKey = grp.Last().EntryKey;

                var chip = new PanelContainer();
                chip.AddThemeStyleboxOverride("panel", ShopTheme.MakeBox(ShopTheme.PaperSubtle, ShopTheme.StampRed, ShopTheme.RadiusSmall, 8, 4, 1));
                flow.AddChild(chip);

                var chipRow = new HBoxContainer();
                chipRow.AddThemeConstantOverride("separation", 8);
                chip.AddChild(chipRow);

                chipRow.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 30, quantityBadge: count > 1 ? count : null));

                var nameCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
                nameCol.AddThemeConstantOverride("separation", 0);
                nameCol.AddChild(ShopTheme.MakeHeading(def.Name, 13, ShopTheme.Ink));
                nameCol.AddChild(ShopTheme.MakeLabel($"{def.StorageWidth}×{def.StorageHeight}", 11, ShopTheme.InkMuted));
                chipRow.AddChild(nameCol);

                if (canManage && !def.IsNonSellableKeepsake)
                {
                    string token = $"entry:{entryKey}";
                    bool isArmed = string.Equals(_armedDiscardToken, token, StringComparison.Ordinal);
                    var chipDiscardBtn = new Button
                    {
                        Name = $"PendingDiscardButton_{def.Id}",
                        Text = isArmed ? "确认丢弃" : "丢弃",
                        CustomMinimumSize = new Vector2(isArmed ? 72 : 46, 24),
                        SizeFlagsVertical = SizeFlags.ShrinkCenter,
                        FocusMode = FocusModeEnum.None,
                        MouseDefaultCursorShape = CursorShape.PointingHand
                    };
                    if (isArmed)
                    {
                        ShopTheme.StyleStampButton(chipDiscardBtn, padH: 8, padV: 2, fontSize: 12);
                    }
                    else
                    {
                        ShopTheme.StylePaperButton(chipDiscardBtn, padH: 8, padV: 2, fontSize: 12);
                        chipDiscardBtn.AddThemeColorOverride("font_color", ShopTheme.DangerInk);
                    }

                    var targetKey = entryKey;
                    var targetToken = token;
                    chipDiscardBtn.Pressed += () =>
                    {
                        if (!_session.CanManageInventory) return;
                        if (!string.Equals(_armedDiscardToken, targetToken, StringComparison.Ordinal))
                        {
                            _armedDiscardToken = targetToken;
                            _armedDiscardTimer = 3.0f;
                            Sfx.Play(SfxId.UiArm);
                            Refresh();
                            return;
                        }

                        ClearDiscardConfirmation();
                        _session.DiscardOwnedEntry(targetKey);
                        Refresh();
                    };
                    chipRow.AddChild(chipDiscardBtn);
                }
            }

            _contentBox.AddChild(new PaperInkLine());
        }

        if (stockSnapshot.Count == 0)
        {
            var empty = ShopTheme.MakeLabel("当前货架已空。", 15, ShopTheme.InkMuted);
            _contentBox.AddChild(empty);
        }
        else
        {
            var grid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            grid.AddThemeConstantOverride("h_separation", 24);
            grid.AddThemeConstantOverride("v_separation", 0);
            _contentBox.AddChild(grid);

            foreach (var (itemId, qty) in stockSnapshot.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var def = _session.Data.GetItem(itemId);
                if (def is null) continue;

                var cell = new PanelContainer
                {
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                cell.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 10, 1));
                grid.AddChild(cell);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 10);
                cell.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 44, def.IsMemorial, qty));

                var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                infoCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(infoCol);

                var topLine = new HBoxContainer();
                topLine.AddThemeConstantOverride("separation", 8);
                infoCol.AddChild(topLine);

                topLine.AddChild(ShopTheme.MakeHeading(def.Name, 15, ShopTheme.Ink));
                var catLbl = ShopTheme.MakeLabel($"{def.StorageWidth}×{def.StorageHeight} · {ShopView.CategoryLabel(def.Category)}", 12, ShopTheme.InkMuted);
                catLbl.VerticalAlignment = VerticalAlignment.Bottom;
                topLine.AddChild(catLbl);

                var descLbl = ShopTheme.MakeLabel(def.Description, 13, ShopTheme.InkSecondary);
                descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                infoCol.AddChild(descLbl);

                int margin = def.SellPrice - def.BuyPrice;
                var priceCol = new VBoxContainer
                {
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    CustomMinimumSize = new Vector2(88, 0)
                };
                priceCol.AddThemeConstantOverride("separation", 3);
                row.AddChild(priceCol);

                var sellLbl = ShopTheme.MakeHeading($"售 ¥{def.SellPrice}", 15, ShopTheme.Ink);
                sellLbl.HorizontalAlignment = HorizontalAlignment.Right;
                priceCol.AddChild(sellLbl);

                var costLbl = ShopTheme.MakeLabel($"进 ¥{def.BuyPrice} · 利 {ShopTheme.FormatSignedMoney(margin)}", 11, ShopTheme.InkMuted);
                costLbl.HorizontalAlignment = HorizontalAlignment.Right;
                priceCol.AddChild(costLbl);

                // Inline 2-click armed discard for any owned tradable stock (covers pending, warehouse, and counter)
                if (canManage && !def.IsNonSellableKeepsake && qty > 0)
                {
                    string token = $"item:{itemId}";
                    bool isArmed = string.Equals(_armedDiscardToken, token, StringComparison.Ordinal);
                    var discardBtn = new Button
                    {
                        Name = $"InventoryDiscardButton_{itemId}",
                        Text = isArmed ? "确认丢弃" : "丢弃",
                        CustomMinimumSize = new Vector2(isArmed ? 78 : 54, 24),
                        SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
                        FocusMode = FocusModeEnum.None,
                        MouseDefaultCursorShape = CursorShape.PointingHand
                    };
                    if (isArmed)
                    {
                        ShopTheme.StyleStampButton(discardBtn, padH: 8, padV: 2, fontSize: 12);
                    }
                    else
                    {
                        ShopTheme.StylePaperButton(discardBtn, padH: 8, padV: 2, fontSize: 12);
                        discardBtn.AddThemeColorOverride("font_color", ShopTheme.DangerInk);
                    }

                    var targetId = itemId;
                    var targetToken = token;
                    discardBtn.Pressed += () =>
                    {
                        if (!_session.CanManageInventory) return;
                        if (!string.Equals(_armedDiscardToken, targetToken, StringComparison.Ordinal))
                        {
                            _armedDiscardToken = targetToken;
                            _armedDiscardTimer = 3.0f;
                            Sfx.Play(SfxId.UiArm);
                            Refresh();
                            return;
                        }

                        ClearDiscardConfirmation();
                        TryDiscardStockItem(targetId);
                        Refresh();
                    };
                    priceCol.AddChild(discardBtn);
                }
            }
        }

        if (memorials.Count > 0)
        {
            _contentBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
            _contentBox.AddChild(ShopTheme.MakeHeading("留念库", 16, ShopTheme.Ink));
            _contentBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

            var memGrid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            memGrid.AddThemeConstantOverride("h_separation", 24);
            memGrid.AddThemeConstantOverride("v_separation", 0);
            _contentBox.AddChild(memGrid);

            foreach (var mem in memorials)
            {
                var def = _session.Data.GetItem(mem.ItemId);
                if (def is null) continue;

                var cell = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                cell.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 10, 1));
                memGrid.AddChild(cell);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                cell.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 44, isMemorial: true));

                var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                infoCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(infoCol);

                infoCol.AddChild(ShopTheme.MakeHeading(def.Name, 15, ShopTheme.Ink));
                var descLbl = ShopTheme.MakeLabel(def.Description, 13, ShopTheme.InkSecondary);
                descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                infoCol.AddChild(descLbl);
            }
        }
    }

    private void TryDiscardStockItem(string itemId)
    {
        if (!string.IsNullOrWhiteSpace(itemId))
        {
            _session.DiscardItemById(itemId);
        }
    }

    private void RenderCommissions()
    {
        var st = _session.State;
        bool canManage = _session.CanManageInventory;
        if (!canManage)
        {
            ClearCommissionConfirmation();
        }
        var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();

        if (active.Count > 0)
        {
            _contentBox.AddChild(ShopTheme.MakeHeading("在途委托", 15, ShopTheme.Ink));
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

                var titleLbl = ShopTheme.MakeHeading(outItem?.Name ?? recipe?.Title ?? c.RecipeId, 15, ShopTheme.Ink);
                titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                hbox.AddChild(titleLbl);

                var craftsmanLbl = ShopTheme.MakeLabel(recipe?.CraftsmanName ?? "", 13, ShopTheme.InkMuted);
                hbox.AddChild(craftsmanLbl);

                if (remain == 0)
                {
                    var claim = new Button
                    {
                        Text = canManage ? "领取" : "已打烊",
                        Disabled = !canManage
                    };
                    if (canManage) ShopTheme.StyleStampButton(claim, 12, 5, 14);
                    else ShopTheme.StylePaperButton(claim, 12, 5, 14);
                    var instanceId = c.InstanceId;
                    claim.Pressed += () => _session.ClaimCommission(instanceId);
                    hbox.AddChild(claim);
                }
                else
                {
                    var dueLbl = ShopTheme.MakeHeading($"第 {c.DueDay} 日交货 · 剩 {remain} 日", 13, ShopTheme.PineInk);
                    hbox.AddChild(dueLbl);
                }
            }

            _contentBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        }

        _contentBox.AddChild(ShopTheme.MakeHeading("可派委托", 15, ShopTheme.Ink));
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

            headerLine.AddChild(ShopTheme.MakeHeading(outName, 17, ShopTheme.Ink));
            var meta = ShopTheme.MakeLabel(
                $"售 ¥{outItem?.SellPrice ?? 0}  ·  工期 {recipe.LeadDays} 日  ·  {recipe.CraftsmanName}",
                13,
                ShopTheme.InkSecondary);
            meta.VerticalAlignment = VerticalAlignment.Bottom;
            headerLine.AddChild(meta);

            var desc = ShopTheme.MakeLabel(recipe.Description, 13, ShopTheme.InkMuted);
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
                var nLbl = ShopTheme.MakeLabel(inName, 13, ShopTheme.InkSecondary);
                nLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                rLine.AddChild(nLbl);

                var qLbl = ShopTheme.MakeHeading($"{own} / {inp.Quantity}", 13, enough ? ShopTheme.PineInk : ShopTheme.DangerInk);
                rLine.AddChild(qLbl);
                reqCol.AddChild(rLine);
            }

            if (recipe.Fee > 0)
            {
                var feeLine = new HBoxContainer();
                var fKey = ShopTheme.MakeLabel("加工工费", 13, ShopTheme.InkMuted);
                fKey.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                feeLine.AddChild(fKey);

                var fVal = ShopTheme.MakeHeading($"¥{recipe.Fee}", 13, st.Cash >= recipe.Fee ? ShopTheme.Ink : ShopTheme.DangerInk);
                feeLine.AddChild(fVal);
                reqCol.AddChild(feeLine);
            }

            // Right: Dispatch CTA (two-click inline confirmation)
            bool canDispatch = canManage && check.Success;
            bool isArmed = canDispatch && string.Equals(_armedCommissionRecipeId, recipe.Id, StringComparison.Ordinal);
            var btn = new Button
            {
                Name = $"CommissionDispatchButton_{recipe.Id}",
                Text = !canManage
                    ? "已打烊"
                    : !check.Success
                        ? ShopTheme.CompactCommissionReason(check.UnavailableKind)
                        : isArmed
                            ? "确认派发"
                            : $"派发  -¥{recipe.Fee}",
                Disabled = !canDispatch,
                CustomMinimumSize = new Vector2(120, 38),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                FocusMode = FocusModeEnum.None
            };
            if (isArmed)
            {
                ShopTheme.StyleStampButton(btn, 12, 6, 14);
            }
            else
            {
                ShopTheme.StylePaperButton(btn, 12, 6, 14);
            }
            var id = recipe.Id;
            btn.Pressed += () =>
            {
                if (!_session.CanManageInventory) return;
                if (!string.Equals(_armedCommissionRecipeId, id, StringComparison.Ordinal))
                {
                    _armedCommissionRecipeId = id;
                    _armedCommissionTimer = 3.0f;
                    Sfx.Play(SfxId.UiArm);
                    Refresh();
                    return;
                }

                ClearCommissionConfirmation();
                _session.StartCommission(id);
            };
            mainRow.AddChild(btn);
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

        tv.AddChild(ShopTheme.MakeHeading($"第 {st.Day} 日 · 今日流水", 17, ShopTheme.Ink));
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

        hv.AddChild(ShopTheme.MakeHeading("往日账目", 17, ShopTheme.Ink));
        hv.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var colHead = new HBoxContainer();
        colHead.AddChild(MakeFixedCell("日期", 72, ShopTheme.InkMuted, 12, HorizontalAlignment.Left));
        colHead.AddChild(MakeExpandCell("接待与成交", ShopTheme.InkMuted, 12));
        colHead.AddChild(MakeFixedCell("收支", 112, ShopTheme.InkMuted, 12, HorizontalAlignment.Right));
        colHead.AddChild(MakeFixedCell("净收支", 76, ShopTheme.InkMuted, 12, HorizontalAlignment.Right));
        colHead.AddChild(MakeFixedCell("打烊结余", 88, ShopTheme.InkMuted, 12, HorizontalAlignment.Right));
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
                var rowWrap = new PanelContainer();
                rowWrap.AddThemeStyleboxOverride(
                    "panel",
                    ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 0, 8, 1));
                histRows.AddChild(rowWrap);

                var row = new HBoxContainer();
                rowWrap.AddChild(row);

                row.AddChild(MakeFixedCell($"第 {l.Day:00} 日", 72, ShopTheme.Ink, 14, HorizontalAlignment.Left, bold: true));
                row.AddChild(MakeExpandCell($"{l.CustomersServed} 客 · 成交 {l.TradesCompleted} 笔", ShopTheme.InkSecondary, 14));
                int inTotal = l.SalesIncome + Math.Max(0, l.OtherDelta);
                int outTotal = l.PurchaseExpense + l.CommissionExpense + l.UtilityCost + Math.Max(0, -l.OtherDelta);
                row.AddChild(MakeFixedCell(
                    $"+¥{inTotal} / -¥{outTotal}",
                    112,
                    ShopTheme.InkMuted,
                    13,
                    HorizontalAlignment.Right));
                row.AddChild(MakeFixedCell(
                    ShopTheme.FormatSignedMoney(delta),
                    76,
                    delta > 0 ? ShopTheme.PineInk : (delta < 0 ? ShopTheme.DangerInk : ShopTheme.InkMuted),
                    13,
                    HorizontalAlignment.Right,
                    bold: true));
                row.AddChild(MakeFixedCell(
                    ShopTheme.FormatMoney(l.EndingCash),
                    88,
                    l.EndingCash < 0 ? ShopTheme.DangerInk : ShopTheme.Ink,
                    14,
                    HorizontalAlignment.Right,
                    bold: true));
            }
        }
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
            _contentBox.AddChild(ShopTheme.MakeLabel("暂无对话记录。", 15, ShopTheme.InkMuted));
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
                var dayHdr = ShopTheme.MakeLabel($"第 {entry.Day} 日", 12, ShopTheme.InkMuted);
                listCol.AddChild(dayHdr);
                listCol.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
                listCol.AddChild(new PaperInkLine());
                lastDay = entry.Day;
            }

            var rowWrap = new PanelContainer();
            rowWrap.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 9, 1));
            listCol.AddChild(rowWrap);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 16);
            rowWrap.AddChild(hbox);

            var spkColor = entry.Kind switch
            {
                LogEntryKind.Trade or LogEntryKind.Notice => ShopTheme.InkMuted,
                _ => entry.Speaker == "李霏" ? ShopTheme.StampRed : ShopTheme.Ink
            };

            var spk = ShopTheme.MakeHeading(entry.Speaker, 15, spkColor);
            spk.CustomMinimumSize = new Vector2(88, 0);
            spk.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            hbox.AddChild(spk);

            var txtColor = entry.Kind switch
            {
                LogEntryKind.Choice or LogEntryKind.Trade => ShopTheme.InkMuted,
                LogEntryKind.Notice => ShopTheme.InkSecondary,
                _ => ShopTheme.Ink
            };
            var txt = ShopTheme.MakeLabel(entry.Text, 16, txtColor, ShopTheme.FontNarrative);
            txt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            txt.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            txt.AddThemeConstantOverride("line_spacing", 2);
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
        rv.AddChild(new PaperInkLine());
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
        rv.AddChild(new PaperInkLine());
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

        bool bankrupt = st.Cash < _session.Data.Config.BankruptcyThreshold;
        bool hasNightEvents = !bankrupt && _session.HasPendingPostSettlementEvents();

        var counterItems = _session.GetCounterItemNames();
        if (counterItems.Count > 0)
        {
            rv.AddChild(new PaperInkLine());
            AddReceiptRow(rv, "柜台未收", $"{counterItems.Count} 件", ShopTheme.DangerInk);
            var counterSummary = GameSession.FormatItemNameSummary(counterItems, wrapQuotes: true);
            var dogWarnText = hasNightEvents
                ? $"入夜前若不收起，柜台上的{counterSummary}会被狗偷走。"
                : $"打烊未收，柜台上的{counterSummary}夜里会被狗偷走。";
            var dogWarnLbl = ShopTheme.MakeLabel(dogWarnText, 13, ShopTheme.DangerInk, ShopTheme.FontNarrative);
            dogWarnLbl.Name = "SettlementCounterDogWarning";
            dogWarnLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            dogWarnLbl.AddThemeConstantOverride("line_spacing", 2);
            rv.AddChild(dogWarnLbl);
        }

        var reflection = _session.GetSonEveningReflection();
        if (!string.IsNullOrWhiteSpace(reflection))
        {
            rv.AddChild(new PaperInkLine());
            var reflectionLbl = ShopTheme.MakeLabel(reflection, 14, ShopTheme.InkSecondary, ShopTheme.FontNarrative);
            reflectionLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            reflectionLbl.AddThemeConstantOverride("line_spacing", 3);
            rv.AddChild(reflectionLbl);
        }

        var nextText = bankrupt
            ? "查看结局"
            : hasNightEvents
                ? "进入夜晚"
                : (st.Day >= _session.Data.Config.TotalDays ? "迎接归来" : "结束一天");

        var proceedBtn = new Button
        {
            Name = "SettlementProceedButton",
            Text = nextText,
            CustomMinimumSize = new Vector2(0, 42)
        };
        proceedBtn.AddThemeFontOverride("font", ShopTheme.FontSemibold);
        proceedBtn.AddThemeFontSizeOverride("font_size", 16);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
        {
            var fill = state == "hover" ? ShopTheme.PaperHover : state == "pressed" ? ShopTheme.PaperSubtle : Colors.Transparent;
            proceedBtn.AddThemeStyleboxOverride(state, ShopTheme.MakeBox(fill, Colors.Transparent, 0, 16, 8, 0));
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            proceedBtn.AddThemeColorOverride(state, ShopTheme.InkSecondary);
        var outline = new PaperInkLine { IsFrame = true };
        proceedBtn.AddChild(outline);
        ShopTheme.FillParent(outline);
        proceedBtn.Pressed += () =>
        {
            Sfx.Play(hasNightEvents || bankrupt ? SfxId.Paper : SfxId.DayEnd);
            _mode = OverlayMode.None;
            Visible = false;
            Closed?.Invoke();
            _session.ProceedFromSettlement();
            if (!bankrupt && !hasNightEvents && _session.IsAwaitingEndDay)
            {
                _session.EndDay();
            }
        };
        _footerBox.AddChild(proceedBtn);
    }

    private static void AddReceiptRow(VBoxContainer parent, string key, string val, Color valColor, bool bold = false)
    {
        var row = new HBoxContainer();
        var kLbl = bold
            ? ShopTheme.MakeHeading(key, 16, ShopTheme.Ink)
            : ShopTheme.MakeLabel(key, 14, ShopTheme.InkSecondary);
        kLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(kLbl);

        var vLbl = bold
            ? ShopTheme.MakeHeading(val, 20, valColor)
            : ShopTheme.MakeHeading(val, 15, valColor);
        vLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(vLbl);

        parent.AddChild(row);
    }
}
