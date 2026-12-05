using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Morning arrivals & overnight theft notice + bottom-left wooden counter (centered 3x3 grid + side props)
    private Control _morningDesk = null!;
    private PanelContainer _morningStolenNotice = null!;
    private Label _morningStolenLabel = null!;
    private Label _morningArrivals = null!;
    private StorageBoard _counterBoard = null!;
    private Button _tradeButton = null!;
    private Button _declineButton = null!;
    private bool _declineConfirmArmed;
    private float _declineConfirmTimer;

    private StoryTradeBinding? ResolveActiveStoryTrade() =>
        IsStoryDialogueActive()
            ? NarrativeRunner.TryResolveStoryTrade(_session.ActiveDialogue, _session.State.CurrentVisit?.VisitId)
            : null;

    private void ResetDeclineConfirmation()
    {
        bool wasArmed = _declineConfirmArmed;
        _declineConfirmArmed = false;
        _declineConfirmTimer = 0f;
        if (wasArmed && _declineButton is not null && IsInstanceValid(_declineButton))
        {
            RefreshCounterButtons();
        }
    }

    private void ProcessTradeConfirmations(float dt)
    {
        if (!_declineConfirmArmed) return;
        _declineConfirmTimer -= dt;
        if (_declineConfirmTimer <= 0f)
        {
            ResetDeclineConfirmation();
        }
    }

    private void BuildMorningDesk()
    {
        _morningDesk = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 0.67f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -469,
            OffsetBottom = -196,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _uiRoot.AddChild(_morningDesk);

        var stack = new VBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 24,
            OffsetRight = -24,
            OffsetTop = -126,
            OffsetBottom = -16,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        stack.AddThemeConstantOverride("separation", 8);
        _morningDesk.AddChild(stack);

        _morningStolenNotice = new PanelContainer
        {
            Name = "MorningStolenNotice",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        var stolenStyle = ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 6, 6, 12, 1, ShopTheme.RadiusSmall);
        stolenStyle.BorderWidthLeft = 3;
        stolenStyle.BorderColor = new Color("D86452");
        _morningStolenNotice.AddThemeStyleboxOverride("panel", stolenStyle);
        stack.AddChild(_morningStolenNotice);

        _morningStolenLabel = ShopTheme.MakeHeading("", 14, new Color("F6CFC7"));
        _morningStolenLabel.Name = "MorningStolenLabel";
        _morningStolenLabel.MouseFilter = MouseFilterEnum.Ignore;
        _morningStolenNotice.AddChild(_morningStolenLabel);

        _morningArrivals = ShopTheme.MakeHeading("", 14, ShopTheme.StageInk);
        _morningArrivals.MouseFilter = MouseFilterEnum.Ignore;
        _morningArrivals.AddThemeColorOverride("font_shadow_color", ShopTheme.StageBg);
        _morningArrivals.AddThemeConstantOverride("shadow_offset_y", 1);
        stack.AddChild(_morningArrivals);
    }

    private void RefreshMorningDesk(GameState st)
    {
        var stolen = st.TodayLedger.StolenCounterItems;
        _morningStolenNotice.Visible = stolen.Count > 0;
        if (stolen.Count > 0)
        {
            var summary = GameSession.FormatItemNameSummary(stolen, wrapQuotes: true);
            var text = $"昨夜未收柜台，{summary}被狗偷走了";
            _morningStolenLabel.Text = text;
            if (text.Length > 34)
            {
                _morningStolenLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _morningStolenLabel.CustomMinimumSize = new Vector2(540, 0);
            }
            else
            {
                _morningStolenLabel.AutowrapMode = TextServer.AutowrapMode.Off;
                _morningStolenLabel.CustomMinimumSize = Vector2.Zero;
            }
        }

        var arrivals = st.TodayLedger.CompletedCommissionOutputs;
        _morningArrivals.Visible = arrivals.Count > 0;
        _morningArrivals.Text = "今晨到货  " + string.Join("、", arrivals);
    }

    private void BuildWoodenCounter()
    {
        var counter = new PanelContainer
        {
            Name = "WoodenCounter",
            AnchorTop = 0.73f,
            AnchorBottom = 1,
            AnchorRight = 0.67f,
            MouseFilter = MouseFilterEnum.Stop
        };
        counter.AddThemeStyleboxOverride("panel", WoodSurface.Make(Colors.White, 14, 12));
        counter.GuiInput += @event =>
        {
            if (IsItemDetailOpen && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                DismissItemDetail(playSfx: true);
                counter.AcceptEvent();
            }
        };
        _uiRoot.AddChild(counter);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        counter.AddChild(row);

        var tabletop = new HBoxContainer
        {
            Name = "CounterTabletop",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        tabletop.AddThemeConstantOverride("separation", 10);
        row.AddChild(tabletop);

        tabletop.AddChild(BuildCounterPropsBay("CounterPropsLeft", "counter_props_left"));

        _counterBoard = new StorageBoard
        {
            Name = "CounterStorage",
            Area = "counter",
            Interaction = _storage,
            CellSize = 52,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id
        };
        tabletop.AddChild(_counterBoard);

        tabletop.AddChild(BuildCounterPropsBay("CounterPropsRight", "counter_props_right"));

        var tools = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(160, 0),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd
        };
        row.AddChild(tools);

        _tradeButton = new Button
        {
            Name = "CounterTradeButton",
            Text = "交易",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None
        };
        WoodSurface.StyleButton(_tradeButton);
        _tradeButton.Pressed += () =>
        {
            if (_session.IsAwaitingOpenShop)
            {
                ResetDeclineConfirmation();
                Sfx.Play(SfxId.ShutterOpen);
                _session.OpenShopForToday();
            }
            else if (_session.IsAwaitingCloseShop)
            {
                ResetDeclineConfirmation();
                if (_session.GetCounterItemNames().Count > 0 && ConfirmCounterLeaveRequested is not null)
                {
                    ConfirmCounterLeaveRequested.Invoke("仍要打烊", "打烊后", () =>
                    {
                        if (!_session.IsAwaitingCloseShop) return;
                        Sfx.Play(SfxId.ShutterClose);
                        _session.CloseShopForToday();
                    });
                    return;
                }
                Sfx.Play(SfxId.ShutterClose);
                _session.CloseShopForToday();
            }
            else if (_session.IsAwaitingEndDay)
            {
                ResetDeclineConfirmation();
                if (_session.GetCounterItemNames().Count > 0 && ConfirmCounterLeaveRequested is not null)
                {
                    var confirmLabel = _session.State.Day >= _session.Data.Config.TotalDays ? "仍要继续" : "仍要结束";
                    ConfirmCounterLeaveRequested.Invoke(confirmLabel, "结束一天后", () =>
                    {
                        if (!_session.IsAwaitingEndDay) return;
                        Sfx.Play(SfxId.DayEnd);
                        _session.EndDay();
                    });
                    return;
                }
                Sfx.Play(SfxId.DayEnd);
                _session.EndDay();
            }
            else if (_session.IsInPostTradeDialogue)
            {
                ResetDeclineConfirmation();
                HandleDialogueClickOrAdvance();
            }
            else if (_session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue)
            {
                if (ResolveActiveStoryTrade() is { } storyTrade)
                {
                    ResetDeclineConfirmation();
                    AcceptStoryCounterTrade(storyTrade);
                }
            }
            else if (_session.State.Phase == GamePhase.CustomerServe)
            {
                ResetDeclineConfirmation();
                AcceptCounterTrade();
            }
        };
        tools.AddChild(_tradeButton);

        _declineButton = new Button
        {
            Name = "CounterDeclineButton",
            Text = "拒绝",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None
        };
        WoodSurface.StyleButton(_declineButton);
        _declineButton.Pressed += () =>
        {
            if (ResolveActiveStoryTrade() is { } storyTrade)
            {
                if (!_declineConfirmArmed)
                {
                    _declineConfirmArmed = true;
                    _declineConfirmTimer = 3.0f;
                    Sfx.Play(SfxId.UiArm);
                    RefreshCounterButtons();
                    return;
                }

                ResetDeclineConfirmation();
                Sfx.Play(SfxId.TradeDecline);
                PickDialogueChoice(storyTrade.DeclineChoice);
            }
            else if (_session.State.Phase == GamePhase.CustomerServe &&
                     _session.State.CurrentVisit is { Kind: VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending } ordinaryVisit)
            {
                bool outOfStockBuyer = ordinaryVisit.Kind == VisitKind.TradeBuyFromShop &&
                                       !string.IsNullOrWhiteSpace(ordinaryVisit.RequestItemId) &&
                                       _session.Economy.GetItemCount(_session.State, ordinaryVisit.RequestItemId) <= 0;
                if (!outOfStockBuyer && !_declineConfirmArmed)
                {
                    _declineConfirmArmed = true;
                    _declineConfirmTimer = 3.0f;
                    Sfx.Play(SfxId.UiArm);
                    RefreshCounterButtons();
                    return;
                }

                ResetDeclineConfirmation();
                _session.DeclineCurrentTrade();
            }
        };
        tools.AddChild(_declineButton);
    }

    private static Control BuildCounterPropsBay(string name, string propKey)
    {
        var bay = new MarginContainer
        {
            Name = name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bay.AddThemeConstantOverride("margin_left", 4);
        bay.AddThemeConstantOverride("margin_right", 4);
        bay.AddThemeConstantOverride("margin_top", 2);
        bay.AddThemeConstantOverride("margin_bottom", 2);

        var art = new TextureRect
        {
            Name = name + "Art",
            Texture = AssetCatalog.GetCounterProp(propKey),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = new Color(0.96f, 0.92f, 0.86f, 0.96f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bay.AddChild(art);
        return bay;
    }

    private void RenderTradeStage(CustomerVisit visit)
    {
        UpdateCharacterSprite(
            visit.PortraitKey,
            "neutral",
            visit.PortraitKey,
            string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1],
            isProtagonistSpeaking: false,
            animToken: $"trade|{visit.VisitId}");
        if (visit.IsInPostTradeDialogue && visit.CurrentPostTradeLine is { } farewellLine)
        {
            SetAvgBoxContent(
                speaker: visit.DisplayName,
                isProtagonist: false,
                text: ShopTheme.QuoteSpeech(farewellLine),
                signature: $"trade_farewell|{visit.VisitId}|{visit.PostTradeLineIndex}",
                allowsClickAdvance: true,
                ctcSymbol: visit.HasMorePostTradeLines ? "▼" : "▶");
        }
        else
        {
            SetAvgBoxContent(
                speaker: visit.DisplayName,
                isProtagonist: false,
                text: ShopTheme.QuoteSpeech(visit.Greeting),
                signature: $"trade_greet|{visit.VisitId}",
                allowsClickAdvance: false,
                ctcSymbol: "");
        }
    }

    private void RefreshCounterButtons()
    {
        if (_tradeButton is null || _declineButton is null) return;
        var state = _session.State;
        var visit = state.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours
            ? state.CurrentVisit
            : null;
        var storyTrade = ResolveActiveStoryTrade();

        bool isPendingOrdinaryTrade = state.Phase == GamePhase.CustomerServe &&
                                      visit is { Kind: VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending };
        if (!isPendingOrdinaryTrade && storyTrade is null)
        {
            _declineConfirmArmed = false;
            _declineConfirmTimer = 0f;
        }

        _tradeButton.TooltipText = "";
        _declineButton.TooltipText = "";

        if (_session.IsAwaitingOpenShop)
        {
            _tradeButton.Disabled = false;
            _tradeButton.Text = "开门";
            WoodSurface.StyleButton(_tradeButton, 16, WoodButtonTone.Gate);
            _declineButton.Disabled = true;
            _declineButton.Text = "拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);
            return;
        }

        if (_session.IsAwaitingCloseShop)
        {
            _tradeButton.Disabled = false;
            _tradeButton.Text = "打烊";
            WoodSurface.StyleButton(_tradeButton, 16, WoodButtonTone.Gate);
            _declineButton.Disabled = true;
            _declineButton.Text = "拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);
            return;
        }

        if (_session.IsAwaitingEndDay)
        {
            _tradeButton.Disabled = false;
            _tradeButton.Text = state.Day >= _session.Data.Config.TotalDays ? "迎接归来" : "结束一天";
            WoodSurface.StyleButton(_tradeButton, 16, WoodButtonTone.Gate);
            _declineButton.Disabled = true;
            _declineButton.Text = "拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);
            return;
        }

        if (_session.IsInPostTradeDialogue && visit is not null)
        {
            _tradeButton.Disabled = false;
            _tradeButton.Text = visit.HasMorePostTradeLines ? "继续" : "送客";
            WoodSurface.StyleButton(_tradeButton, 15, WoodButtonTone.Gate);
            _declineButton.Disabled = true;
            _declineButton.Text = "拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);
            return;
        }

        _tradeButton.Disabled = true;
        _declineButton.Disabled = true;
        _tradeButton.Text = "交易";
        WoodSurface.StyleButton(_tradeButton, 14, WoodButtonTone.Standard);
        _declineButton.Text = "拒绝";
        WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);

        if (visit is null) return;

        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is { } offeredId)
        {
            var item = _session.Data.GetItem(offeredId);
            bool canReceive = _storage.Layout.CanReceiveOnCounter(offeredId);
            _tradeButton.Disabled = item is null || state.Cash < item.BuyPrice || !canReceive;
            _declineButton.Disabled = false;
            _tradeButton.TooltipText = item is null
                ? ""
                : !canReceive
                    ? "柜台空间不足"
                    : $"收购 {item.Name} · ¥{item.BuyPrice}";
            if (item is not null)
            {
                _tradeButton.Text = $"交易（-{item.BuyPrice} 元）";
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is { } requestedId)
        {
            var item = _session.Data.GetItem(requestedId);
            _tradeButton.Disabled = _storage.Layout.GetMatchingCounterSale(visit) is null;
            _declineButton.Disabled = false;
            _tradeButton.TooltipText = item is null ? "" : $"售出 {item.Name} · ¥{item.SellPrice}";
            if (item is not null)
            {
                _tradeButton.Text = $"交易（+{item.SellPrice} 元）";
            }
        }
        else if (visit.Kind == VisitKind.StoryDialogue && storyTrade is not null)
        {
            var item = _session.Data.GetItem(storyTrade.ItemId);
            _declineButton.Disabled = false;

            if (storyTrade.Direction == StoryTradeDirection.BuyFromNpc)
            {
                int cost = Math.Abs(storyTrade.CashDelta);
                bool canReceive = _storage.Layout.CanReceiveOnCounter(storyTrade.ItemId);
                _tradeButton.Disabled = item is null ||
                                        !storyTrade.AcceptChoice.IsAvailable ||
                                        !canReceive;
                _tradeButton.TooltipText = item is null
                    ? ""
                    : !canReceive
                        ? "柜台空间不足"
                        : $"收购 {item.Name} · ¥{cost}";
                _tradeButton.Text = $"交易（-{cost} 元）";
            }
            else if (storyTrade.Direction == StoryTradeDirection.SellToNpc)
            {
                _tradeButton.Disabled = item is null ||
                                        !storyTrade.AcceptChoice.IsAvailable ||
                                        _storage.Layout.GetMatchingCounterItems(storyTrade.ItemId, storyTrade.Quantity) is null;
                _tradeButton.TooltipText = item is null
                    ? ""
                    : storyTrade.CashDelta > 0
                        ? (storyTrade.Quantity > 1
                            ? $"售出 {item.Name} ×{storyTrade.Quantity} · ¥{storyTrade.CashDelta}"
                            : $"售出 {item.Name} · ¥{storyTrade.CashDelta}")
                        : (storyTrade.Quantity > 1
                            ? $"递出 {item.Name} ×{storyTrade.Quantity}"
                            : $"递出 {item.Name}");
                _tradeButton.Text = storyTrade.CashDelta > 0
                    ? $"交易（+{storyTrade.CashDelta} 元）"
                    : "递出";
            }
        }

        if (!_declineButton.Disabled && _declineConfirmArmed)
        {
            _declineButton.Text = "确认拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.ConfirmDanger);
        }
    }

    private void AcceptStoryCounterTrade(StoryTradeBinding storyTrade)
    {
        if (!storyTrade.AcceptChoice.IsAvailable)
        {
            RefreshCounterButtons();
            return;
        }

        if (storyTrade.Direction == StoryTradeDirection.SellToNpc)
        {
            if (_storage.Layout.GetMatchingCounterItems(storyTrade.ItemId, storyTrade.Quantity) is null)
            {
                RefreshCounterButtons();
                return;
            }

            PickDialogueChoice(storyTrade.AcceptChoice);
            RefreshWallRack(_session.State);
            RefreshCounterButtons();
            return;
        }

        if (!_storage.Layout.CanReceiveOnCounter(storyTrade.ItemId))
        {
            RefreshCounterButtons();
            return;
        }

        var offer = _storage.Layout.Entries.FirstOrDefault(
            e => e.IsOffer && string.Equals(e.Key, storyTrade.OfferKey, StringComparison.Ordinal));
        var offerPlace = offer is not null && _session.State.StoragePlacements.TryGetValue(offer.Key, out var op)
            ? op.Copy()
            : null;
        var existingKeys = _storage.Layout.Entries
            .Where(e => !e.IsOffer)
            .Select(e => e.Key)
            .ToHashSet(StringComparer.Ordinal);

        PickDialogueChoice(storyTrade.AcceptChoice);

        var newlyAcquired = _storage.Layout.Entries
            .Where(e => !e.IsOffer &&
                        string.Equals(e.ItemId, storyTrade.ItemId, StringComparison.Ordinal) &&
                        !existingKeys.Contains(e.Key))
            .ToList();
        PlaceAcquiredEntriesOnCounter(newlyAcquired, offerPlace);

        RefreshWallRack(_session.State);
        RefreshCounterButtons();
    }

    private void PlaceAcquiredEntriesOnCounter(List<StorageEntry> newlyAcquired, StoragePlacement? preferredOfferPlace)
    {
        if (newlyAcquired.Count == 0)
        {
            return;
        }

        StoragePlacement? nextPreferred = preferredOfferPlace is { Area: "counter" }
            ? preferredOfferPlace.Copy()
            : null;

        foreach (var acquired in newlyAcquired)
        {
            if (_session.State.StoragePlacements.TryGetValue(acquired.Key, out var current) &&
                current is { Area: "counter" })
            {
                _storage.RecentDropKey = acquired.Key;
                _storage.RecentDropTimer = 0.18f;
                if (nextPreferred is not null &&
                    current.X == nextPreferred.X &&
                    current.Y == nextPreferred.Y &&
                    current.Rotated == nextPreferred.Rotated)
                {
                    nextPreferred = null;
                }
                continue;
            }

            StoragePlacement? targetCounterPlace = null;
            if (nextPreferred is not null)
            {
                if (!_storage.Layout.CanPlace(acquired.Key, nextPreferred))
                {
                    // If an immediate follow-up visitor offer grabbed the previous offer spot, clear that offer first.
                    foreach (var offerEntry in _storage.Layout.Entries.Where(e => e.IsOffer))
                    {
                        _session.State.StoragePlacements.Remove(offerEntry.Key);
                    }
                }
                if (_storage.Layout.CanPlace(acquired.Key, nextPreferred))
                {
                    targetCounterPlace = nextPreferred;
                    nextPreferred = null;
                }
            }

            targetCounterPlace ??= _storage.Layout.FindSpace(acquired, "counter");
            if (targetCounterPlace is not null)
            {
                _session.State.StoragePlacements[acquired.Key] = targetCounterPlace;
                _storage.RecentDropKey = acquired.Key;
                _storage.RecentDropTimer = 0.18f;
            }
        }
    }

    private void AcceptCounterTrade()
    {
        if (_session.State.CurrentVisit is { Kind: VisitKind.TradeBuyFromShop } buyingVisit)
        {
            var sale = _storage.Layout.GetMatchingCounterSale(buyingVisit);
            if (sale is null)
            {
                RefreshCounterButtons();
                return;
            }

            var savedAll = _session.State.StoragePlacements.ToDictionary(
                p => p.Key,
                p => p.Value.Copy(),
                StringComparer.Ordinal);
            var remainingSameItem = _storage.Layout.Entries
                .Where(e => !e.IsOffer && e.ItemId == sale.ItemId && e.Key != sale.Key && savedAll.ContainsKey(e.Key))
                .Select(e => (e.Key, Placement: savedAll[e.Key].Copy()))
                .ToList();

            var sold = _session.AcceptCurrentTrade(sale.ItemId);
            if (!sold.Success)
            {
                _session.State.StoragePlacements = savedAll;
            }
            else
            {
                // Ensure the item physically taken off the counter is the one whose placement disappears,
                // regardless of whether StorageLayout keys are instance-bound or ordinal-indexed.
                var survivingKeys = _storage.Layout.Entries
                    .Where(e => !e.IsOffer && e.ItemId == sale.ItemId)
                    .Select(e => e.Key)
                    .ToHashSet(StringComparer.Ordinal);
                if (survivingKeys.Contains(sale.Key))
                {
                    var displaced = remainingSameItem.FirstOrDefault(r => !survivingKeys.Contains(r.Key));
                    if (displaced.Placement is not null)
                    {
                        _session.State.StoragePlacements[sale.Key] = displaced.Placement;
                    }
                    else
                    {
                        _session.State.StoragePlacements.Remove(sale.Key);
                    }
                }
            }

            RefreshWallRack(_session.State);
            RefreshCounterButtons();
            return;
        }

        string? offeredId = _session.State.CurrentVisit is { Kind: VisitKind.TradeSellToShop } visit
            ? visit.OfferItemId
            : null;
        if (offeredId is not null && !_storage.Layout.CanReceiveOnCounter(offeredId))
        {
            RefreshCounterButtons();
            return;
        }
        var offer = _storage.Layout.Entries.FirstOrDefault(e => e.IsOffer);
        var offerPlace = offer is not null && _session.State.StoragePlacements.TryGetValue(offer.Key, out var op)
            ? op.Copy()
            : null;
        var existingKeys = _storage.Layout.Entries
            .Where(e => !e.IsOffer)
            .Select(e => e.Key)
            .ToHashSet(StringComparer.Ordinal);

        var result = _session.AcceptCurrentTrade();
        if (result.Success && offeredId is not null)
        {
            var newlyAcquired = _storage.Layout.Entries
                .Where(e => !e.IsOffer &&
                            string.Equals(e.ItemId, offeredId, StringComparison.Ordinal) &&
                            !existingKeys.Contains(e.Key))
                .ToList();
            PlaceAcquiredEntriesOnCounter(newlyAcquired, offerPlace);
        }

        RefreshWallRack(_session.State);
        RefreshCounterButtons();
    }
}
