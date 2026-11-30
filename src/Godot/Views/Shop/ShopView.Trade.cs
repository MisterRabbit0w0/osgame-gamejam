using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Morning arrivals label & bottom-left wooden counter (12x3)
    private Control _morningDesk = null!;
    private Label _morningArrivals = null!;
    private StorageBoard _counterBoard = null!;
    private Button _tradeButton = null!;
    private Button _declineButton = null!;
    private bool _declineConfirmArmed;
    private float _declineConfirmTimer;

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

        _morningArrivals = ShopTheme.MakeHeading("", 14, ShopTheme.StageInk);
        _morningArrivals.AnchorTop = 1f;
        _morningArrivals.AnchorBottom = 1f;
        _morningArrivals.OffsetLeft = 24;
        _morningArrivals.OffsetTop = -52;
        _morningArrivals.OffsetBottom = -24;
        _morningArrivals.AddThemeColorOverride("font_shadow_color", ShopTheme.StageBg);
        _morningArrivals.AddThemeConstantOverride("shadow_offset_y", 1);
        _morningDesk.AddChild(_morningArrivals);
    }

    private void RefreshMorningDesk(GameState st)
    {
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
        _uiRoot.AddChild(counter);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        counter.AddChild(row);

        _counterBoard = new StorageBoard
        {
            Name = "CounterStorage",
            Area = "counter",
            Interaction = _storage,
            CellSize = 54,
            ItemName = id => _session.Data.GetItem(id)?.Name ?? id
        };
        row.AddChild(_counterBoard);

        var tools = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(126, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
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
                Sfx.Play("paper", -6f);
                _session.OpenShopForToday();
            }
            else if (_session.IsAwaitingCloseShop)
            {
                ResetDeclineConfirmation();
                Sfx.Play("paper", -6f);
                _session.CloseShopForToday();
            }
            else if (_session.IsAwaitingEndDay)
            {
                ResetDeclineConfirmation();
                Sfx.Play("paper", -6f);
                _session.EndDay();
            }
            else if (_session.IsInPostTradeDialogue || _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue)
            {
                ResetDeclineConfirmation();
                HandleDialogueClickOrAdvance();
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
            if (_session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue)
            {
                HandleDialogueClickOrAdvance();
            }
            else if (_session.State.Phase == GamePhase.CustomerServe &&
                     _session.State.CurrentVisit is { Kind: VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending })
            {
                if (!_declineConfirmArmed)
                {
                    _declineConfirmArmed = true;
                    _declineConfirmTimer = 3.0f;
                    Sfx.Play("paper", -10f);
                    RefreshCounterButtons();
                    return;
                }

                ResetDeclineConfirmation();
                _session.DeclineCurrentTrade();
            }
        };
        tools.AddChild(_declineButton);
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
                ctcSymbol: visit.HasMorePostTradeLines ? "▼" : "▸");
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

    private int CalculateChoiceCashDelta(EvaluatedChoice choice)
    {
        int delta = choice.Definition.Actions
            .Where(action => action.Type == DialogueActionType.AdjustCash)
            .Sum(action => action.Amount);
        foreach (var action in choice.Definition.Actions)
        {
            if (action.Type == DialogueActionType.StartCommission &&
                _session.Data.GetCommission(action.Target) is { } recipe)
            {
                delta -= recipe.Fee;
            }
        }
        return delta;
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

        bool isPendingOrdinaryTrade = state.Phase == GamePhase.CustomerServe &&
                                      visit is { Kind: VisitKind.TradeSellToShop or VisitKind.TradeBuyFromShop, TradeOutcome: TradeVisitOutcome.Pending };
        if (!isPendingOrdinaryTrade)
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

        _tradeButton.Disabled = visit is null;
        bool allStoryChoicesUnavailable = visit?.Kind == VisitKind.StoryDialogue &&
                                          _session.ActiveDialogue is { Choices.Count: > 0 } dlgCheck &&
                                          dlgCheck.Choices.All(c => !c.IsAvailable || c.IsFallback);
        _declineButton.Disabled = visit is null || (visit.Kind == VisitKind.StoryDialogue && !allStoryChoicesUnavailable);
        _tradeButton.Text = "交易";
        WoodSurface.StyleButton(_tradeButton, 14, WoodButtonTone.Standard);

        if (!_declineButton.Disabled && _declineConfirmArmed)
        {
            _declineButton.Text = "确认拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.ConfirmDanger);
        }
        else
        {
            _declineButton.Text = "拒绝";
            WoodSurface.StyleButton(_declineButton, 15, WoodButtonTone.Standard);
        }

        if (visit is null) return;

        if (visit.Kind == VisitKind.TradeSellToShop && visit.OfferItemId is { } offeredId)
        {
            var item = _session.Data.GetItem(offeredId);
            _tradeButton.Disabled = item is null || state.Cash < item.BuyPrice || !_storage.Layout.CanReceive(offeredId);
            _tradeButton.TooltipText = item is null ? "" : $"收购 {item.Name} · ¥{item.BuyPrice}";
            if (item is not null)
            {
                _tradeButton.Text = $"交易（-{item.BuyPrice} 元）";
            }
        }
        else if (visit.Kind == VisitKind.TradeBuyFromShop && visit.RequestItemId is { } requestedId)
        {
            var item = _session.Data.GetItem(requestedId);
            _tradeButton.Disabled = _storage.Layout.GetMatchingCounterSale(visit) is null;
            _tradeButton.TooltipText = item is null ? "" : $"售出 {item.Name} · ¥{item.SellPrice}";
            if (item is not null)
            {
                _tradeButton.Text = $"交易（+{item.SellPrice} 元）";
            }
        }
        else if (visit.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is { } dialogue)
        {
            // Continue uses the first available story route; quote that exact route's cash & commission fee change.
            var next = dialogue.Choices.FirstOrDefault(choice => choice.IsAvailable);
            if (next is not null)
            {
                int delta = CalculateChoiceCashDelta(next);
                if (delta != 0)
                {
                    _tradeButton.Text = $"交易（{(delta > 0 ? "+" : "-")}{Math.Abs(delta)} 元）";
                }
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
                Sfx.Play("coin", -4f);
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
        var offer = _storage.Layout.Entries.FirstOrDefault(e => e.IsOffer);
        var offerPlace = offer is not null && _session.State.StoragePlacements.TryGetValue(offer.Key, out var op)
            ? op.Copy()
            : null;
        var existingKeys = _storage.Layout.Entries
            .Where(e => !e.IsOffer)
            .Select(e => e.Key)
            .ToHashSet(StringComparer.Ordinal);

        var result = _session.AcceptCurrentTrade();
        if (result.Success)
        {
            Sfx.Play("coin", -4f);
            if (offeredId is not null && offerPlace is not null)
            {
                var acquired = _storage.Layout.Entries
                    .LastOrDefault(e => !e.IsOffer && e.ItemId == offeredId && !existingKeys.Contains(e.Key));
                if (acquired is not null)
                {
                    _session.State.StoragePlacements[acquired.Key] = offerPlace;
                }
            }
        }

        RefreshWallRack(_session.State);
        RefreshCounterButtons();
    }
}
