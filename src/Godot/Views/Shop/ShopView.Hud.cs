using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    private const int MaxTradeFeedItems = 3;
    private const float CommAlertBadgeWidth = 24f;
    private const float CommAlertBadgeHeight = 44f;
    private const float CommAlertBadgeTopOffset = -9f;
    private const float CommAlertBadgeRightMargin = 5f;

    // Top HUD & right-bottom footer buttons
    private PanelContainer _cashPlaque = null!;
    private PanelContainer _cabinetHeader = null!;
    private HBoxContainer _footerBox = null!;
    private Label _dayLabel = null!;
    private ShopClock _clock = null!;
    private Label _cashLabel = null!;
    private Button _commBtn = null!;
    private TextureRect _commAlertBadge = null!;
    private Tween? _commAlertTween;
    private Button _settingsBtn = null!;

    // Visible left-stage stacked trade feed & floating cash delta
    private VBoxContainer _tradeFeed = null!;
    private Control _cashDeltaHost = null!;
    private Tween? _cashPulseTween;
    private int? _lastKnownCash;
    private string _lastCashDeltaText = string.Empty;

    private void BuildTopHud()
    {
        _cashPlaque = new PanelContainer
        {
            Name = "FloatingCash",
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = 132,
            OffsetTop = 20,
            OffsetBottom = 68,
            MouseFilter = MouseFilterEnum.Stop
        };
        _cashPlaque.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("786149"), 16, 6));
        _uiRoot.AddChild(_cashPlaque);

        var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        hbox.AddThemeConstantOverride("separation", 0);
        _cashPlaque.AddChild(hbox);

        _dayLabel = ShopTheme.MakeHeading("第 1 / 15 日", 15, ShopTheme.StageInk);
        _dayLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_dayLabel);

        _cashLabel = ShopTheme.MakeHeading("¥150", 18, ShopTheme.StageInkBrass);
        _cashLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _cashLabel.VerticalAlignment = VerticalAlignment.Center;
        _cashLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _cashLabel.MouseFilter = MouseFilterEnum.Ignore;
        hbox.AddChild(_cashLabel);

        _commBtn = new Button
        {
            Name = "Commissions",
            Text = "委托",
            CustomMinimumSize = new Vector2(88, 28),
            FocusMode = FocusModeEnum.None
        };
        WoodSurface.StyleButton(_commBtn, 15);
        _commBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
        hbox.AddChild(_commBtn);

        // Prominent standalone red exclamation mark shown on the top-right corner when a commission is ready to dispatch or claim
        _commAlertBadge = new TextureRect
        {
            Name = "CommissionAlertBadge",
            Texture = AssetCatalog.GetUiSprite("commission_alert"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            CustomMinimumSize = new Vector2(CommAlertBadgeWidth, CommAlertBadgeHeight),
            Size = new Vector2(CommAlertBadgeWidth, CommAlertBadgeHeight),
            PivotOffset = new Vector2(CommAlertBadgeWidth * 0.5f, CommAlertBadgeHeight * 0.5f),
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -(CommAlertBadgeWidth + CommAlertBadgeRightMargin),
            OffsetRight = -CommAlertBadgeRightMargin,
            OffsetTop = CommAlertBadgeTopOffset,
            OffsetBottom = CommAlertBadgeTopOffset + CommAlertBadgeHeight,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _commBtn.AddChild(_commAlertBadge);

        _settingsBtn = new Button
        {
            Name = "SettingsButton",
            Text = "设置",
            CustomMinimumSize = new Vector2(58, 28),
            FocusMode = FocusModeEnum.None
        };
        WoodSurface.StyleButton(_settingsBtn, 15);
        _settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        hbox.AddChild(_settingsBtn);
    }

    private void ConfigureWoodenHudAndFooter()
    {
        _cabinetHeader = new PanelContainer
        {
            Name = "CabinetHeader",
            AnchorLeft = 0.67f,
            AnchorRight = 1,
            AnchorTop = 0,
            AnchorBottom = 0.15f
        };
        _cabinetHeader.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("AE9272"), 16, 5));
        _uiRoot.AddChild(_cabinetHeader);

        var headerRow = new HBoxContainer();
        _cabinetHeader.AddChild(headerRow);

        _clock = new ShopClock
        {
            Name = "CarvedShopClock",
            CustomMinimumSize = new Vector2(174, 64),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        headerRow.AddChild(_clock);
        headerRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _dayLabel.Reparent(headerRow);
        _dayLabel.AddThemeFontSizeOverride("font_size", 22);
        _dayLabel.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
        _dayLabel.AddThemeColorOverride("font_shadow_color", new Color("3B2517"));
        _dayLabel.AddThemeConstantOverride("shadow_offset_y", 1);

        _footerBox = new HBoxContainer
        {
            Name = "ShopFooter",
            AnchorLeft = 0.67f,
            AnchorRight = 1,
            AnchorTop = 0.90f,
            AnchorBottom = 1,
            OffsetLeft = 10,
            OffsetRight = -10,
            OffsetBottom = -10
        };
        _uiRoot.AddChild(_footerBox);

        foreach (var button in new[] { _commBtn, _settingsBtn })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            WoodSurface.StyleButton(button, 22);
            button.Reparent(_footerBox);
        }
    }

    private void BuildFloatingFeed()
    {
        // Positioned in the open upper band of the left 67% stage, strictly after CabinetHeader so it is never occluded.
        _tradeFeed = new VBoxContainer
        {
            Name = "TradeFeed",
            AnchorLeft = 0f,
            AnchorRight = 0.67f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 152,
            OffsetRight = -18,
            OffsetTop = 18,
            OffsetBottom = 170,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _tradeFeed.AddThemeConstantOverride("separation", 6);
        _uiRoot.AddChild(_tradeFeed);

        _cashDeltaHost = new Control
        {
            Name = "CashDeltaHost",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _uiRoot.AddChild(_cashDeltaHost);
        ShopTheme.FillParent(_cashDeltaHost);
    }

    private void ResetHudFeedbackState()
    {
        _lastKnownCash = null;
        _lastCashDeltaText = string.Empty;
        _cashPulseTween?.Kill();
        _cashPulseTween = null;
        StopCommissionAlertMotion();
        if (_cashLabel is not null && IsInstanceValid(_cashLabel))
        {
            _cashLabel.Modulate = Colors.White;
        }
        ShopTheme.ClearChildrenImmediate(_tradeFeed);
        ShopTheme.ClearChildrenImmediate(_cashDeltaHost);
    }

    private void StopCommissionAlertMotion()
    {
        _commAlertTween?.Kill();
        _commAlertTween = null;
        if (_commAlertBadge is not null && IsInstanceValid(_commAlertBadge))
        {
            _commAlertBadge.Scale = Vector2.One;
            _commAlertBadge.OffsetTop = CommAlertBadgeTopOffset;
            _commAlertBadge.OffsetBottom = CommAlertBadgeTopOffset + CommAlertBadgeHeight;
        }
    }

    private void UpdateCommissionAlertBadge(bool visible)
    {
        if (_commAlertBadge is null || !IsInstanceValid(_commAlertBadge)) return;

        bool wasVisible = _commAlertBadge.Visible;
        _commAlertBadge.Visible = visible;

        if (!visible || IsInstantTextForced || !IsInsideTree())
        {
            StopCommissionAlertMotion();
            return;
        }

        if (wasVisible && _commAlertTween is not null && _commAlertTween.IsValid())
        {
            return;
        }

        StopCommissionAlertMotion();
        _commAlertTween = CreateTween();
        _commAlertTween.SetLoops();
        _commAlertTween.TweenInterval(1.5f);
        _commAlertTween.TweenProperty(_commAlertBadge, "offset_top", CommAlertBadgeTopOffset - 3f, 0.22f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        _commAlertTween.Parallel().TweenProperty(_commAlertBadge, "offset_bottom", CommAlertBadgeTopOffset + CommAlertBadgeHeight - 3f, 0.22f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        _commAlertTween.Parallel().TweenProperty(_commAlertBadge, "scale", new Vector2(1.08f, 1.08f), 0.22f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        _commAlertTween.Chain().TweenProperty(_commAlertBadge, "offset_top", CommAlertBadgeTopOffset, 0.24f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _commAlertTween.Parallel().TweenProperty(_commAlertBadge, "offset_bottom", CommAlertBadgeTopOffset + CommAlertBadgeHeight, 0.24f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _commAlertTween.Parallel().TweenProperty(_commAlertBadge, "scale", Vector2.One, 0.24f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }

    public void ShowQuickStatusToast(string text, SessionNotificationKind kind = SessionNotificationKind.Info)
    {
        if (!IsInsideTree() || _tradeFeed is null || string.IsNullOrWhiteSpace(text)) return;
        PushTradeFeedEntry(new SessionNotification(kind, text));
    }

    private void OnNotificationRaised(SessionNotification notification)
    {
        if (!IsInsideTree() || _tradeFeed is null || string.IsNullOrWhiteSpace(notification.Text)) return;
        if (notification.Kind == SessionNotificationKind.MailDelivered) return;

        PlayNotificationSfx(notification);
        PushTradeFeedEntry(notification);
    }

    private static void PlayNotificationSfx(SessionNotification notification)
    {
        switch (notification.Kind)
        {
            case SessionNotificationKind.TradeSold:
                Sfx.Play(SfxId.TradeSell);
                break;
            case SessionNotificationKind.TradeBought:
                Sfx.Play(SfxId.TradeBuy);
                break;
            case SessionNotificationKind.TradeDeclined:
            case SessionNotificationKind.ItemDiscarded:
                Sfx.Play(SfxId.TradeDecline);
                break;
            case SessionNotificationKind.CashAdjusted:
                if (notification.Text.Contains("+¥", StringComparison.Ordinal))
                {
                    if (!Sfx.WasPlayedWithin(SfxId.TradeSell, 160))
                    {
                        Sfx.Play(SfxId.TradeSell);
                    }
                }
                else if (notification.Text.Contains("-¥", StringComparison.Ordinal))
                {
                    if (!Sfx.WasPlayedWithin(SfxId.TradeBuy, 160))
                    {
                        Sfx.Play(SfxId.TradeBuy);
                    }
                }
                break;
            case SessionNotificationKind.MemorialAcquired:
            case SessionNotificationKind.Milestone:
                Sfx.Play(SfxId.MemorialGain);
                break;
            case SessionNotificationKind.CommissionStarted:
                Sfx.Play(SfxId.Stamp);
                break;
            case SessionNotificationKind.CommissionClaimed:
                Sfx.Play(SfxId.CommissionArrive);
                break;
            case SessionNotificationKind.ItemAcquired:
            case SessionNotificationKind.ItemDelivered:
                if (!Sfx.WasPlayedWithin(SfxId.TradeBuy, 160) &&
                    !Sfx.WasPlayedWithin(SfxId.TradeSell, 160) &&
                    !Sfx.WasPlayedWithin(SfxId.CommissionArrive, 200))
                {
                    Sfx.Play(SfxId.ItemPlace);
                }
                break;
            case SessionNotificationKind.Warning:
            case SessionNotificationKind.CounterItemStolen:
                Sfx.Play(SfxId.UiInvalid);
                break;
        }
    }

    private void PushTradeFeedEntry(SessionNotification notification)
    {
        while (_tradeFeed.GetChildCount() >= MaxTradeFeedItems)
        {
            var oldest = _tradeFeed.GetChild(0);
            _tradeFeed.RemoveChild(oldest);
            oldest.QueueFree();
        }

        var (accentColor, textColor) = ResolveFeedColors(notification);

        var row = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };

        var card = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            MouseFilter = MouseFilterEnum.Ignore
        };
        var style = ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 5, 5, 12, 1, ShopTheme.RadiusSmall);
        style.BorderWidthLeft = 3;
        style.BorderColor = accentColor;
        card.AddThemeStyleboxOverride("panel", style);
        row.AddChild(card);

        var message = notification.Text.Trim();
        var lbl = ShopTheme.MakeLabel(message, 13, textColor);
        lbl.MouseFilter = MouseFilterEnum.Ignore;
        if (message.Length > 26)
        {
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            lbl.CustomMinimumSize = new Vector2(310, 0);
        }
        card.AddChild(lbl);

        _tradeFeed.AddChild(row);

        float holdSeconds = notification.Kind == SessionNotificationKind.CounterItemStolen ? 4.5f : 2.6f;

        if (!IsInstantTextForced)
        {
            row.Modulate = new Color(1f, 1f, 1f, 0f);
            var enterTween = CreateTween();
            enterTween.TweenProperty(row, "modulate:a", 1f, 0.12f);
            enterTween.TweenInterval(holdSeconds);
            enterTween.TweenProperty(row, "modulate:a", 0f, 0.35f);
            enterTween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(row))
                {
                    row.GetParent()?.RemoveChild(row);
                    row.QueueFree();
                }
            }));
        }
        else
        {
            var holdTween = CreateTween();
            holdTween.TweenInterval(holdSeconds);
            holdTween.TweenProperty(row, "modulate:a", 0f, 0.35f);
            holdTween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(row))
                {
                    row.GetParent()?.RemoveChild(row);
                    row.QueueFree();
                }
            }));
        }
    }

    private static (Color Accent, Color Text) ResolveFeedColors(SessionNotification notification)
    {
        return notification.Kind switch
        {
            SessionNotificationKind.TradeSold => (new Color("7CC485"), ShopTheme.StageInk),
            SessionNotificationKind.TradeBought => (ShopTheme.StageInkBrass, ShopTheme.StageInk),
            SessionNotificationKind.CashAdjusted => notification.Text.Contains("+¥", StringComparison.Ordinal)
                ? (new Color("7CC485"), ShopTheme.StageInk)
                : (new Color("E07A66"), ShopTheme.StageInk),
            SessionNotificationKind.MemorialAcquired or SessionNotificationKind.Milestone => (new Color("E6C47A"), ShopTheme.StageInkBrass),
            SessionNotificationKind.CommissionStarted or SessionNotificationKind.CommissionClaimed => (ShopTheme.StageInkBrass, ShopTheme.StageInk),
            SessionNotificationKind.Warning or SessionNotificationKind.CounterItemStolen => (new Color("D86452"), new Color("F6CFC7")),
            SessionNotificationKind.TradeDeclined or SessionNotificationKind.ItemDiscarded => (ShopTheme.StageRuleStrong, ShopTheme.StageInkMuted),
            _ => (ShopTheme.StageRuleStrong, ShopTheme.StageInk)
        };
    }

    private void SpawnCashDelta(int delta)
    {
        if (_cashDeltaHost is null || !IsInsideTree()) return;

        while (_cashDeltaHost.GetChildCount() >= 3)
        {
            var oldest = _cashDeltaHost.GetChild(0);
            _cashDeltaHost.RemoveChild(oldest);
            oldest.QueueFree();
        }

        var text = ShopTheme.FormatSignedMoney(delta);
        _lastCashDeltaText = text;

        float startY = 32f + _cashDeltaHost.GetChildCount() * 24f;
        var color = delta > 0 ? new Color("A8E6AB") : new Color("F28C78");
        var popup = ShopTheme.MakeHeading(text, 18, color);
        popup.Name = "CashDeltaPopup";
        popup.MouseFilter = MouseFilterEnum.Ignore;
        popup.Position = new Vector2(142f, startY);
        popup.AddThemeColorOverride("font_outline_color", new Color("1D120B"));
        popup.AddThemeConstantOverride("outline_size", 3);
        popup.AddThemeColorOverride("font_shadow_color", new Color("1D120B"));
        popup.AddThemeConstantOverride("shadow_offset_x", 1);
        popup.AddThemeConstantOverride("shadow_offset_y", 1);
        _cashDeltaHost.AddChild(popup);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(popup, "position:y", startY - 14f, 0.95f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(popup, "modulate:a", 0f, 0.45f)
            .SetDelay(0.50f);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(popup))
            {
                popup.QueueFree();
            }
        }));

        if (_cashLabel is not null && IsInstanceValid(_cashLabel))
        {
            _cashPulseTween?.Kill();
            _cashLabel.Modulate = delta > 0
                ? new Color(1.18f, 1.28f, 1.08f, 1f)
                : new Color(1.26f, 0.96f, 0.92f, 1f);
            _cashPulseTween = CreateTween();
            _cashPulseTween.TweenProperty(_cashLabel, "modulate", Colors.White, 0.28f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
        }
    }

    private void RefreshTopHud(GameState st, SessionChangeKind changes)
    {
        bool full = changes == SessionChangeKind.All || (changes & SessionChangeKind.Phase) != 0;

        if (full || (changes & SessionChangeKind.Customer) != 0)
        {
            _dayLabel.Text = $"第 {st.Day:00} 天";
            int periodServed = st.Period == DayPeriod.Afternoon ? st.AfternoonServed : st.ForenoonServed;
            int periodQuota = st.Period == DayPeriod.Afternoon ? st.AfternoonQuota : st.ForenoonQuota;
            _clock.SetTime(st.Period, st.Moment, periodServed, periodQuota);
        }

        if (full || (changes & SessionChangeKind.Economy) != 0)
        {
            if (_lastKnownCash is { } prevCash && prevCash != st.Cash && Visible)
            {
                SpawnCashDelta(st.Cash - prevCash);
            }
            _lastKnownCash = st.Cash;

            int util = _session.Data.Config.DailyUtilityCost;
            _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
            _cashLabel.AddThemeColorOverride("font_color", st.Cash < util ? new Color("E06B58") : ShopTheme.StageInkBrass);
        }

        if (full || (changes & (SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Commissions | SessionChangeKind.Dialogue)) != 0)
        {
            int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
            bool hasStoryCraftable = _session.Commissions
                .GetAvailableRecipes(st, _session.Data)
                .Any(r => !r.UnlockedByDefault &&
                          st.ActiveCommissions.All(c => !string.Equals(c.RecipeId, r.Id, StringComparison.Ordinal)) &&
                          _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);
            bool hasReadyComm = _session.GetReadyToClaimCommissions().Count > 0;

            bool canOperateComm = _session.CanManageInventory;
            bool hasNotice = canOperateComm && (hasStoryCraftable || hasReadyComm);
            _commBtn.Text = activeComm > 0 ? $"委托 {activeComm}" : "委托";
            UpdateCommissionAlertBadge(hasNotice);
            WoodSurface.StyleButton(_commBtn, 22, hasNotice ? WoodButtonTone.Gate : WoodButtonTone.Standard);
        }
    }
}
