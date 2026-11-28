using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Morning counter
    private MorningCounterView _morningDesk = null!;
    private ShopIcons.IconActionButton? _morningSaveBtn;
    private HBoxContainer _morningArrivalsRow = null!;
    private Label _morningArrivals = null!;

    // Single-Surface Counter Appraisal, 1-Slot Counter & Trash Bin
    private PanelContainer _tradeTray = null!;
    private VBoxContainer _tradeContent = null!;
    private CounterSlotControl _counterSlot = null!;
    private TrashBinControl _trashBin = null!;
    private HBoxContainer _tradeActions = null!;
    private string _lastTradeVisitId = string.Empty;
    private bool _tradeDetailExpanded;

    // Trade stamp & flying cash delta FX
    private Control? _stampFx;
    private Tween? _stampTween;
    private Label? _flyLabel;
    private Tween? _flyTween;

    private void BuildMorningDesk()
    {
        _morningDesk = new MorningCounterView
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -315,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _morningDesk.NewspaperRequested += () => OpenNewspaperRequested?.Invoke();
        _morningDesk.LettersRequested += () => OpenLettersRequested?.Invoke();
        _uiRoot.AddChild(_morningDesk);

        var actions = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -292,
            OffsetRight = -24,
            OffsetTop = -66,
            OffsetBottom = -24,
            Alignment = BoxContainer.AlignmentMode.End
        };
        actions.AddThemeConstantOverride("separation", 10);
        _morningDesk.AddChild(actions);

        _morningSaveBtn = ShopIcons.CreateActionButton(
            ShopIconKind.SaveDisk,
            "存档",
            "MorningSaveButton",
            stamp: false,
            hasNotice: false,
            padH: 14,
            padV: 6,
            fontSize: 16,
            minWidth: 88,
            minHeight: 42,
            iconSize: 16f);
        _morningSaveBtn.Pressed += () =>
        {
            DisableAutoSkip();
            SaveRequested?.Invoke();
        };
        actions.AddChild(_morningSaveBtn);

        var openShopBtn = ShopIcons.CreateActionButton(
            ShopIconKind.OpenDoor,
            "开门迎客",
            "OpenShopButton",
            stamp: true,
            padH: 18,
            padV: 6,
            fontSize: 16,
            minWidth: 154,
            minHeight: 42,
            iconSize: 16f);
        openShopBtn.Pressed += () => _session.OpenShopForToday();
        actions.AddChild(openShopBtn);

        (_morningArrivalsRow, _, _morningArrivals) = ShopIcons.IconMetricChip(
            ShopIconKind.Pending,
            "",
            fontSize: 16,
            iconColor: ShopTheme.StageInkBrass,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 18f,
            tooltip: "今晨到货",
            heading: true);
        _morningArrivalsRow.AnchorTop = 1f;
        _morningArrivalsRow.AnchorBottom = 1f;
        _morningArrivalsRow.OffsetLeft = 24;
        _morningArrivalsRow.OffsetTop = -52;
        _morningArrivalsRow.OffsetBottom = -24;
        _morningArrivalsRow.Visible = false;
        _morningDesk.AddChild(_morningArrivalsRow);
    }

    private void RefreshMorningDesk(GameState st)
    {
        var arrivals = st.TodayLedger.CompletedCommissionOutputs;
        _morningArrivalsRow.Visible = arrivals.Count > 0;
        _morningArrivals.Text = "到货 · " + string.Join("、", arrivals);

        var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
        bool unreadPaper = !st.Story.ReadPaperDays.Contains(st.Day);
        int unreadMails = mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                           (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));
        _morningDesk.Refresh(unreadPaper, mails.Count, unreadMails);
    }

    private void BuildCounterTradeTray()
    {
        _tradeTray = new PanelContainer
        {
            Name = "ShopTradeTray",
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -508,
            OffsetRight = -24,
            OffsetTop = 52,
            CustomMinimumSize = new Vector2(484, 0),
            Visible = false
        };
        _tradeTray.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperBg, ShopTheme.StageRuleStrong, 18, 14, 14, 18, 1, ShopTheme.RadiusPanel, withShadow: true));
        _uiRoot.AddChild(_tradeTray);

        var trayCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        trayCol.AddThemeConstantOverride("separation", 10);
        _tradeTray.AddChild(trayCol);

        _tradeContent = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tradeContent.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(_tradeContent);

        trayCol.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        // Persistent 1-item Counter Slot + Trash Bin row
        var counterRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        counterRow.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(counterRow);

        _counterSlot = new CounterSlotControl
        {
            Name = "ShopCounterSlot",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 124)
        };
        _counterSlot.CounterHovered += OnCounterItemHovered;
        counterRow.AddChild(_counterSlot);

        _trashBin = new TrashBinControl
        {
            Name = "ShopTrashBin",
            CustomMinimumSize = new Vector2(52, 62)
        };
        counterRow.AddChild(_trashBin);

        trayCol.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRule, 1));

        _tradeActions = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tradeActions.AddThemeConstantOverride("separation", 10);
        trayCol.AddChild(_tradeActions);
    }

    private void RenderTradeCustomerPresentation(CustomerVisit visit)
    {
        var glyph = string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1];
        UpdateCharacterSprite(
            visit.PortraitKey,
            "neutral",
            visit.PortraitKey,
            glyph,
            isProtagonistSpeaking: false,
            animToken: $"trade|{visit.VisitId}");

        SetAvgBoxContent(
            speaker: visit.DisplayName,
            role: visit.RoleTitle,
            isProtagonist: false,
            text: ShopTheme.QuoteSpeech(visit.Greeting),
            signature: $"trade_greet|{visit.VisitId}",
            allowsClickAdvance: false,
            ctcSymbol: "");
    }

    private void RenderTradeTray(CustomerVisit visit)
    {
        if (!string.Equals(_lastTradeVisitId, visit.VisitId, StringComparison.Ordinal))
        {
            _lastTradeVisitId = visit.VisitId;
            _tradeDetailExpanded = false;
        }

        ClearContainer(_tradeContent);
        ClearContainer(_tradeActions);

        var st = _session.State;

        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is not null)
        {
            var item = _session.Data.GetItem(visit.OfferItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(st, item.Id);
                bool counterOccupied = st.CounterItem is not null;
                bool canAfford = st.Cash >= item.BuyPrice;
                bool canBuy = canAfford && (!counterOccupied || CanStoreCounterInWarehouse());

                _warehouseGrid.SetRequestedHighlight(null);
                _counterSlot.Refresh(CounterMatchStatus.NotSellingVisit, isBuyingVisit: true);

                var detailToggle = AddTradeSlipHeader(_tradeContent, ShopIconKind.ArrowIn, "顾客出售", hasDetailToggle: true);
                AddCompactTradeItemRow(
                    _tradeContent,
                    item,
                    pricePrefix: "收购",
                    primaryPrice: $"¥{item.BuyPrice}",
                    primaryColor: canAfford ? ShopTheme.Ink : ShopTheme.DangerInk);
                var drawer = BuildTradeDetailDrawer(item, stock);
                _tradeContent.AddChild(drawer);
                WireTradeDetailToggle(detailToggle, drawer);

                var buyBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.ArrowIn,
                    counterOccupied
                        ? "收进仓库"
                        : !canAfford
                            ? "现金不足"
                            : $"收下 -¥{item.BuyPrice}",
                    "TradePrimaryButton",
                    stamp: true,
                    padH: 16,
                    padV: 8,
                    fontSize: 15,
                    minHeight: 42,
                    iconSize: 16f);
                buyBtn.Disabled = !canBuy;
                buyBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                buyBtn.Pressed += OnBuyFromCustomerPressed;
                _tradeActions.AddChild(buyBtn);

                var declineBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.Close,
                    "婉拒",
                    "TradeDeclineButton",
                    paper: true,
                    padH: 14,
                    padV: 8,
                    fontSize: 15,
                    minWidth: 108,
                    minHeight: 42,
                    iconSize: 14f);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                _tradeActions.AddChild(declineBtn);
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is not null)
        {
            var item = _session.Data.GetItem(visit.RequestItemId);
            if (item is not null)
            {
                int stock = _session.Economy.GetItemCount(st, item.Id);
                var match = _session.CheckCounterForCurrentVisit();

                _warehouseGrid.SetRequestedHighlight(item.Id);
                _counterSlot.Refresh(match, isBuyingVisit: false);

                var detailToggle = AddTradeSlipHeader(_tradeContent, ShopIconKind.ArrowOut, "顾客求购", hasDetailToggle: true);
                AddCompactTradeItemRow(
                    _tradeContent,
                    item,
                    pricePrefix: "售价",
                    primaryPrice: $"¥{item.SellPrice}",
                    primaryColor: ShopTheme.PineInk);
                var drawer = BuildTradeDetailDrawer(item, stock);
                _tradeContent.AddChild(drawer);
                WireTradeDetailToggle(detailToggle, drawer);

                bool noStock = stock <= 0 && match == CounterMatchStatus.Empty;
                var sellBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.ArrowOut,
                    match == CounterMatchStatus.Matched ? $"出售 +¥{item.SellPrice}" : "出售",
                    "TradePrimaryButton",
                    stamp: match != CounterMatchStatus.Mismatched,
                    paper: match == CounterMatchStatus.Mismatched,
                    padH: 16,
                    padV: 8,
                    fontSize: 15,
                    minHeight: 42,
                    iconSize: 16f);
                sellBtn.Disabled = match == CounterMatchStatus.Empty;
                sellBtn.Visible = !noStock;
                sellBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                sellBtn.Pressed += OnSellCounterPressed;
                _tradeActions.AddChild(sellBtn);

                var declineBtn = ShopIcons.CreateActionButton(
                    ShopIconKind.Close,
                    "告知缺货",
                    "TradeDeclineButton",
                    paper: true,
                    padH: 14,
                    padV: 8,
                    fontSize: 15,
                    minWidth: 118,
                    minHeight: 42,
                    iconSize: 14f);
                declineBtn.Pressed += () => _session.DeclineCurrentTrade();
                _tradeActions.AddChild(declineBtn);
            }
        }
    }

    private bool CanStoreCounterInWarehouse()
    {
        var counter = _session.State.CounterItem;
        if (counter is null) return true;
        if (_session.Economy.IsMemorialStorageItem(_session.Data.GetItem(counter.ItemId))) return false;
        return _session.Economy.TryFindFreeSlot(_session.State, counter.Width, counter.Height, out _, out _);
    }

    private void OnBuyFromCustomerPressed()
    {
        if (_session.State.CounterItem is not null)
        {
            var stored = _session.TryStoreCounterItemInWarehouse();
            if (!stored.Success)
            {
                _counterSlot.PlayRejectShake("仓库已满");
                return;
            }
        }

        int before = _session.State.Cash;
        var res = _session.BuyFromCurrentCustomer();
        if (!res.Success && res.ErrorCode == ActionErrorCode.CounterOccupied)
        {
            _counterSlot.PlayRejectShake("柜台已满");
            return;
        }
        if (res.Success) PlayTradeFx("已收", _session.State.Cash - before);
    }

    private void OnSellCounterPressed()
    {
        int before = _session.State.Cash;
        var res = _session.SellCounterItem();
        if (!res.Success)
        {
            var tag = res.ErrorCode switch
            {
                ActionErrorCode.CounterItemMismatch => "物品不符",
                ActionErrorCode.CounterEmpty => "柜台为空",
                _ => null
            };
            _counterSlot.PlayRejectShake(tag);
            return;
        }
        PlayTradeFx("售出", _session.State.Cash - before);
    }

    private void ClearTradeFx()
    {
        _stampTween?.Kill();
        _stampTween = null;
        if (_stampFx is not null && IsInstanceValid(_stampFx))
        {
            _stampFx.GetParent()?.RemoveChild(_stampFx);
            _stampFx.QueueFree();
        }
        _stampFx = null;

        _flyTween?.Kill();
        _flyTween = null;
        if (_flyLabel is not null && IsInstanceValid(_flyLabel))
        {
            _flyLabel.GetParent()?.RemoveChild(_flyLabel);
            _flyLabel.QueueFree();
        }
        _flyLabel = null;
    }

    /// <summary>
    /// The transaction beat: a cinnabar seal slams onto the trade slip, the delta flies to the cash readout,
    /// and the cash figure rolls instead of snapping. This is the only "juice" in the core loop, so it carries
    /// both the ledger fantasy and the number feedback.
    /// </summary>
    private void PlayTradeFx(string stampText, int delta)
    {
        Sfx.Play("stamp");
        Sfx.Play("coin", -4f);

        ClearTradeFx();
        if (_activeOverlay != OverlayMode.None || _session.State.Phase != GamePhase.CustomerServe)
        {
            if (delta != 0) RollCash(_session.State.Cash - delta, _session.State.Cash);
            return;
        }

        var tray = _tradeTray.Visible ? _tradeTray.GetGlobalRect() : new Rect2(776f, 52f, 484f, 200f);
        var center = tray.GetCenter() + new Vector2(0f, 34f);
        var holder = new Control
        {
            Name = "TradeStampFx",
            Size = new Vector2(196f, 76f),
            Position = center - new Vector2(98f, 38f),
            PivotOffset = new Vector2(98f, 38f),
            Rotation = -0.12f,
            Scale = Vector2.One * 1.75f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 0
        };
        _uiRoot.AddChild(holder);
        int trayIdx = _tradeTray.GetIndex();
        if (trayIdx >= 0)
        {
            _uiRoot.MoveChild(holder, Math.Min(trayIdx + 1, _uiRoot.GetChildCount() - 1));
        }
        _stampFx = holder;

        var seal = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        seal.AddThemeStyleboxOverride("panel", ShopTheme.MakeBox(new Color(0f, 0f, 0f, 0f), ShopTheme.StampRed, ShopTheme.RadiusSmall, 14, 4, 3));
        holder.AddChild(seal);
        var sealText = ShopTheme.MakeHeading(stampText, 30, ShopTheme.StampRed);
        sealText.HorizontalAlignment = HorizontalAlignment.Center;
        sealText.MouseFilter = MouseFilterEnum.Ignore;
        seal.AddChild(sealText);

        var stampTween = CreateTween();
        _stampTween = stampTween;
        stampTween.TweenProperty(holder, "scale", Vector2.One, 0.13f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        stampTween.Parallel().TweenProperty(holder, "modulate:a", 1f, 0.09f);
        stampTween.TweenInterval(0.5f);
        stampTween.TweenProperty(holder, "modulate:a", 0f, 0.3f);
        stampTween.TweenCallback(Callable.From(() =>
        {
            if (ReferenceEquals(_stampFx, holder)) _stampFx = null;
            if (ReferenceEquals(_stampTween, stampTween)) _stampTween = null;
            if (IsInstanceValid(holder)) holder.QueueFree();
        }));

        if (delta != 0)
        {
            var fly = ShopTheme.MakeHeading(
                ShopTheme.FormatSignedMoney(delta),
                20,
                delta > 0 ? ShopTheme.PineInk : ShopTheme.DangerInk);
            fly.Name = "TradeDeltaFly";
            // The delta leaves from the bottom-right of the slip, clear of the seal.
            fly.Position = tray.Position + new Vector2(tray.Size.X - 120f, tray.Size.Y - 56f);
            fly.ZIndex = 0;
            fly.MouseFilter = MouseFilterEnum.Ignore;
            _uiRoot.AddChild(fly);
            int stampIdx = holder.GetIndex();
            if (stampIdx >= 0)
            {
                _uiRoot.MoveChild(fly, Math.Min(stampIdx + 1, _uiRoot.GetChildCount() - 1));
            }
            _flyLabel = fly;

            var cashCenter = _cashLabel.GetGlobalRect().GetCenter() + new Vector2(0f, 8f);
            var flyTween = CreateTween();
            _flyTween = flyTween;
            flyTween.TweenProperty(fly, "position", cashCenter, 0.55f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            flyTween.Parallel().TweenProperty(fly, "modulate:a", 0f, 0.55f).SetDelay(0.18f);
            flyTween.TweenCallback(Callable.From(() =>
            {
                if (ReferenceEquals(_flyLabel, fly)) _flyLabel = null;
                if (ReferenceEquals(_flyTween, flyTween)) _flyTween = null;
                if (IsInstanceValid(fly)) fly.QueueFree();
            }));

            RollCash(_session.State.Cash - delta, _session.State.Cash);
        }
    }

    private ShopIcons.IconActionButton? AddTradeSlipHeader(
        VBoxContainer parent,
        ShopIconKind headerIcon,
        string slipTitle,
        bool hasDetailToggle)
    {
        var top = new HBoxContainer();
        top.AddChild(ShopIcons.IconMetricChip(
            headerIcon,
            slipTitle,
            fontSize: 16,
            iconColor: ShopTheme.Ink,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true).Row);
        top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        ShopIcons.IconActionButton? toggleBtn = null;
        if (hasDetailToggle)
        {
            toggleBtn = ShopIcons.CreateActionButton(
                _tradeDetailExpanded ? ShopIconKind.ChevronUp : ShopIconKind.Info,
                "明细",
                "TradeDetailToggle",
                paper: true,
                padH: 10,
                padV: 4,
                fontSize: 13,
                minWidth: 68,
                minHeight: 32,
                iconSize: 13f,
                tooltip: _tradeDetailExpanded ? "收起明细" : "展开明细");
            top.AddChild(toggleBtn);
        }

        parent.AddChild(top);
        parent.AddChild(ShopTheme.MakeRule(ShopTheme.PaperRuleStrong, 1));
        return toggleBtn;
    }

    private static void AddCompactTradeItemRow(
        VBoxContainer parent,
        ItemDef item,
        string pricePrefix,
        string primaryPrice,
        Color primaryColor)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        parent.AddChild(row);

        var icon = ShopTheme.MakeItemIconWidget(item.Id, item.Name, 74, item.IsMemorial);
        icon.TooltipText = item.Description;
        row.AddChild(icon);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        info.AddThemeConstantOverride("separation", 4);
        row.AddChild(info);

        info.AddChild(ShopTheme.MakeHeading(item.Name, 20, ShopTheme.Ink));

        var priceRow = new HBoxContainer();
        priceRow.AddThemeConstantOverride("separation", 8);
        var prefixLbl = ShopTheme.MakeLabel(pricePrefix, 14, ShopTheme.InkSecondary);
        prefixLbl.VerticalAlignment = VerticalAlignment.Bottom;
        priceRow.AddChild(prefixLbl);
        priceRow.AddChild(ShopTheme.MakeHeading(primaryPrice, 24, primaryColor));
        info.AddChild(priceRow);
    }

    private PanelContainer BuildTradeDetailDrawer(ItemDef item, int stock)
    {
        int margin = item.SellPrice - item.BuyPrice;
        var drawer = new PanelContainer
        {
            Name = "TradeDetailDrawer",
            Visible = _tradeDetailExpanded,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        drawer.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.PaperSubtle, ShopTheme.PaperRule, 12, 8, 8, 12, 1, ShopTheme.RadiusSmall));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        drawer.AddChild(col);

        var priceRow = new HBoxContainer();
        priceRow.AddThemeConstantOverride("separation", 12);
        col.AddChild(priceRow);
        priceRow.AddChild(ShopTheme.MakeLabel($"进价 ¥{item.BuyPrice}", ShopTheme.TextXs, ShopTheme.InkSecondary));
        priceRow.AddChild(ShopTheme.MakeLabel($"售价 ¥{item.SellPrice}", ShopTheme.TextXs, ShopTheme.InkSecondary));
        priceRow.AddChild(ShopTheme.MakeLabel(
            $"单件利润 {ShopTheme.FormatSignedMoney(margin)}",
            ShopTheme.TextXs,
            margin > 0 ? ShopTheme.PineInk : (margin < 0 ? ShopTheme.DangerInk : ShopTheme.InkSecondary)));

        col.AddChild(ShopTheme.MakeLabel(
            $"当前库存 {stock} 件 · {CategoryLabel(item.Category)} · {item.GridWidth}×{item.GridHeight}",
            ShopTheme.TextXs,
            ShopTheme.InkSecondary));

        if (!string.IsNullOrWhiteSpace(item.Description))
        {
            var desc = ShopTheme.MakeLabel(item.Description, ShopTheme.TextXs, ShopTheme.InkSecondary);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            desc.AddThemeConstantOverride("line_spacing", 3);
            col.AddChild(desc);
        }

        return drawer;
    }

    private void WireTradeDetailToggle(ShopIcons.IconActionButton? toggleBtn, PanelContainer drawer)
    {
        if (toggleBtn is null) return;
        toggleBtn.Pressed += () =>
        {
            _tradeDetailExpanded = !_tradeDetailExpanded;
            drawer.Visible = _tradeDetailExpanded;
            toggleBtn.IconKind = _tradeDetailExpanded ? ShopIconKind.ChevronUp : ShopIconKind.Info;
            toggleBtn.TooltipText = _tradeDetailExpanded ? "收起明细" : "展开明细";
            _tradeTray.ResetSize();
        };
    }
}
