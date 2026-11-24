using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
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
    private GameSession _session = null!;
    private DialogueHistory? _history;
    private OverlayMode _mode = OverlayMode.None;
    private string? _openLetterId;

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

    public OverlayMode CurrentMode => _mode;
    public bool IsOpen => Visible && _mode != OverlayMode.None;
    public Func<bool>? IsBlockedByTopModal { get; set; }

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
            Text = "关闭",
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
        _mode = mode;
        Visible = mode != OverlayMode.None;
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

    public void Close()
    {
        if (_mode == OverlayMode.Settlement) return;
        _mode = OverlayMode.None;
        Visible = false;
    }

    public void ForceClose()
    {
        _mode = OverlayMode.None;
        Visible = false;
    }

    public void Refresh()
    {
        if (!Visible || _session is null) return;

        ShopTheme.ClearChildrenImmediate(_contentBox);
        ShopTheme.ClearChildrenImmediate(_splitHost);
        ShopTheme.ClearChildrenImmediate(_staticBox);
        ShopTheme.ClearChildrenImmediate(_footerBox);

        bool isSplitMode = _mode is OverlayMode.PaperAndMail or OverlayMode.Ledger;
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
            ShopTheme.StyleStageButton(_closeBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
            _headerRule.Color = ShopTheme.StageRule;
        }
        else if (isSettlement)
        {
            _modalCard.CustomMinimumSize = new Vector2(540, 0);
            _modalCard.Size = Vector2.Zero;
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 24, 20, 20, 24, 1, ShopTheme.RadiusPanel, withShadow: true));
            ShopTheme.StylePaperButton(_closeBtn, 12, 4, 13);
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
            ShopTheme.StylePaperButton(_closeBtn, 12, 4, 13);
            _headerRule.Color = ShopTheme.PaperRuleStrong;
        }
        else
        {
            _modalCard.CustomMinimumSize = new Vector2(920, 480);
            _modalCard.Size = new Vector2(920, 480);
            _modalCard.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.PaperRuleStrong, 22, 18, 18, 22, 1, ShopTheme.RadiusPanel, withShadow: true));
            ShopTheme.StylePaperButton(_closeBtn, 12, 4, 13);
            _headerRule.Color = ShopTheme.PaperRuleStrong;
        }

        _tabBar.Visible = isTabbedWorkbench;
        _singleTitleLabel.Visible = !isTabbedWorkbench && _mode != OverlayMode.Newspaper;
        _headerRule.Visible = _mode != OverlayMode.Newspaper;
        _closeBtn.Visible = !isSettlement;
        _closeBtn.FocusMode = isReading ? FocusModeEnum.All : FocusModeEnum.None;
        _cashChipLabel.Visible = _mode != OverlayMode.Backlog && !isSettlement && !isReading;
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
        int stockCount = st.Inventory.Values.Sum();
        int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        int unread = (st.Story.ReadPaperDays.Contains(st.Day) ? 0 : 1)
                     + mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                        (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));

        AddTabButton($"货架 {stockCount}", OverlayMode.Inventory);
        AddTabButton(activeComm > 0 ? $"委托 {activeComm}" : "委托", OverlayMode.Commissions);
        AddTabButton(unread > 0 ? $"报箱 {unread}" : "报箱", OverlayMode.PaperAndMail);
        AddTabButton("账本", OverlayMode.Ledger);
    }

    private void AddTabButton(string label, OverlayMode targetMode)
    {
        bool active = _mode == targetMode;
        var btn = new Button
        {
            Text = label,
            CustomMinimumSize = new Vector2(104, 34),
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
        btn.Pressed += () => Open(targetMode);
        _tabBar.AddChild(btn);
    }

    private void RenderInventory()
    {
        var st = _session.State;
        int totalUnits = st.Inventory.Values.Sum();
        int totalSellValue = _session.Economy.GetInventorySellValue(st, _session.Data);

        var summaryText = $"货架现存 {totalUnits} 件   ·   转售总估值 ¥{totalSellValue}   ·   店墙留念 {st.MemorialIds.Count} 件";
        _contentBox.AddChild(ShopTheme.MakeLabel(summaryText, 13, ShopTheme.InkSecondary));
        _contentBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        if (st.Inventory.Count == 0)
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

            foreach (var (itemId, qty) in st.Inventory.OrderBy(k => k.Key))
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
                row.AddThemeConstantOverride("separation", 12);
                cell.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 44, def.IsMemorial, qty));

                var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                infoCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(infoCol);

                var topLine = new HBoxContainer();
                topLine.AddThemeConstantOverride("separation", 8);
                infoCol.AddChild(topLine);

                topLine.AddChild(ShopTheme.MakeHeading(def.Name, 16, ShopTheme.Ink));
                var catLbl = ShopTheme.MakeLabel(ShopView.CategoryLabel(def.Category), 12, ShopTheme.InkMuted);
                catLbl.VerticalAlignment = VerticalAlignment.Bottom;
                topLine.AddChild(catLbl);

                var descLbl = ShopTheme.MakeLabel(def.Description, 13, ShopTheme.InkSecondary);
                descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                infoCol.AddChild(descLbl);

                int margin = def.SellPrice - def.BuyPrice;
                var priceCol = new VBoxContainer
                {
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    CustomMinimumSize = new Vector2(96, 0)
                };
                priceCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(priceCol);

                var sellLbl = ShopTheme.MakeHeading($"售 ¥{def.SellPrice}", 16, ShopTheme.Ink);
                sellLbl.HorizontalAlignment = HorizontalAlignment.Right;
                priceCol.AddChild(sellLbl);

                var costLbl = ShopTheme.MakeLabel($"进 ¥{def.BuyPrice} · 利 +{margin}", 12, ShopTheme.InkMuted);
                costLbl.HorizontalAlignment = HorizontalAlignment.Right;
                priceCol.AddChild(costLbl);
            }
        }

        if (st.MemorialIds.Count > 0)
        {
            _contentBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
            _contentBox.AddChild(ShopTheme.MakeHeading("店墙留念", 16, ShopTheme.Ink));
            _contentBox.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

            var memGrid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            memGrid.AddThemeConstantOverride("h_separation", 24);
            memGrid.AddThemeConstantOverride("v_separation", 0);
            _contentBox.AddChild(memGrid);

            foreach (var mid in st.MemorialIds)
            {
                var def = _session.Data.GetItem(mid);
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

    private void RenderCommissions()
    {
        var st = _session.State;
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

                var dueLbl = ShopTheme.MakeHeading($"第 {c.DueDay} 日交货 · 剩 {remain} 日", 13, ShopTheme.PineInk);
                hbox.AddChild(dueLbl);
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

            // Right: Dispatch CTA
            var btn = new Button
            {
                Text = check.Success ? $"派发  -¥{recipe.Fee}" : ShopTheme.CompactCommissionReason(check.Message),
                Disabled = !check.Success,
                CustomMinimumSize = new Vector2(120, 38),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            ShopTheme.StyleStampButton(btn, 12, 6, 14);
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

        var readPaperBtn = new Button
        {
            Text = alreadyRead ? "今日已阅" : "翻阅镇报",
            Disabled = alreadyRead,
            CustomMinimumSize = new Vector2(0, 38)
        };
        ShopTheme.StyleStampButton(readPaperBtn, 14, 6, 14);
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

        mailPane.AddChild(ShopTheme.MakeHeading("柜台来信", 17, ShopTheme.Ink));
        mailPane.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));

        var mailScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        mailPane.AddChild(mailScroll);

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

        foreach (var mail in _session.PressAndMail.GetAvailableMails(st, _session.Data))
        {
            var mailEntry = new PanelContainer();
            mailEntry.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBottomBorderBox(Colors.Transparent, ShopTheme.PaperRule, 2, 12, 1));
            mailCol.AddChild(mailEntry);

            var mv = new VBoxContainer();
            mv.AddThemeConstantOverride("separation", 6);
            mailEntry.AddChild(mv);

            AddLetterContents(mv, mail);
        }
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

        var headline = ShopTheme.MakeHeading(paper.Headline, headlineSize, ShopTheme.Ink);
        headline.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(headline);

        var body = ShopTheme.MakeLabel(paper.Body, bodySize, ShopTheme.InkSecondary);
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
                var back = new Button { Text = "全部来信", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
                ShopTheme.StylePaperButton(back);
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
            string marker = !_session.State.Story.ReadMailIds.Contains(mail.Id) ? "  ·  未阅"
                : HasUnclaimedAttachment(mail) ? "  ·  附物待领" : "";
            var button = new Button
            {
                Text = $"{mail.Title}  ·  {mail.Sender}{marker}",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 42)
            };
            ShopTheme.StylePaperButton(button, 12, 6, 15);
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

        var bodyLbl = ShopTheme.MakeLabel(mail.Body, isReading ? 17 : 14, ShopTheme.InkSecondary);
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
            footer.AddChild(ShopTheme.MakeItemIconWidget(mail.AttachedItemId, attachedName, 26));
            var attText = hasUnclaimed ? $"随信附物：{attachedName} · 待领" : $"随信附物：{attachedName} · 已收";
            var attLbl = ShopTheme.MakeLabel(attText, 13, hasUnclaimed ? ShopTheme.StampRed : ShopTheme.InkMuted);
            attLbl.VerticalAlignment = VerticalAlignment.Center;
            footer.AddChild(attLbl);
        }

        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (!isRead || hasUnclaimed)
        {
            var mailBtn = new Button
            {
                Text = hasUnclaimed ? (isReading ? "收下附物" : "拆信收物") : "拆阅",
                CustomMinimumSize = new Vector2(96, 32)
            };
            ShopTheme.StyleStampButton(mailBtn, 12, 4, 13);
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
                int outTotal = l.PurchaseExpense + l.CommissionExpense + l.UtilityCost;
                row.AddChild(MakeFixedCell(
                    $"+¥{l.SalesIncome} / -¥{outTotal}",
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
            _contentBox.AddChild(ShopTheme.MakeLabel("暂无对话记录。", 15, ShopTheme.StageInkMuted));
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
                ShopTheme.MakeBottomBorderBox(Colors.Transparent, new Color(1f, 0.94f, 0.86f, 0.08f), 2, 9, 1));
            listCol.AddChild(rowWrap);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 16);
            rowWrap.AddChild(hbox);

            var spkColor = entry.Kind switch
            {
                LogEntryKind.Trade or LogEntryKind.Notice => ShopTheme.StageInkMuted,
                _ => entry.Speaker == "阿林" ? ShopTheme.StageInkBrass : ShopTheme.StageInk
            };

            var spk = ShopTheme.MakeHeading(entry.Speaker, 15, spkColor);
            spk.CustomMinimumSize = new Vector2(88, 0);
            spk.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            hbox.AddChild(spk);

            var txtColor = entry.Kind switch
            {
                LogEntryKind.Choice or LogEntryKind.Trade => ShopTheme.StageInkMuted,
                LogEntryKind.Notice => new Color("E4DACB"),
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
        noteCol.AddChild(ShopTheme.MakeLabel("今日手记", 12, ShopTheme.InkMuted));

        var reflect = ShopTheme.MakeLabel(_session.GetSonEveningReflection(), 14, ShopTheme.InkSecondary);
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
