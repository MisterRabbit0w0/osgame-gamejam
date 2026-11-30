using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Top HUD & right-bottom footer buttons
    private Label _dayLabel = null!;
    private ShopClock _clock = null!;
    private Label _cashLabel = null!;
    private Button _commBtn = null!;
    private ColorRect _commDot = null!;
    private Button _settingsBtn = null!;

    // Shrink-wrapped quiet toast
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private Tween? _toastTween;

    private void BuildTopHud()
    {
        var hudBar = new PanelContainer
        {
            Name = "FloatingCash",
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = 154,
            OffsetTop = 20,
            OffsetBottom = 68
        };
        hudBar.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("786149"), 20, 6));
        _uiRoot.AddChild(hudBar);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 14);
        hudBar.AddChild(hbox);

        _dayLabel = ShopTheme.MakeHeading("第 1 / 20 日", 15, ShopTheme.StageInk);
        _dayLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_dayLabel);

        _cashLabel = ShopTheme.MakeHeading("¥150", 18, ShopTheme.StageInkBrass);
        _cashLabel.VerticalAlignment = VerticalAlignment.Center;
        hbox.AddChild(_cashLabel);

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        hbox.AddChild(tools);

        _commBtn = new Button
        {
            Name = "Commissions",
            Text = "委托",
            CustomMinimumSize = new Vector2(88, 28),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_commBtn, padH: 10, padV: 3, fontSize: 13);
        _commBtn.Pressed += () => OpenCommissionsRequested?.Invoke();
        tools.AddChild(_commBtn);

        // Tiny flat signal dot (6x6, no halo, no pulse) shown when a commission is ready to dispatch or claim
        _commDot = new ColorRect
        {
            Color = ShopTheme.StampRed,
            CustomMinimumSize = new Vector2(6, 6),
            Size = new Vector2(6, 6),
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -10,
            OffsetRight = -4,
            OffsetTop = 4,
            OffsetBottom = 10,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _commBtn.AddChild(_commDot);

        _settingsBtn = new Button
        {
            Name = "SettingsButton",
            Text = "设置",
            CustomMinimumSize = new Vector2(58, 28),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_settingsBtn, padH: 10, padV: 3, fontSize: 13);
        _settingsBtn.Pressed += () =>
        {
            DisableAutoSkip();
            OpenSettingsRequested?.Invoke();
        };
        tools.AddChild(_settingsBtn);
    }

    private void ConfigureWoodenHudAndFooter()
    {
        var cabinetHeader = new PanelContainer
        {
            AnchorLeft = 0.67f,
            AnchorRight = 1,
            AnchorTop = 0,
            AnchorBottom = 0.15f
        };
        cabinetHeader.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("AE9272"), 16, 5));
        _uiRoot.AddChild(cabinetHeader);

        var headerRow = new HBoxContainer();
        cabinetHeader.AddChild(headerRow);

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

        var footer = new HBoxContainer
        {
            AnchorLeft = 0.67f,
            AnchorRight = 1,
            AnchorTop = 0.90f,
            AnchorBottom = 1,
            OffsetLeft = 10,
            OffsetRight = -10,
            OffsetBottom = -10
        };
        _uiRoot.AddChild(footer);

        foreach (var button in new[] { _commBtn, _settingsBtn })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            WoodSurface.StyleButton(button, 22);
            button.Reparent(footer);
        }
    }

    private void BuildFloatingToast()
    {
        var toastAnchor = new HBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 20,
            OffsetRight = -20,
            OffsetTop = 50,
            OffsetBottom = 94,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _uiRoot.AddChild(toastAnchor);

        _toastPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _toastPanel.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRule, 12, 6, 6, 12, 1, ShopTheme.RadiusSmall));
        toastAnchor.AddChild(_toastPanel);

        _toastLabel = ShopTheme.MakeLabel("", 13, ShopTheme.StageInk);
        _toastLabel.MouseFilter = MouseFilterEnum.Ignore;
        _toastPanel.AddChild(_toastLabel);
    }

    private void OnNotificationRaised(SessionNotification notification)
    {
        if (!IsInsideTree() || _toastPanel is null || string.IsNullOrWhiteSpace(notification.Text)) return;
        if (notification.Kind == SessionNotificationKind.MailDelivered) return;
        if (notification.Kind == SessionNotificationKind.TradeDeclined)
        {
            Sfx.Play("paper", -10f);
        }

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
            _dayLabel.Text = $"第 {st.Day:00} 天";
            int periodServed = st.Period == DayPeriod.Afternoon ? st.AfternoonServed : st.ForenoonServed;
            int periodQuota = st.Period == DayPeriod.Afternoon ? st.AfternoonQuota : st.ForenoonQuota;
            _clock.SetTime(st.Period, st.Moment, periodServed, periodQuota);
        }

        if (full || (changes & SessionChangeKind.Economy) != 0)
        {
            int util = _session.Data.Config.DailyUtilityCost;
            _cashLabel.Text = ShopTheme.FormatMoney(st.Cash);
            _cashLabel.AddThemeColorOverride("font_color", st.Cash < util ? new Color("E06B58") : ShopTheme.StageInkBrass);
        }

        if (full || (changes & (SessionChangeKind.Economy | SessionChangeKind.Inventory | SessionChangeKind.Commissions | SessionChangeKind.Dialogue)) != 0)
        {
            int activeComm = st.ActiveCommissions.Count(c => !c.Claimed);
            bool canCraftAny = _session.Commissions
                .GetAvailableRecipes(st, _session.Data)
                .Any(r => _session.Commissions.CanStartCommission(st, _session.Data, r.Id).Success);
            bool hasReadyComm = _session.GetReadyToClaimCommissions().Count > 0;

            bool canOperateComm = _session.CanManageInventory;
            _commBtn.Text = activeComm > 0 ? $"委托 {activeComm}" : "委托";
            _commDot.Visible = canOperateComm && (canCraftAny || hasReadyComm);
            ShopTheme.StyleStageButton(_commBtn, hasNotice: canOperateComm && (canCraftAny || activeComm > 0), padH: 10, padV: 3, fontSize: 13);
            WoodSurface.StyleButton(_commBtn, 22);
        }
    }
}
