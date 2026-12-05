using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public enum OverlayMode
{
    None,
    Commissions,
    PaperAndMail,
    Backlog,
    Settlement,
    CounterLeaveConfirm,
    Newspaper,
    Letters
}

public partial class OverlaysView : Control
{
    private static readonly Vector2 SheetModalSize = new(920, 500);
    private const int SheetPadH = 32;
    private const int SheetPadV = 24;
    private const int SheetHeaderHeight = 34;

    public event Action? Opened;
    public event Action? Closed;

    private GameSession _session = null!;
    private DialogueHistory? _history;
    private OverlayMode _mode = OverlayMode.None;

    private ColorRect _scrim = null!;
    private PanelContainer _modalCard = null!;
    private HBoxContainer _headerBar = null!;
    private Label _titleLabel = null!;
    private Label _quotaLabel = null!;
    private Label _cashChipLabel = null!;
    private ShopIcons.VectorIconButton _closeBtn = null!;
    private PaperInkLine _headerRule = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _contentBox = null!;
    private VBoxContainer _staticBox = null!;
    private VBoxContainer _footerBox = null!;
    private string? _armedCommissionRecipeId;
    private float _armedCommissionTimer;
    private string _confirmActionText = "仍要打烊";
    private string _confirmBodyContext = "打烊后";
    private Action? _onCounterLeaveConfirmed;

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
            CustomMinimumSize = SheetModalSize
        };
        center.AddChild(_modalCard);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        _modalCard.AddChild(vbox);

        _headerBar = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, SheetHeaderHeight)
        };
        _headerBar.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(_headerBar);

        _titleLabel = ShopTheme.MakeHeading("", 21, ShopTheme.Ink);
        _titleLabel.VerticalAlignment = VerticalAlignment.Center;
        _headerBar.AddChild(_titleLabel);

        _quotaLabel = ShopTheme.MakeLabel("", 14, ShopTheme.InkMuted);
        _quotaLabel.Name = "CommissionQuotaLabel";
        _quotaLabel.VerticalAlignment = VerticalAlignment.Center;
        _quotaLabel.Visible = false;
        _headerBar.AddChild(_quotaLabel);

        _headerBar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _cashChipLabel = ShopTheme.MakeHeading("", 16, ShopTheme.Ink);
        _cashChipLabel.VerticalAlignment = VerticalAlignment.Center;
        _headerBar.AddChild(_cashChipLabel);

        _closeBtn = ShopIcons.IconButton(
            ShopIconKind.Close,
            "OverlayCloseButton",
            "关闭",
            darkSurface: false,
            useStagePalette: false,
            width: 32f,
            height: 32f);
        _closeBtn.IconSize = 17f;
        _closeBtn.CustomMinimumSize = new Vector2(32, 32);
        _closeBtn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _closeBtn.Pressed += Close;
        _headerBar.AddChild(_closeBtn);

        _headerRule = new PaperInkLine
        {
            Name = "OverlayHeaderRule"
        };
        vbox.AddChild(_headerRule);

        _scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        StylePaperScrollBar(_scroll.GetVScrollBar());
        vbox.AddChild(_scroll);

        var scrollPad = new MarginContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        scrollPad.AddThemeConstantOverride("margin_right", 10);
        scrollPad.AddThemeConstantOverride("margin_bottom", 6);
        _scroll.AddChild(scrollPad);

        _contentBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _contentBox.AddThemeConstantOverride("separation", 8);
        scrollPad.AddChild(_contentBox);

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

    public void OpenCounterLeaveConfirm(string confirmActionText, string bodyContext, Action onConfirmed)
    {
        _confirmActionText = string.IsNullOrWhiteSpace(confirmActionText) ? "仍要打烊" : confirmActionText;
        _confirmBodyContext = string.IsNullOrWhiteSpace(bodyContext) ? "打烊后" : bodyContext;
        _onCounterLeaveConfirmed = onConfirmed;
        Sfx.Play(SfxId.UiArm);
        Open(OverlayMode.CounterLeaveConfirm);
    }

    public void Close()
    {
        if (_mode == OverlayMode.Settlement) return;
        if (!Visible && _mode == OverlayMode.None) return;
        ClearCommissionConfirmation();
        _onCounterLeaveConfirmed = null;
        _mode = OverlayMode.None;
        Visible = false;
        Sfx.Play(SfxId.UiClick);
        Closed?.Invoke();
    }

    public void ForceClose()
    {
        bool wasOpen = Visible || _mode != OverlayMode.None;
        ClearCommissionConfirmation();
        _onCounterLeaveConfirmed = null;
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

    public void Refresh()
    {
        if (!Visible || _session is null) return;

        ShopTheme.ClearChildrenImmediate(_contentBox);
        ShopTheme.ClearChildrenImmediate(_staticBox);
        ShopTheme.ClearChildrenImmediate(_footerBox);

        bool isSettlement = _mode == OverlayMode.Settlement;
        bool isCompactDialog = isSettlement || _mode == OverlayMode.CounterLeaveConfirm;
        _scroll.Visible = !isCompactDialog;
        _staticBox.Visible = isCompactDialog;
        _footerBox.Visible = isCompactDialog;

        if (isCompactDialog)
        {
            _modalCard.CustomMinimumSize = new Vector2(isSettlement ? 540 : 480, 0);
            _modalCard.ResetSize();
            var paper = TornPaperTooltip.CreateStyle();
            paper.ContentMarginLeft = 28;
            paper.ContentMarginRight = 28;
            paper.ContentMarginTop = 24;
            paper.ContentMarginBottom = 24;
            _modalCard.AddThemeStyleboxOverride("panel", paper);
        }
        else
        {
            _modalCard.CustomMinimumSize = SheetModalSize;
            _modalCard.Size = SheetModalSize;
            var paper = TornPaperTooltip.CreateStyle();
            paper.ContentMarginLeft = SheetPadH;
            paper.ContentMarginRight = SheetPadH;
            paper.ContentMarginTop = SheetPadV;
            paper.ContentMarginBottom = SheetPadV;
            _modalCard.AddThemeStyleboxOverride("panel", paper);
        }

        _headerBar.CustomMinimumSize = new Vector2(0, isCompactDialog ? 0 : SheetHeaderHeight);
        _headerRule.Visible = !isCompactDialog;
        _closeBtn.Visible = !isCompactDialog;
        _cashChipLabel.Visible = _mode == OverlayMode.Commissions;
        _cashChipLabel.Text = $"现金  {ShopTheme.FormatMoney(_session.State.Cash)}";
        _cashChipLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);

        switch (_mode)
        {
            case OverlayMode.Commissions:
            {
                int todayUsed = _session.Commissions.GetTodayDispatchedCount(_session.State);
                int dailyLimit = _session.Commissions.GetDailyLimit(_session.Data);
                _titleLabel.Text = "委托";
                _titleLabel.AddThemeFontOverride("font", ShopTheme.FontSemibold);
                _titleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                _quotaLabel.Visible = true;
                _quotaLabel.Text = $"今日 {todayUsed}/{dailyLimit}";
                _quotaLabel.AddThemeColorOverride("font_color", todayUsed >= dailyLimit ? ShopTheme.StampRed : ShopTheme.InkMuted);
                RenderCommissions();
                break;
            }
            case OverlayMode.Backlog:
            {
                int entryCount = _history?.Entries.Count ?? 0;
                _titleLabel.Text = "对话记录";
                _titleLabel.AddThemeFontOverride("font", ShopTheme.FontSemibold);
                _titleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                _quotaLabel.Visible = entryCount > 0;
                _quotaLabel.Text = entryCount > 0 ? $"共 {entryCount} 条" : string.Empty;
                _quotaLabel.AddThemeColorOverride("font_color", ShopTheme.InkMuted);
                RenderBacklog();
                break;
            }
            case OverlayMode.Settlement:
                _quotaLabel.Visible = false;
                _titleLabel.Text = $"第 {_session.State.Day} 日 打烊结算";
                _titleLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
                _titleLabel.AddThemeColorOverride("font_color", ShopTheme.Ink);
                RenderSettlement();
                break;
            case OverlayMode.CounterLeaveConfirm:
                _quotaLabel.Visible = false;
                _titleLabel.Text = "柜台未收";
                _titleLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
                _titleLabel.AddThemeColorOverride("font_color", ShopTheme.DangerInk);
                RenderCounterLeaveConfirm();
                break;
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
            _contentBox.AddChild(MakeSectionTitle("在途委托"));
            var activeList = MakeSectionList();
            _contentBox.AddChild(activeList);

            for (int i = 0; i < active.Count; i++)
            {
                var c = active[i];
                var recipe = _session.Data.GetCommission(c.RecipeId);
                var remain = Math.Max(0, c.DueDay - st.Day);
                var outId = recipe?.OutputItemId ?? string.Empty;
                var outItem = string.IsNullOrEmpty(outId) ? null : _session.Data.GetItem(outId);
                var outQty = Math.Max(1, recipe?.OutputQuantity ?? 1);
                var displayName = outItem?.Name ?? recipe?.Title ?? c.RecipeId;
                if (outQty > 1)
                {
                    displayName = $"{displayName} ×{outQty}";
                }

                var activeRow = MakePaperRow(includeBottomRule: i < active.Count - 1, padV: 7);
                activeList.AddChild(activeRow);

                var hbox = new HBoxContainer();
                hbox.AddThemeConstantOverride("separation", 14);
                activeRow.AddChild(hbox);

                if (outItem is not null)
                {
                    hbox.AddChild(new PaperItemCutout(outItem.Id, outItem.Name, 36));
                }

                var titleLbl = ShopTheme.MakeHeading(displayName, 15, ShopTheme.Ink);
                titleLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                titleLbl.VerticalAlignment = VerticalAlignment.Center;
                hbox.AddChild(titleLbl);

                var craftsmanLbl = ShopTheme.MakeLabel(recipe?.CraftsmanName ?? "", 13, ShopTheme.InkMuted);
                craftsmanLbl.VerticalAlignment = VerticalAlignment.Center;
                hbox.AddChild(craftsmanLbl);

                if (remain == 0)
                {
                    var claim = new Button
                    {
                        Name = $"CommissionClaimButton_{c.InstanceId}",
                        Text = canManage ? "领取" : "已打烊",
                        Disabled = !canManage,
                        CustomMinimumSize = new Vector2(96, 32),
                        SizeFlagsVertical = SizeFlags.ShrinkCenter,
                        FocusMode = FocusModeEnum.None,
                        MouseDefaultCursorShape = canManage ? CursorShape.PointingHand : CursorShape.Arrow
                    };
                    if (canManage)
                    {
                        StylePaperActionButton(claim, armed: false);
                    }
                    else
                    {
                        StylePaperStatusButton(claim, ShopTheme.InkMuted);
                    }
                    var instanceId = c.InstanceId;
                    claim.Pressed += () => _session.ClaimCommission(instanceId);
                    hbox.AddChild(claim);
                }
                else
                {
                    var dueLbl = ShopTheme.MakeHeading($"第 {c.DueDay} 日交货 · 剩 {remain} 日", 13, ShopTheme.PineInk);
                    dueLbl.VerticalAlignment = VerticalAlignment.Center;
                    hbox.AddChild(dueLbl);
                }
            }

            _contentBox.AddChild(new PaperInkLine());
            _contentBox.AddChild(MakeSectionTitle("可派委托"));
        }

        var recipes = _session.Commissions.GetAvailableRecipes(st, _session.Data);
        if (recipes.Count == 0)
        {
            _contentBox.AddChild(MakeEmptyState("暂无可派委托。"));
            return;
        }

        var recipeList = MakeSectionList();
        _contentBox.AddChild(recipeList);

        for (int i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i];
            var check = _session.Commissions.CanStartCommission(st, _session.Data, recipe.Id);
            var outItem = _session.Data.GetItem(recipe.OutputItemId);
            var outName = outItem?.Name ?? recipe.Title;
            var outQty = Math.Max(1, recipe.OutputQuantity);
            var displayName = outQty > 1 ? $"{outName} ×{outQty}" : outName;

            var rowContainer = MakePaperRow(includeBottomRule: i < recipes.Count - 1, padV: 10);
            recipeList.AddChild(rowContainer);

            var mainRow = new HBoxContainer();
            mainRow.AddThemeConstantOverride("separation", 18);
            rowContainer.AddChild(mainRow);

            mainRow.AddChild(new PaperItemCutout(recipe.OutputItemId, outName, 48));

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

            headerLine.AddChild(ShopTheme.MakeHeading(displayName, 17, ShopTheme.Ink));
            var meta = ShopTheme.MakeLabel(
                $"售 ¥{outItem?.SellPrice ?? 0}  ·  工期 {recipe.LeadDays} 日  ·  {recipe.CraftsmanName}",
                13,
                ShopTheme.InkSecondary);
            meta.VerticalAlignment = VerticalAlignment.Bottom;
            meta.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            meta.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            headerLine.AddChild(meta);

            var desc = ShopTheme.MakeLabel(recipe.Description, 13, ShopTheme.InkMuted);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            leftCol.AddChild(desc);

            mainRow.AddChild(ShopTheme.MakeVRule(ShopTheme.PaperRule, 42));

            var reqCol = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(204, 0),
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
                CustomMinimumSize = new Vector2(114, 34),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = canDispatch ? CursorShape.PointingHand : CursorShape.Arrow
            };
            if (canDispatch)
            {
                StylePaperActionButton(btn, armed: isArmed);
            }
            else
            {
                var statusColor = canManage && check.UnavailableKind == CommissionUnavailableKind.DailyRecipeLimitReached
                    ? ShopTheme.PineInk
                    : ShopTheme.InkMuted;
                StylePaperStatusButton(btn, statusColor);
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

    private void RenderBacklog()
    {
        if (_history is null || _history.Entries.Count == 0)
        {
            _contentBox.AddChild(MakeEmptyState("暂无对话记录。"));
            return;
        }

        int lastDay = -1;
        VBoxContainer? currentDayList = null;
        for (int i = 0; i < _history.Entries.Count; i++)
        {
            var entry = _history.Entries[i];
            if (entry.Day != lastDay)
            {
                if (lastDay != -1)
                {
                    _contentBox.AddChild(new PaperInkLine());
                }
                _contentBox.AddChild(MakeSectionTitle($"第 {entry.Day} 日"));
                currentDayList = MakeSectionList();
                _contentBox.AddChild(currentDayList);
                lastDay = entry.Day;
            }

            bool isLastInDay = i + 1 >= _history.Entries.Count || _history.Entries[i + 1].Day != entry.Day;
            var rowWrap = MakePaperRow(includeBottomRule: !isLastInDay, padV: 10);
            currentDayList!.AddChild(rowWrap);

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
            var txt = ShopTheme.MakeLabel(entry.Text, 15, txtColor, ShopTheme.FontNarrative);
            txt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            txt.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            txt.AddThemeConstantOverride("line_spacing", 3);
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
            CustomMinimumSize = new Vector2(0, 42),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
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

    private void RenderCounterLeaveConfirm()
    {
        var counterItemIds = _session.Economy.GetCounterItemIds(_session.State, _session.Data);
        var counterNames = counterItemIds
            .Select(id => _session.Data.GetItem(id)?.Name ?? id)
            .ToList();
        var summary = GameSession.FormatItemNameSummary(counterNames, wrapQuotes: true);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 12);
        _staticBox.AddChild(body);
        body.AddChild(new PaperInkLine());

        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        body.AddChild(flow);

        foreach (var grp in counterItemIds.GroupBy(id => id, StringComparer.Ordinal))
        {
            var def = _session.Data.GetItem(grp.Key);
            var name = def?.Name ?? grp.Key;
            int count = grp.Count();

            var chip = new PanelContainer();
            chip.AddThemeStyleboxOverride(
                "panel",
                ShopTheme.MakeBox(ShopTheme.PaperSubtle, ShopTheme.PaperRuleStrong, ShopTheme.RadiusSmall, 8, 5, 1));
            flow.AddChild(chip);

            var chipRow = new HBoxContainer();
            chipRow.AddThemeConstantOverride("separation", 6);
            chip.AddChild(chipRow);

            chipRow.AddChild(new PaperItemCutout(grp.Key, name, 28));

            var labelText = count > 1 ? $"{name} ×{count}" : name;
            var nameLbl = ShopTheme.MakeHeading(labelText, 13, ShopTheme.Ink);
            nameLbl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            chipRow.AddChild(nameLbl);
        }

        var msg = ShopTheme.MakeLabel(
            $"柜台上的{summary}尚未收起，{_confirmBodyContext}夜里会被狗偷走并消失。",
            15,
            ShopTheme.DangerInk,
            ShopTheme.FontNarrative);
        msg.Name = "CounterLeaveConfirmMessage";
        msg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        msg.AddThemeConstantOverride("line_spacing", 3);
        body.AddChild(msg);
        body.AddChild(new PaperInkLine());

        var btnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        btnRow.AddThemeConstantOverride("separation", 12);
        _footerBox.AddChild(btnRow);

        var cancelBtn = new Button
        {
            Name = "CounterLeaveCancelButton",
            Text = "返回收起",
            CustomMinimumSize = new Vector2(0, 40),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        ShopTheme.StylePaperButton(cancelBtn, 14, 8, 15);
        cancelBtn.Pressed += Close;
        btnRow.AddChild(cancelBtn);

        var confirmBtn = new Button
        {
            Name = "CounterLeaveConfirmButton",
            Text = _confirmActionText,
            CustomMinimumSize = new Vector2(0, 40),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        ShopTheme.StyleStampButton(confirmBtn, 14, 8, 15);
        confirmBtn.Pressed += () =>
        {
            var action = _onCounterLeaveConfirmed;
            ForceClose();
            action?.Invoke();
        };
        btnRow.AddChild(confirmBtn);
    }

    private static Label MakeSectionTitle(string text) =>
        ShopTheme.MakeHeading(text, 14, ShopTheme.InkSecondary);

    private static VBoxContainer MakeSectionList()
    {
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 0);
        return list;
    }

    private static Label MakeEmptyState(string text) =>
        ShopTheme.MakeLabel(text, 15, ShopTheme.InkMuted);

    private static void StylePaperScrollBar(VScrollBar bar)
    {
        bar.CustomMinimumSize = new Vector2(6, 0);
        var track = new StyleBoxEmpty
        {
            ContentMarginLeft = 3,
            ContentMarginRight = 3
        };
        bar.AddThemeStyleboxOverride("scroll", track);
        bar.AddThemeStyleboxOverride("scroll_focus", track);
        bar.AddThemeStyleboxOverride("grabber", ShopTheme.MakeBox(new Color(ShopTheme.PaperRuleStrong, 0.50f), Colors.Transparent, 2, 0, 0, 0));
        bar.AddThemeStyleboxOverride("grabber_highlight", ShopTheme.MakeBox(ShopTheme.InkMuted, Colors.Transparent, 2, 0, 0, 0));
        bar.AddThemeStyleboxOverride("grabber_pressed", ShopTheme.MakeBox(ShopTheme.InkSecondary, Colors.Transparent, 2, 0, 0, 0));
    }

    private static PanelContainer MakePaperRow(bool includeBottomRule, int padV = 10)
    {
        var row = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakeBottomBorderBox(
                Colors.Transparent,
                includeBottomRule ? ShopTheme.PaperRule : Colors.Transparent,
                2,
                padV,
                includeBottomRule ? 1 : 0));
        return row;
    }

    private static void StylePaperActionButton(Button btn, bool armed)
    {
        btn.AddThemeFontOverride("font", ShopTheme.FontSemibold);
        btn.AddThemeFontSizeOverride("font_size", 14);
        if (armed)
        {
            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(ShopTheme.StampRed, Colors.Transparent, ShopTheme.RadiusSmall, 10, 6, 0));
            btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(ShopTheme.StampRedHover, Colors.Transparent, ShopTheme.RadiusSmall, 10, 6, 0));
            btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(ShopTheme.StampRedPressed, Colors.Transparent, ShopTheme.RadiusSmall, 10, 6, 0));
            btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(ShopTheme.StampRedHover, Colors.Transparent, ShopTheme.RadiusSmall, 10, 6, 0));
            btn.AddThemeColorOverride("font_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
            btn.AddThemeColorOverride("font_focus_color", ShopTheme.StageInk);
            return;
        }

        btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBottomBorderBox(Colors.Transparent, new Color(ShopTheme.StampRed, 0.55f), 10, 6, 2));
        btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBottomBorderBox(ShopTheme.PaperHover, ShopTheme.StampRed, 10, 6, 2));
        btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBottomBorderBox(ShopTheme.PaperRule, ShopTheme.StampRedPressed, 10, 6, 2));
        btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBottomBorderBox(ShopTheme.PaperHover, ShopTheme.StampRed, 10, 6, 2));
        btn.AddThemeColorOverride("font_color", ShopTheme.StampRed);
        btn.AddThemeColorOverride("font_hover_color", ShopTheme.StampRedPressed);
        btn.AddThemeColorOverride("font_pressed_color", ShopTheme.StampRedPressed);
        btn.AddThemeColorOverride("font_hover_pressed_color", ShopTheme.StampRedPressed);
        btn.AddThemeColorOverride("font_focus_color", ShopTheme.StampRedPressed);
    }

    private static void StylePaperStatusButton(Button btn, Color textColor)
    {
        btn.AddThemeFontOverride("font", ShopTheme.FontRegular);
        btn.AddThemeFontSizeOverride("font_size", 13);
        var empty = ShopTheme.MakeBox(Colors.Transparent, Colors.Transparent, 0, 10, 6, 0);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            btn.AddThemeStyleboxOverride(state, empty);
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_disabled_color" })
        {
            btn.AddThemeColorOverride(state, textColor);
        }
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

    private sealed partial class PaperItemCutout : Control
    {
        private readonly string _itemId;
        private readonly string _fallbackName;

        public PaperItemCutout(string itemId, string fallbackName, int size)
        {
            _itemId = itemId;
            _fallbackName = fallbackName;
            CustomMinimumSize = new Vector2(size, size);
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            TooltipText = ShopTheme.ItemTooltip(itemId, fallbackName);
        }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size).Grow(-2f);
            if (!string.IsNullOrEmpty(_itemId) && AssetCatalog.GetItemIcon(_itemId) is not null)
            {
                StorageBoard.PaintItem(this, _itemId, rect, rotated: false, alpha: 1f);
                return;
            }

            var glyph = string.IsNullOrEmpty(_fallbackName) ? "物" : _fallbackName[..1];
            DrawString(
                ShopTheme.FontSemibold,
                new Vector2(0, Size.Y * 0.66f),
                glyph,
                HorizontalAlignment.Center,
                Size.X,
                Math.Max(14, (int)(Size.X * 0.48f)),
                ShopTheme.InkSecondary);
        }
    }
}
