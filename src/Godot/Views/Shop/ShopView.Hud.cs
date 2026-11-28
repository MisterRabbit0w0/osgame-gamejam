using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Top HUD & collapsible telemetry popover
    private Label _dayLabel = null!;
    private HBoxContainer _progressChip = null!;
    private ShopIcons.VectorIconControl _progressIcon = null!;
    private Label _progressLabel = null!;
    private Button _hudTelemetryToggle = null!;
    private HBoxContainer _hudTelemetryRow = null!;
    private ShopIcons.VectorIconControl _hudTelemetryCashIcon = null!;
    private ShopIcons.VectorIconControl _hudTelemetryChevron = null!;
    private Label _cashLabel = null!;
    private ColorRect _hudTelemetryBackdrop = null!;
    private PanelContainer _hudTelemetryCard = null!;
    private Label _telemetryUtilityLabel = null!;
    private Label _telemetryQuotaLabel = null!;
    private Label _telemetryRevenueLabel = null!;
    private Label _telemetryProjectedLabel = null!;
    private bool _hudTelemetryOpen;
    private bool _hudTelemetryPressed;
    private bool _hudTelemetryLowCash;
    private HudIconButton _invBtn = null!;
    private HudIconButton _commBtn = null!;
    private HudIconButton _paperBtn = null!;
    private HudIconButton _ledgerBtn = null!;
    private Tween? _cashTween;

    // Shrink-wrapped quiet toast
    private HBoxContainer _toastAnchor = null!;
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private Tween? _toastTween;

    private void BuildTopHud()
    {
        var hudBar = new PanelContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 0,
            OffsetBottom = 44
        };
        hudBar.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakeBottomBorderBox(ShopTheme.StageBarBg, ShopTheme.StageRule, 20, 5, 1));
        _uiRoot.AddChild(hudBar);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudBar.AddChild(hbox);

        var (dayChip, _, dayLbl) = ShopIcons.IconMetricChip(
            ShopIconKind.Calendar,
            "第 1 / 20 日",
            fontSize: 20,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.Ink,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            tooltip: "营业日",
            heading: true);
        _dayLabel = dayLbl;
        hbox.AddChild(dayChip);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        (_progressChip, _progressIcon, _progressLabel) = ShopIcons.IconMetricChip(
            ShopIconKind.Morning,
            "定额 3 客",
            fontSize: 16,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 16f);
        hbox.AddChild(_progressChip);

        hbox.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        var (cashChip, cashIcon, cashLbl) = ShopIcons.IconMetricChip(
            ShopIconKind.Coin,
            "¥150",
            fontSize: 20,
            iconColor: ShopTheme.StageInkBrass,
            textColor: ShopTheme.StageInkBrass,
            font: ShopTheme.FontSemibold,
            iconSize: 16f,
            heading: true,
            mouseFilter: MouseFilterEnum.Ignore);
        _hudTelemetryCashIcon = cashIcon;
        _cashLabel = cashLbl;

        _hudTelemetryToggle = new Button
        {
            Name = "HudTelemetryToggle",
            CustomMinimumSize = new Vector2(36, 32),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "当日明细",
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "normal",
            ShopTheme.MakeBox(ShopTheme.StageBarBg, ShopTheme.StageRule, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "hover",
            ShopTheme.MakeBox(ShopTheme.StageHover, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "pressed",
            ShopTheme.MakeBox(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.AddThemeStyleboxOverride(
            "focus",
            ShopTheme.MakeBox(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, ShopTheme.RadiusSmall, 8, 2, 1));
        _hudTelemetryToggle.MouseEntered += UpdateHudTelemetryToggleColors;
        _hudTelemetryToggle.MouseExited += () => { _hudTelemetryPressed = false; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.ButtonDown += () => { _hudTelemetryPressed = true; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.ButtonUp += () => { _hudTelemetryPressed = false; UpdateHudTelemetryToggleColors(); };
        _hudTelemetryToggle.Pressed += () => SetHudTelemetryOpen(!_hudTelemetryOpen);
        hbox.AddChild(_hudTelemetryToggle);

        _hudTelemetryRow = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 8,
            OffsetRight = -8,
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _hudTelemetryRow.AddThemeConstantOverride("separation", 6);
        _hudTelemetryToggle.AddChild(_hudTelemetryRow);
        _hudTelemetryRow.AddChild(cashChip);

        _hudTelemetryChevron = ShopIcons.IconGlyph(ShopIconKind.ChevronDown, 13f, ShopTheme.InkSecondary);
        _hudTelemetryRow.AddChild(_hudTelemetryChevron);
        _hudTelemetryRow.MinimumSizeChanged += UpdateHudTelemetryToggleWidth;
        UpdateHudTelemetryToggleWidth();
        UpdateHudTelemetryToggleColors();

        hbox.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(tools);

        _invBtn = new HudIconButton { Name = "InventoryButton", Kind = HudIconKind.Warehouse, TooltipText = "仓库" };
        _invBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenInventoryRequested?.Invoke(); };
        tools.AddChild(_invBtn);

        _commBtn = new HudIconButton { Name = "Commissions", Kind = HudIconKind.Commission, TooltipText = "委托" };
        _commBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenCommissionsRequested?.Invoke(); };
        tools.AddChild(_commBtn);

        _paperBtn = new HudIconButton { Name = "PaperMailButton", Kind = HudIconKind.Mailbox, TooltipText = "报箱" };
        _paperBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenPaperMailRequested?.Invoke(); };
        tools.AddChild(_paperBtn);

        _ledgerBtn = new HudIconButton { Name = "LedgerButton", Kind = HudIconKind.Ledger, TooltipText = "账本" };
        _ledgerBtn.Pressed += () => { SetHudTelemetryOpen(false); OpenLedgerRequested?.Invoke(); };
        tools.AddChild(_ledgerBtn);

        tools.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 16));

        var settingsBtn = new HudIconButton
        {
            Name = "SettingsButton",
            Kind = HudIconKind.Settings,
            TooltipText = "设置"
        };
        settingsBtn.Pressed += () =>
        {
            SetHudTelemetryOpen(false);
            DisableAutoSkip();
            OpenSettingsRequested?.Invoke();
        };
        tools.AddChild(settingsBtn);
    }

    private void UpdateHudTelemetryToggleWidth()
    {
        if (_hudTelemetryToggle is null || _hudTelemetryRow is null) return;
        float w = MathF.Max(36f, _hudTelemetryRow.GetCombinedMinimumSize().X + 16f);
        _hudTelemetryToggle.CustomMinimumSize = new Vector2(w, 32f);
    }

    private void BuildHudTelemetryPopover()
    {
        _hudTelemetryBackdrop = new ColorRect
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetTop = 44,
            Color = Colors.Transparent,
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _hudTelemetryBackdrop.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { Pressed: true } mb &&
                (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right))
            {
                SetHudTelemetryOpen(false);
                AcceptEvent();
            }
        };
        _uiRoot.AddChild(_hudTelemetryBackdrop);

        _hudTelemetryCard = new PanelContainer
        {
            Name = "HudTelemetryCard",
            Position = new Vector2(240, 46),
            CustomMinimumSize = new Vector2(256, 0),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _hudTelemetryCard.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 14, 8, 8, 14, 1, ShopTheme.RadiusSmall, withShadow: true));
        _uiRoot.AddChild(_hudTelemetryCard);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _hudTelemetryCard.AddChild(col);

        _telemetryUtilityLabel = AddTelemetryRow(col, ShopIconKind.Utility, "每日水电", "-¥25", ShopTheme.InkSecondary);
        _telemetryQuotaLabel = AddTelemetryRow(col, ShopIconKind.Customer, "今日定额", "定额 5 客 · 成交 0 笔", ShopTheme.StageInk);
        _telemetryRevenueLabel = AddTelemetryRow(col, ShopIconKind.Ledger, "今日收支", "售 +¥0 · 支 ¥0", ShopTheme.InkSecondary);
        col.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _telemetryProjectedLabel = AddTelemetryRow(col, ShopIconKind.Coin, "打烊预计", "¥125", ShopTheme.PineInk, bold: true);
    }

    private static Label AddTelemetryRow(
        VBoxContainer parent,
        ShopIconKind icon,
        string key,
        string initialVal,
        Color valColor,
        bool bold = false)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(ShopIcons.IconMetricChip(
            icon,
            key,
            fontSize: ShopTheme.TextXs,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 14f).Row);

        var valLbl = bold
            ? ShopTheme.MakeHeading(initialVal, ShopTheme.TextSm, valColor)
            : ShopTheme.MakeLabel(initialVal, ShopTheme.TextXs, valColor);
        valLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;
        valLbl.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(valLbl);
        parent.AddChild(row);
        return valLbl;
    }

    private void SetHudTelemetryOpen(bool open)
    {
        _hudTelemetryOpen = open;
        if (_hudTelemetryBackdrop is not null) _hudTelemetryBackdrop.Visible = open;
        if (_hudTelemetryCard is not null)
        {
            _hudTelemetryCard.Visible = open;
            if (open && _hudTelemetryToggle is not null)
            {
                _hudTelemetryCard.ResetSize();
                var vpSize = GetViewportRect().Size;
                float viewW = vpSize.X > 0f ? vpSize.X : (Size.X > 0f ? Size.X : 1280f);
                float viewH = vpSize.Y > 0f ? vpSize.Y : (Size.Y > 0f ? Size.Y : 720f);
                var minSize = _hudTelemetryCard.GetCombinedMinimumSize();
                float cardW = MathF.Max(256f, MathF.Max(_hudTelemetryCard.Size.X, minSize.X));
                float cardH = MathF.Max(_hudTelemetryCard.Size.Y, minSize.Y);

                float bottomLimit = (_avgLayer is not null && _avgLayer.Visible)
                    ? MathF.Min(viewH - 8f, _avgLayer.GetGlobalRect().Position.Y - 8f)
                    : viewH - 8f;
                float x = Math.Clamp(_hudTelemetryToggle.GlobalPosition.X - 8f, 20f, MathF.Max(20f, viewW - cardW - 20f));
                float y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                bool backdropDim = false;

                bool rackVis = _wallRack is not null && _wallRack.Visible;
                bool trayVis = _tradeTray is not null && _tradeTray.Visible;
                if (rackVis || trayVis)
                {
                    var rackRect = rackVis ? _wallRack!.GetGlobalRect() : new Rect2();
                    var trayRect = trayVis ? _tradeTray!.GetGlobalRect() : new Rect2();
                    float aisleLeft = rackVis ? rackRect.End.X + 12f : 20f;
                    float aisleRight = trayVis ? trayRect.Position.X - 12f : viewW - 20f;

                    if (aisleRight - aisleLeft >= cardW)
                    {
                        x = Math.Clamp(_hudTelemetryToggle.GlobalPosition.X - 8f, aisleLeft, aisleRight - cardW);
                        y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                    }
                    else
                    {
                        float belowTrayY = trayVis ? trayRect.End.Y + 8f : 46f;
                        float belowRackY = rackVis ? rackRect.End.Y + 8f : 46f;
                        float belowTrayMinX = rackVis ? rackRect.End.X + 8f : 20f;
                        float belowMaxX = MathF.Max(20f, viewW - cardW - 20f);
                        if (trayVis && belowTrayY + cardH <= bottomLimit && belowTrayMinX <= belowMaxX)
                        {
                            x = Math.Clamp(trayRect.End.X - cardW, belowTrayMinX, belowMaxX);
                            y = belowTrayY;
                        }
                        else if (rackVis && belowRackY + cardH <= bottomLimit)
                        {
                            x = Math.Clamp(20f, 20f, belowMaxX);
                            y = belowRackY;
                        }
                        else
                        {
                            x = MathF.Max(20f, (viewW - cardW) * 0.5f);
                            y = Math.Clamp(46f, 46f, MathF.Max(46f, bottomLimit - cardH));
                            backdropDim = true;
                        }
                    }
                }

                if (_hudTelemetryBackdrop is not null)
                {
                    _hudTelemetryBackdrop.Color = backdropDim
                        ? new Color(0.08f, 0.06f, 0.05f, 0.28f)
                        : Colors.Transparent;
                }

                _hudTelemetryCard.Position = new Vector2(x, y);
                _hudTelemetryCard.ResetSize();
            }
        }
        if (_hudTelemetryChevron is not null)
        {
            _hudTelemetryChevron.Kind = open ? ShopIconKind.ChevronUp : ShopIconKind.ChevronDown;
        }
        if (_hudTelemetryToggle is not null)
        {
            _hudTelemetryToggle.TooltipText = open ? "收起明细" : "当日明细";
            _hudTelemetryToggle.AddThemeStyleboxOverride(
                "normal",
                ShopTheme.MakeBox(
                    open ? ShopTheme.StageSurface : ShopTheme.StageBarBg,
                    open ? ShopTheme.StageRuleStrong : ShopTheme.StageRule,
                    ShopTheme.RadiusSmall,
                    8,
                    2,
                    1));
        }
        UpdateHudTelemetryToggleColors();
    }

    private void UpdateHudTelemetryToggleColors()
    {
        if (_hudTelemetryToggle is null || _cashLabel is null || _hudTelemetryCashIcon is null || _hudTelemetryChevron is null)
        {
            return;
        }
        bool active = _hudTelemetryToggle.IsHovered() || _hudTelemetryPressed || _hudTelemetryOpen;
        Color cashColor = active
            ? ShopTheme.StageInk
            : (_hudTelemetryLowCash ? ShopTheme.DangerInk : ShopTheme.StageInkBrass);
        Color chevronColor = active ? ShopTheme.StageInk : ShopTheme.InkSecondary;
        _hudTelemetryCashIcon.IconColor = cashColor;
        _cashLabel.AddThemeColorOverride("font_color", cashColor);
        _hudTelemetryChevron.IconColor = chevronColor;
    }

    private void BuildFloatingToast()
    {
        _toastAnchor = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = -20,
            OffsetTop = 48,
            OffsetBottom = 92,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _uiRoot.AddChild(_toastAnchor);

        _toastPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _toastPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 12, 6, 6, 12, 1, ShopTheme.RadiusSmall, withShadow: true));
        _toastAnchor.AddChild(_toastPanel);

        _toastLabel = ShopTheme.MakeLabel("", 14, ShopTheme.StageInk);
        _toastLabel.MouseFilter = MouseFilterEnum.Ignore;
        _toastPanel.AddChild(_toastLabel);
    }

    private void OnNotificationRaised(SessionNotification notification)
    {
        if (!IsInsideTree() || _toastPanel is null || string.IsNullOrWhiteSpace(notification.Text)) return;
        if (notification.Kind == SessionNotificationKind.MailDelivered && _session.State.Phase == GamePhase.MorningBriefing) return;
        if (notification.Kind == SessionNotificationKind.TradeDeclined) Sfx.Play("paper", -10f);

        var message = notification.Text;
        bool wrap = message.Length > 28;
        _toastLabel.AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _toastLabel.CustomMinimumSize = wrap ? new Vector2(320, 0) : Vector2.Zero;
        _toastLabel.Text = message;

        _toastPanel.Size = Vector2.Zero;
        _toastPanel.Visible = true;
        _toastPanel.Modulate = Colors.White;

        _toastTween?.Kill();
        _toastTween = CreateTween();
        _toastTween.TweenInterval(2.0f);
        _toastTween.TweenProperty(_toastPanel, "modulate:a", 0f, 0.35f);
        _toastTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(_toastPanel)) _toastPanel.Visible = false;
        }));
    }

    private void RefreshTopHud(GameState st, SessionChangeKind changes)
    {
        bool full = changes == SessionChangeKind.All || (changes & SessionChangeKind.Phase) != 0;

        if (full || (changes & SessionChangeKind.Customer) != 0)
        {
            _dayLabel.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 日";
            if (st.Phase == GamePhase.MorningBriefing)
            {
                _progressIcon.Kind = ShopIconKind.Morning;
                _progressLabel.Text = $"定额 {_session.Data.Config.GetQuotaForDay(st.Day)} 客";
            }
            else if (st.Phase == GamePhase.CustomerServe && st.CurrentVisit is not null)
            {
                bool atClosing = st.CurrentVisit.ScheduledEventId is { } id && _session.Data.GetScheduledVisit(id)?.AtClosing == true;
                if (atClosing)
                {
                    _progressIcon.Kind = ShopIconKind.Clock;
                    _progressLabel.Text = "打烊后";
                }
                else
                {
                    int total = st.DayQuota > 0 ? st.DayQuota : _session.Data.Config.GetQuotaForDay(st.Day);
                    int cur = Math.Clamp(st.TodayLedger.CustomersServed + 1, 1, Math.Max(1, total));
                    _progressIcon.Kind = ShopIconKind.Customer;
                    _progressLabel.Text = $"{cur}/{total}";
                }
            }
            else
            {
                _progressIcon.Kind = ShopIconKind.Clock;
                _progressLabel.Text = "打烊";
            }
        }

        if (full || (changes & (SessionChangeKind.Economy | SessionChangeKind.Customer)) != 0)
        {
            int util = _session.Data.Config.DailyUtilityCost;
            int quota = _session.Data.Config.GetQuotaForDay(st.Day);
            var today = st.TodayLedger;
            int todayOut = today.PurchaseExpense + today.CommissionExpense;
            int projected = st.Phase == GamePhase.ClosingSettlement ? st.Cash : st.Cash - util;

            if (full || (changes & SessionChangeKind.Economy) != 0)
            {
                _cashTween?.Kill();
                _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
                _hudTelemetryLowCash = st.Cash < util;
                UpdateHudTelemetryToggleColors();
                UpdateHudTelemetryToggleWidth();
            }

            if (_telemetryUtilityLabel is not null)
            {
                _telemetryUtilityLabel.Text = $"-¥{util}";
                _telemetryUtilityLabel.AddThemeColorOverride("font_color", st.Cash < util ? ShopTheme.DangerInk : ShopTheme.InkSecondary);
            }
            if (_telemetryQuotaLabel is not null)
            {
                _telemetryQuotaLabel.Text = $"定额 {quota} 客 · 成交 {today.TradesCompleted} 笔";
            }
            if (_telemetryRevenueLabel is not null)
            {
                _telemetryRevenueLabel.Text = $"售 {ShopTheme.FormatInflow(today.SalesIncome)} · 支 {ShopTheme.FormatOutflow(todayOut)}";
            }
            if (_telemetryProjectedLabel is not null)
            {
                _telemetryProjectedLabel.Text = ShopTheme.FormatMoney(projected);
                _telemetryProjectedLabel.AddThemeColorOverride("font_color", projected < 0 ? ShopTheme.DangerInk : ShopTheme.PineInk);
            }
        }

        if (full || (changes & SessionChangeKind.Inventory) != 0)
        {
            _invBtn.Count = _session.Economy.GetOccupiedCellCount(st);
            _invBtn.HasNotice = st.CounterItem is not null;
        }

        if (full || (changes & (SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Commissions | SessionChangeKind.Dialogue)) != 0)
        {
            int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
            bool canCraftAny = _session.Commissions
                .GetAvailableRecipes(st, _session.Data)
                .Any(r => _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);
            _commBtn.Count = activeComm;
            _commBtn.HasNotice = canCraftAny || activeComm > 0;
        }

        if (full || (changes & SessionChangeKind.PressAndMail) != 0)
        {
            var mails = _session.PressAndMail.GetAvailableMails(st, _session.Data);
            int unreadPaper = st.Story.ReadPaperDays.Contains(st.Day) ? 0 : 1;
            int unreadMails = mails.Count(m => !st.Story.ReadMailIds.Contains(m.Id) ||
                                               (!string.IsNullOrWhiteSpace(m.AttachedItemId) && !st.Story.ClaimedMailAttachments.Contains(m.Id)));
            int unreadTotal = unreadPaper + unreadMails;
            _paperBtn.Count = unreadTotal;
            _paperBtn.HasNotice = unreadTotal > 0;
        }

        RefreshHudOverlayStates(st);
    }

    private void RefreshHudOverlayStates(GameState st)
    {
        _invBtn.Active = _activeOverlay == OverlayMode.Inventory;
        _commBtn.Active = _activeOverlay == OverlayMode.Commissions;
        _paperBtn.Active = _activeOverlay == OverlayMode.PaperAndMail;
        _paperBtn.Visible = st.Phase != GamePhase.MorningBriefing;
        _ledgerBtn.Active = _activeOverlay == OverlayMode.Ledger;
    }

    private void RollCash(int from, int to)
    {
        _cashTween?.Kill();
        _cashTween = CreateTween();
        _cashTween.TweenMethod(
            Callable.From<float>(t => _cashLabel.Text = ShopTheme.FormatMoney((int)Mathf.Round(from + (to - from) * t))),
            0f, 1f, 0.45f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }
}
