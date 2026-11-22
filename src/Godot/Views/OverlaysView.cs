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
    Settlement
}

public partial class OverlaysView : Control
{
    private GameSession _session = null!;
    private OverlayMode _mode = OverlayMode.None;

    private ColorRect _scrim = null!;
    private PanelContainer _modalCard = null!;
    private Label _titleLabel = null!;
    private Button _closeBtn = null!;
    private VBoxContainer _contentBox = null!;

    public void Bind(GameSession session)
    {
        _session = session;
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        Visible = false;

        _scrim = new ColorRect { Color = new Color(0.12f, 0.08f, 0.05f, 0.62f) };
        AddChild(_scrim);
        ShopTheme.FillParent(_scrim);

        var center = new CenterContainer();
        AddChild(center);
        ShopTheme.FillParent(center);

        _modalCard = new PanelContainer
        {
            CustomMinimumSize = new Vector2(860, 580)
        };
        _modalCard.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.WoodDark, 3, 14, 22, withShadow: true));
        center.AddChild(_modalCard);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        _modalCard.AddChild(vbox);

        var header = new HBoxContainer();
        vbox.AddChild(header);

        _titleLabel = ShopTheme.MakeTitleLabel("", 26, ShopTheme.WoodDark);
        _titleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(_titleLabel);

        _closeBtn = new Button { Text = "关闭", CustomMinimumSize = new Vector2(84, 38) };
        _closeBtn.Pressed += Close;
        header.AddChild(_closeBtn);

        vbox.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(scroll);

        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _contentBox.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(_contentBox);
    }

    public void Open(OverlayMode mode)
    {
        _mode = mode;
        Visible = mode != OverlayMode.None;
        Refresh();
    }

    public void Close()
    {
        if (_mode == OverlayMode.Settlement) return;
        _mode = OverlayMode.None;
        Visible = false;
    }

    public void Refresh()
    {
        if (!Visible || _session is null) return;

        foreach (var child in _contentBox.GetChildren())
        {
            child.QueueFree();
        }

        _closeBtn.Visible = _mode != OverlayMode.Settlement;

        switch (_mode)
        {
            case OverlayMode.Inventory:
                _titleLabel.Text = "店内货架与留念陈列";
                RenderInventory();
                break;
            case OverlayMode.Commissions:
                _titleLabel.Text = "对外委托与加工进度";
                RenderCommissions();
                break;
            case OverlayMode.PaperAndMail:
                _titleLabel.Text = "每日《青山镇报》与信箱";
                RenderPaperAndMail();
                break;
            case OverlayMode.Settlement:
                _titleLabel.Text = $"第 {_session.State.Day} 日 · 打烊结算账单";
                RenderSettlement();
                break;
        }
    }

    private void RenderInventory()
    {
        var st = _session.State;
        _contentBox.AddChild(ShopTheme.MakeTitleLabel("可交易库存", 20, ShopTheme.WoodMid));

        if (st.Inventory.Count == 0)
        {
            _contentBox.AddChild(new Label { Text = "货架目前空空如也。" });
        }
        else
        {
            foreach (var (itemId, qty) in st.Inventory.OrderBy(k => k.Key))
            {
                var def = _session.Data.GetItem(itemId);
                if (def is null) continue;

                var card = new PanelContainer();
                card.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 10, 10));
                _contentBox.AddChild(card);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                card.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 56, def.IsMemorial));

                var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                infoCol.AddThemeConstantOverride("separation", 3);
                row.AddChild(infoCol);

                var titleLbl = ShopTheme.MakeTitleLabel($"{def.Name}  ×{qty}  [{ShopView.CategoryLabel(def.Category)}]", 18, ShopTheme.WoodDark);
                titleLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                infoCol.AddChild(titleLbl);

                var descLbl = new Label
                {
                    Text = def.Description,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                descLbl.AddThemeFontSizeOverride("font_size", 14);
                descLbl.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
                infoCol.AddChild(descLbl);

                var priceCol = new VBoxContainer
                {
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    CustomMinimumSize = new Vector2(115, 0)
                };
                priceCol.AddThemeConstantOverride("separation", 2);
                row.AddChild(priceCol);

                var buyLbl = new Label
                {
                    Text = $"收购 ¥{def.BuyPrice}",
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                buyLbl.AddThemeFontSizeOverride("font_size", 15);
                buyLbl.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
                priceCol.AddChild(buyLbl);

                var sellLbl = new Label
                {
                    Text = $"售价 ¥{def.SellPrice}",
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                sellLbl.AddThemeFontSizeOverride("font_size", 16);
                sellLbl.AddThemeColorOverride("font_color", ShopTheme.Terracotta);
                priceCol.AddChild(sellLbl);
            }
        }

        _contentBox.AddChild(new HSeparator());
        _contentBox.AddChild(ShopTheme.MakeTitleLabel("店墙留念物 (非卖品)", 20, ShopTheme.Terracotta));

        if (st.MemorialIds.Count == 0)
        {
            _contentBox.AddChild(new Label { Text = "尚无街坊赠予的留念物件。" });
        }
        else
        {
            foreach (var mid in st.MemorialIds)
            {
                var def = _session.Data.GetItem(mid);
                if (def is null) continue;

                var card = new PanelContainer();
                card.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.GoldAccent, 2, 10, 10));
                _contentBox.AddChild(card);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                card.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(def.Id, def.Name, 60, isMemorial: true));

                var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                infoCol.AddThemeConstantOverride("separation", 4);
                row.AddChild(infoCol);

                infoCol.AddChild(ShopTheme.MakeTitleLabel($"★ {def.Name}", 19, ShopTheme.WoodDark));
                var descLbl = new Label
                {
                    Text = def.Description,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                descLbl.AddThemeFontSizeOverride("font_size", 15);
                descLbl.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
                infoCol.AddChild(descLbl);
            }
        }
    }

    private void RenderCommissions()
    {
        var st = _session.State;
        var active = st.ActiveCommissions.Where(c => !c.Claimed).ToList();

        _contentBox.AddChild(ShopTheme.MakeTitleLabel("进行中的委托", 20, ShopTheme.SageGreen));
        if (active.Count == 0)
        {
            _contentBox.AddChild(new Label { Text = "当前没有等待交货的委托。" });
        }
        else
        {
            foreach (var c in active)
            {
                var recipe = _session.Data.GetCommission(c.RecipeId);
                var remain = Math.Max(0, c.DueDay - st.Day);
                var outId = recipe?.OutputItemId ?? string.Empty;
                var outItem = string.IsNullOrEmpty(outId) ? null : _session.Data.GetItem(outId);

                var activeCard = new PanelContainer();
                activeCard.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.SageGreen, 1, 8, 10));
                _contentBox.AddChild(activeCard);

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                activeCard.AddChild(row);

                if (outItem is not null)
                {
                    row.AddChild(ShopTheme.MakeItemIconWidget(outItem.Id, outItem.Name, 44));
                }

                var lbl = new Label
                {
                    Text = $"{recipe?.Title ?? c.RecipeId} — 第 {c.DueDay} 天送达 (还需 {remain} 天)",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.AddChild(lbl);
            }
        }

        _contentBox.AddChild(new HSeparator());
        _contentBox.AddChild(ShopTheme.MakeTitleLabel("可派发的对外委托", 20, ShopTheme.WoodDark));

        foreach (var recipe in _session.Commissions.GetAvailableRecipes(st, _session.Data))
        {
            var check = _session.Commissions.CanStartCommission(st, _session.Data, recipe.Id);
            var outItem = _session.Data.GetItem(recipe.OutputItemId);

            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 10, 14));
            _contentBox.AddChild(card);

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", 8);
            card.AddChild(v);

            v.AddChild(ShopTheme.MakeTitleLabel($"{recipe.Title} · {recipe.CraftsmanName} (工期 {recipe.LeadDays} 天)", 19, ShopTheme.WoodDark));

            // Illustrated recipe formula row (inputs + fee -> output)
            var formulaRow = new HFlowContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            formulaRow.AddThemeConstantOverride("h_separation", 8);
            formulaRow.AddThemeConstantOverride("v_separation", 6);
            v.AddChild(formulaRow);

            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                if (i > 0)
                {
                    formulaRow.AddChild(MakeFormulaSymbol("+"));
                }

                var inp = recipe.Inputs[i];
                var inItem = _session.Data.GetItem(inp.ItemId);
                var inName = inItem?.Name ?? inp.ItemId;
                var own = _session.Economy.GetItemCount(st, inp.ItemId);
                var enough = own >= inp.Quantity;

                formulaRow.AddChild(MakeIngredientChip(
                    inp.ItemId,
                    inName,
                    $"{inName} ({own}/{inp.Quantity})",
                    enough ? ShopTheme.SageGreen : ShopTheme.Terracotta,
                    40));
            }

            if (recipe.Fee > 0)
            {
                formulaRow.AddChild(MakeFormulaSymbol("+"));
                var feeChip = new PanelContainer();
                feeChip.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.WoodLight, 1, 8, 8));
                var feeLbl = new Label
                {
                    Text = $"工费 ¥{recipe.Fee}",
                    VerticalAlignment = VerticalAlignment.Center
                };
                feeLbl.AddThemeFontSizeOverride("font_size", 15);
                feeLbl.AddThemeColorOverride("font_color", st.Cash >= recipe.Fee ? ShopTheme.WoodDark : ShopTheme.Terracotta);
                feeChip.AddChild(feeLbl);
                formulaRow.AddChild(feeChip);
            }

            formulaRow.AddChild(MakeFormulaSymbol("→"));

            var outName = outItem?.Name ?? recipe.OutputItemId;
            formulaRow.AddChild(MakeIngredientChip(
                recipe.OutputItemId,
                outName,
                $"{outName} (售 ¥{outItem?.SellPrice ?? 0})",
                ShopTheme.WoodDark,
                44));

            var desc = new Label
            {
                Text = recipe.Description,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            desc.AddThemeFontSizeOverride("font_size", 15);
            desc.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
            v.AddChild(desc);

            var btn = new Button
            {
                Text = check.Success ? $"派发委托 (-¥{recipe.Fee})" : check.Message,
                Disabled = !check.Success,
                CustomMinimumSize = new Vector2(220, 42)
            };
            if (check.Success)
            {
                ShopTheme.StylePrimaryButton(btn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
            }
            var id = recipe.Id;
            btn.Pressed += () =>
            {
                _session.StartCommission(id);
                Refresh();
            };
            v.AddChild(btn);
        }
    }

    private static Label MakeFormulaSymbol(string symbol)
    {
        var lbl = ShopTheme.MakeTitleLabel(symbol, 20, ShopTheme.WoodMid);
        lbl.VerticalAlignment = VerticalAlignment.Center;
        return lbl;
    }

    private static PanelContainer MakeIngredientChip(
        string itemId,
        string fallbackName,
        string caption,
        Color textColor,
        int iconSize)
    {
        var chip = new PanelContainer();
        chip.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgPaper, ShopTheme.WoodLight, 1, 8, 6));

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 6);
        chip.AddChild(hbox);

        hbox.AddChild(ShopTheme.MakeItemIconWidget(itemId, fallbackName, iconSize));

        var lbl = new Label
        {
            Text = caption,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.AddThemeFontSizeOverride("font_size", 15);
        lbl.AddThemeColorOverride("font_color", textColor);
        hbox.AddChild(lbl);

        return chip;
    }

    private void RenderPaperAndMail()
    {
        var st = _session.State;
        var paper = _session.PressAndMail.GetTodayPaper(st, _session.Data);
        var alreadyRead = st.Story.ReadPaperDays.Contains(st.Day);

        var paperPanel = new PanelContainer();
        paperPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodMid, 2, 8, 14));
        _contentBox.AddChild(paperPanel);

        var pv = new VBoxContainer();
        pv.AddThemeConstantOverride("separation", 8);
        paperPanel.AddChild(pv);

        pv.AddChild(ShopTheme.MakeTitleLabel(paper.SubHeadline, 15, ShopTheme.InkMuted));
        pv.AddChild(ShopTheme.MakeTitleLabel(paper.Headline, 22, ShopTheme.WoodDark));
        pv.AddChild(new Label
        {
            Text = paper.Body,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        });

        var readPaperBtn = new Button
        {
            Text = alreadyRead ? "已记住今日报纸话题" : "细读报纸 (解锁今日街坊闲聊话题)",
            Disabled = alreadyRead,
            CustomMinimumSize = new Vector2(260, 40)
        };
        if (!alreadyRead)
        {
            ShopTheme.StylePrimaryButton(readPaperBtn, ShopTheme.SageGreen, ShopTheme.SageGreenHover);
        }
        readPaperBtn.Pressed += () =>
        {
            _session.ReadTodayPaper();
            Refresh();
        };
        pv.AddChild(readPaperBtn);

        _contentBox.AddChild(new HSeparator());
        _contentBox.AddChild(ShopTheme.MakeTitleLabel("信箱来信", 20, ShopTheme.WoodDark));

        foreach (var mail in _session.PressAndMail.GetAvailableMails(st, _session.Data))
        {
            var isRead = st.Story.ReadMailIds.Contains(mail.Id);
            var hasUnclaimed = !string.IsNullOrWhiteSpace(mail.AttachedItemId) &&
                               !st.Story.ClaimedMailAttachments.Contains(mail.Id);

            var mailPanel = new PanelContainer();
            mailPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 8, 12));
            _contentBox.AddChild(mailPanel);

            var mv = new VBoxContainer();
            mv.AddThemeConstantOverride("separation", 8);
            mailPanel.AddChild(mv);

            var titleLbl = ShopTheme.MakeTitleLabel($"第 {mail.Day} 天 · 来自 {mail.Sender}：{mail.Title}", 18, ShopTheme.WoodDark);
            titleLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            mv.AddChild(titleLbl);

            mv.AddChild(new Label
            {
                Text = mail.Body,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            });

            if (!string.IsNullOrWhiteSpace(mail.AttachedItemId))
            {
                var attachedDef = _session.Data.GetItem(mail.AttachedItemId);
                var attachedName = attachedDef?.Name ?? mail.AttachedItemId;
                var statusText = hasUnclaimed
                    ? $"随信附带：{attachedName}（待领取）"
                    : $"随信附带：{attachedName}（已收入货架）";
                mv.AddChild(MakeIngredientChip(
                    mail.AttachedItemId,
                    attachedName,
                    statusText,
                    hasUnclaimed ? ShopTheme.Terracotta : ShopTheme.SageGreen,
                    36));
            }

            var mailBtn = new Button
            {
                Text = hasUnclaimed ? "已阅并收下随信物品" : (isRead ? "已阅" : "标记已读"),
                Disabled = isRead && !hasUnclaimed,
                CustomMinimumSize = new Vector2(200, 38)
            };
            if (hasUnclaimed)
            {
                ShopTheme.StylePrimaryButton(mailBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
            }
            var mid = mail.Id;
            mailBtn.Pressed += () =>
            {
                _session.ReadMail(mid);
                Refresh();
            };
            mv.AddChild(mailBtn);
        }
    }

    private void RenderSettlement()
    {
        var ledger = _session.State.TodayLedger;
        var st = _session.State;

        var lines = new Label
        {
            Text = $"接待顾客：{ledger.CustomersServed} 位 (成交 {ledger.TradesCompleted} 笔)\n" +
                   $"期初现金：¥{ledger.StartingCash}\n" +
                   $"售出收入：+¥{ledger.SalesIncome}\n" +
                   $"收购支出：-¥{ledger.PurchaseExpense}\n" +
                   $"委托费用：-¥{ledger.CommissionExpense}\n" +
                   $"其他往来：{(ledger.OtherDelta >= 0 ? "+" : "")}¥{ledger.OtherDelta}\n" +
                   $"每日水电：-¥{ledger.UtilityCost}\n" +
                   $"——————————————\n" +
                   $"今日结余：¥{ledger.EndingCash}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        lines.AddThemeFontSizeOverride("font_size", 19);
        _contentBox.AddChild(lines);

        var reflectPanel = new PanelContainer();
        reflectPanel.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.WoodLight, 1, 8, 14));
        _contentBox.AddChild(reflectPanel);

        var reflect = new Label
        {
            Text = "阿林的打烊随笔：\n" + _session.GetSonEveningReflection(),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        reflect.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
        reflectPanel.AddChild(reflect);

        bool bankrupt = st.Cash < _session.Data.Config.BankruptcyThreshold;
        bool lastDay = st.Day >= _session.Data.Config.TotalDays && !bankrupt;

        var nextText = bankrupt
            ? "资金链断裂……查看结局"
            : lastDay
                ? "满二十日，迎来父亲归来"
                : $"合上账本，进入第 {st.Day + 1} 天";

        var proceedBtn = new Button
        {
            Text = nextText,
            CustomMinimumSize = new Vector2(280, 48)
        };
        ShopTheme.StylePrimaryButton(proceedBtn, bankrupt ? ShopTheme.Terracotta : ShopTheme.SageGreen, ShopTheme.TerracottaHover);
        proceedBtn.Pressed += () =>
        {
            _mode = OverlayMode.None;
            Visible = false;
            _session.ProceedFromSettlement();
        };
        _contentBox.AddChild(proceedBtn);
    }
}
