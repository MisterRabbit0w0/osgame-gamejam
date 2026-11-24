using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public enum SaveLoadMode
{
    Save,
    Load
}

public enum SaveLoadContext
{
    Title,
    InGame,
    Ending
}

public partial class SaveLoadView : Control
{
    private enum PendingSlotAction
    {
        None,
        Overwrite,
        LoadInGame,
        Delete
    }

    public event Action<int>? SaveToManualSlotRequested;
    public event Action<string>? LoadFromSlotRequested;
    public event Action<string>? DeleteSlotRequested;
    public event Action? Closed;

    private GameSaveService _saveService = null!;
    private GameSession _session = null!;

    private SaveLoadContext _context = SaveLoadContext.Title;
    private SaveLoadMode _mode = SaveLoadMode.Load;
    private bool _canSave;

    private PanelContainer _card = null!;
    private HBoxContainer _modeTabs = null!;
    private Button _saveTabBtn = null!;
    private Button _loadTabBtn = null!;
    private Label _titleHeading = null!;
    private Label _currentChip = null!;
    private Button _closeBtn = null!;

    private PanelContainer _autoSlotHost = null!;
    private GridContainer _manualGrid = null!;

    private string? _armedSlotId;
    private PendingSlotAction _armedAction;
    private float _armedTimer;

    private string? _flashedSlotId;
    private float _flashTimer;

    public bool IsOpen => Visible;
    public SaveLoadMode CurrentMode => _mode;
    public SaveLoadContext CurrentContext => _context;

    public void Bind(GameSaveService saveService, GameSession session)
    {
        _saveService = saveService;
        _session = session;
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        Visible = false;

        var scrim = new ColorRect { Color = new Color(0.06f, 0.04f, 0.03f, 0.62f) };
        scrim.GuiInput += OnScrimGuiInput;
        AddChild(scrim);
        ShopTheme.FillParent(scrim);

        // Pin card horizontally centered and top-anchored so switching Save/Load tabs never shifts the header
        _card = new PanelContainer
        {
            Name = "SaveLoadCard",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -390,
            OffsetRight = 390,
            OffsetTop = 88,
            CustomMinimumSize = new Vector2(780, 0)
        };
        _card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 26, 20, 22, 26, 1, ShopTheme.RadiusPanel, withShadow: true));
        AddChild(_card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        _card.AddChild(root);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        root.AddChild(header);

        _modeTabs = new HBoxContainer();
        _modeTabs.AddThemeConstantOverride("separation", 6);
        header.AddChild(_modeTabs);

        _saveTabBtn = MakeModeTabButton("SaveModeTabButton", "存档", () => SwitchMode(SaveLoadMode.Save));
        _loadTabBtn = MakeModeTabButton("LoadModeTabButton", "读档", () => SwitchMode(SaveLoadMode.Load));
        _modeTabs.AddChild(_saveTabBtn);
        _modeTabs.AddChild(_loadTabBtn);

        _titleHeading = ShopTheme.MakeHeading("读档", 21, ShopTheme.StageInk);
        header.AddChild(_titleHeading);

        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _currentChip = ShopTheme.MakeLabel("", 13, ShopTheme.StageInkMuted);
        _currentChip.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(_currentChip);

        _closeBtn = new Button
        {
            Name = "SaveLoadCloseButton",
            Text = "关闭",
            CustomMinimumSize = new Vector2(60, 32),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_closeBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        _closeBtn.Pressed += Close;
        header.AddChild(_closeBtn);

        root.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Dedicated Auto-Save Slot Row (shown in Load mode)
        _autoSlotHost = new PanelContainer
        {
            Name = "AutoSaveSlotCard",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 68),
            Visible = false
        };
        root.AddChild(_autoSlotHost);

        // 2x3 Manual Save Slots Grid
        _manualGrid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _manualGrid.AddThemeConstantOverride("h_separation", 12);
        _manualGrid.AddThemeConstantOverride("v_separation", 10);
        root.AddChild(_manualGrid);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        float dt = (float)delta;
        bool needsRefresh = false;

        if (_armedAction != PendingSlotAction.None && _armedTimer > 0f)
        {
            _armedTimer -= dt;
            if (_armedTimer <= 0f)
            {
                ClearArmedAction();
                needsRefresh = true;
            }
        }

        if (_flashedSlotId is not null && _flashTimer > 0f)
        {
            _flashTimer -= dt;
            if (_flashTimer <= 0f)
            {
                _flashedSlotId = null;
                _flashTimer = 0f;
                needsRefresh = true;
            }
        }

        if (needsRefresh)
        {
            Refresh();
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(SaveLoadContext context, SaveLoadMode initialMode, bool canSave = false)
    {
        _context = context;
        _canSave = canSave && context == SaveLoadContext.InGame;
        _mode = _canSave ? initialMode : SaveLoadMode.Load;
        ClearArmedAction();
        ClearFlash();
        Refresh();
        Visible = true;
    }

    public void Close()
    {
        if (!Visible) return;
        ClearArmedAction();
        ClearFlash();
        Visible = false;
        Closed?.Invoke();
    }

    public void NotifySlotSaved(string slotId)
    {
        ClearArmedAction();
        _flashedSlotId = slotId;
        _flashTimer = 1.2f;
        if (Visible)
        {
            Refresh();
        }
    }

    public void Refresh()
    {
        if (_saveService is null || _session is null || _manualGrid is null) return;

        bool showTabs = _canSave;
        _modeTabs.Visible = showTabs;
        _titleHeading.Visible = !showTabs;
        if (showTabs)
        {
            StyleModeTab(_saveTabBtn, active: _mode == SaveLoadMode.Save);
            StyleModeTab(_loadTabBtn, active: _mode == SaveLoadMode.Load);
        }

        if (_context == SaveLoadContext.InGame)
        {
            var st = _session.State;
            _currentChip.Visible = true;
            _currentChip.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 日 · {ShopTheme.FormatMoney(st.Cash)}";
        }
        else
        {
            _currentChip.Visible = false;
        }

        int totalDays = _session.Data.Config.TotalDays;
        var slots = _saveService.ListSlots(totalDays);
        var mostRecent = slots
            .Where(s => s.IsUsable)
            .OrderByDescending(s => s.Metadata!.SavedAtUtc)
            .ThenByDescending(s => !s.IsAutoSave)
            .ThenBy(s => s.SlotIndex)
            .FirstOrDefault();
        var mostRecentId = mostRecent?.SlotId;
        var activeManualId = _context == SaveLoadContext.InGame ? _saveService.ActiveManualSlotId : null;

        var autoSlot = slots.FirstOrDefault(s => s.IsAutoSave);
        _autoSlotHost.Visible = _mode == SaveLoadMode.Load && autoSlot is not null;
        if (_autoSlotHost.Visible && autoSlot is not null)
        {
            BuildAutoSlotContent(autoSlot, isMostRecent: string.Equals(autoSlot.SlotId, mostRecentId, StringComparison.Ordinal));
        }

        ShopTheme.ClearChildrenImmediate(_manualGrid);
        foreach (var slot in slots.Where(s => !s.IsAutoSave))
        {
            bool isActive = string.Equals(slot.SlotId, activeManualId, StringComparison.Ordinal);
            bool isMostRecent = string.Equals(slot.SlotId, mostRecentId, StringComparison.Ordinal);
            _manualGrid.AddChild(BuildManualSlotCard(slot, isActive, isMostRecent));
        }

        _card.Size = new Vector2(780, 0);
    }

    private void SwitchMode(SaveLoadMode target)
    {
        if (_mode == target) return;
        if (target == SaveLoadMode.Save && !_canSave) return;
        _mode = target;
        ClearArmedAction();
        ClearFlash();
        Refresh();
    }

    private void BuildAutoSlotContent(SaveSlotSummary slot, bool isMostRecent)
    {
        ShopTheme.ClearChildrenImmediate(_autoSlotHost);

        bool isFlashed = string.Equals(_flashedSlotId, slot.SlotId, StringComparison.Ordinal);
        Color bg = slot.IsUsable ? ShopTheme.StageSurface : ShopTheme.StageDisabled;
        Color border = (slot.IsUsable && (isMostRecent || isFlashed))
            ? ShopTheme.StageInkBrass
            : (slot.IsCorrupted ? new Color("9A4032") : (slot.IsUsable ? ShopTheme.StageRuleStrong : new Color(0.32f, 0.24f, 0.18f, 0.55f)));

        _autoSlotHost.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(bg, border, 16, 10, 10, 16, 1, ShopTheme.RadiusSmall));

        if (!slot.HasSave)
        {
            var emptyRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            emptyRow.AddThemeConstantOverride("separation", 10);
            _autoSlotHost.AddChild(emptyRow);

            var title = ShopTheme.MakeHeading("自动存档", 14, ShopTheme.StageInkMuted);
            title.VerticalAlignment = VerticalAlignment.Center;
            emptyRow.AddChild(title);

            emptyRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

            var emptyLbl = ShopTheme.MakeLabel("空档位", 13, ShopTheme.StageInkMuted);
            emptyLbl.VerticalAlignment = VerticalAlignment.Center;
            emptyRow.AddChild(emptyLbl);
            return;
        }

        if (slot.IsCorrupted || slot.Metadata is null)
        {
            var corruptRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            corruptRow.AddThemeConstantOverride("separation", 10);
            _autoSlotHost.AddChild(corruptRow);

            var title = ShopTheme.MakeHeading("自动存档", 14, ShopTheme.StageInk);
            title.VerticalAlignment = VerticalAlignment.Center;
            corruptRow.AddChild(title);

            var errLbl = ShopTheme.MakeHeading("存档损坏", 13, new Color("E06B58"));
            errLbl.VerticalAlignment = VerticalAlignment.Center;
            corruptRow.AddChild(errLbl);

            corruptRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            corruptRow.AddChild(MakeDeleteButton(slot, "AutoSaveDeleteButton"));
            return;
        }

        var meta = slot.Metadata;
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        _autoSlotHost.AddChild(col);

        // Top line: 自动存档 [最新]  第 X / 20 日 · 晨间备货       MM-dd HH:mm
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(topRow);

        topRow.AddChild(ShopTheme.MakeHeading("自动存档", 14, ShopTheme.StageInkBrass));
        if (isMostRecent)
        {
            var tag = ShopTheme.MakeHeading("最新", 12, ShopTheme.StageInkBrass);
            tag.VerticalAlignment = VerticalAlignment.Center;
            topRow.AddChild(tag);
        }

        topRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 12));
        topRow.AddChild(ShopTheme.MakeHeading($"第 {meta.Day} / {meta.TotalDays} 日", 14, ShopTheme.StageInk));

        var phaseLbl = ShopTheme.MakeLabel(GameSaveService.FormatPhaseLabel(meta), 13, ShopTheme.StageInkMuted);
        phaseLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        phaseLbl.ClipText = true;
        phaseLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        phaseLbl.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(phaseLbl);

        var timeLbl = ShopTheme.MakeLabel(GameSaveService.FormatTimestamp(meta.SavedAtUtc), 12, ShopTheme.StageInkMuted);
        timeLbl.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(timeLbl);

        // Bottom line: ¥218  货架 8  留念 1       [删除] [读取]
        var botRow = new HBoxContainer();
        botRow.AddThemeConstantOverride("separation", 10);
        col.AddChild(botRow);

        var cashColor = meta.Cash < 0 ? new Color("E06B58") : ShopTheme.StageInkBrass;
        var cashLbl = ShopTheme.MakeHeading(ShopTheme.FormatMoney(meta.Cash), 16, cashColor);
        cashLbl.VerticalAlignment = VerticalAlignment.Center;
        botRow.AddChild(cashLbl);

        var stockLbl = ShopTheme.MakeLabel($"货架 {meta.StockCount}", 12, ShopTheme.StageInkMuted);
        stockLbl.VerticalAlignment = VerticalAlignment.Center;
        botRow.AddChild(stockLbl);

        if (meta.MemorialCount > 0)
        {
            var memLbl = ShopTheme.MakeLabel($"留念 {meta.MemorialCount}", 12, ShopTheme.StageInkMuted);
            memLbl.VerticalAlignment = VerticalAlignment.Center;
            botRow.AddChild(memLbl);
        }

        botRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        botRow.AddChild(MakeDeleteButton(slot, "AutoSaveDeleteButton"));
        botRow.AddChild(MakeLoadButton(slot, "AutoSaveLoadButton"));
    }

    private PanelContainer BuildManualSlotCard(SaveSlotSummary slot, bool isActive, bool isMostRecent)
    {
        bool isFlashed = string.Equals(_flashedSlotId, slot.SlotId, StringComparison.Ordinal);
        bool highlight = slot.IsUsable && (isFlashed || (_mode == SaveLoadMode.Save ? isActive : (isActive || isMostRecent)));

        Color bg = slot.IsUsable ? ShopTheme.StageSurface : ShopTheme.StageDisabled;
        Color border = highlight
            ? ShopTheme.StageInkBrass
            : (slot.IsCorrupted ? new Color("9A4032") : (slot.IsUsable ? ShopTheme.StageRuleStrong : new Color(0.32f, 0.24f, 0.18f, 0.55f)));

        var card = new PanelContainer
        {
            Name = $"ManualSlotCard_{slot.SlotIndex}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 108)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(bg, border, 14, 10, 10, 14, 1, ShopTheme.RadiusSmall));

        var col = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        col.AddThemeConstantOverride("separation", 4);
        card.AddChild(col);

        // Row 1: Slot title + badge + timestamp
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(topRow);

        var titleColor = slot.HasSave ? ShopTheme.StageInk : ShopTheme.StageInkMuted;
        topRow.AddChild(ShopTheme.MakeHeading($"存档 {slot.SlotIndex}", 14, titleColor));

        if (slot.IsUsable)
        {
            string? tagText = isActive ? "当前" : (_mode == SaveLoadMode.Load && isMostRecent ? "最新" : null);
            if (!string.IsNullOrEmpty(tagText))
            {
                var tag = ShopTheme.MakeHeading(tagText, 12, ShopTheme.StageInkBrass);
                tag.VerticalAlignment = VerticalAlignment.Center;
                topRow.AddChild(tag);
            }
        }

        topRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (slot.IsUsable && slot.Metadata is not null)
        {
            var timeLbl = ShopTheme.MakeLabel(GameSaveService.FormatTimestamp(slot.Metadata.SavedAtUtc), 12, ShopTheme.StageInkMuted);
            timeLbl.VerticalAlignment = VerticalAlignment.Center;
            topRow.AddChild(timeLbl);
        }

        // Row 2: Progress summary or empty/corrupt status
        if (slot.IsUsable && slot.Metadata is not null)
        {
            var meta = slot.Metadata;
            var midRow = new HBoxContainer();
            midRow.AddThemeConstantOverride("separation", 8);
            col.AddChild(midRow);

            midRow.AddChild(ShopTheme.MakeHeading($"第 {meta.Day} / {meta.TotalDays} 日", 15, ShopTheme.StageInk));

            var phaseLbl = ShopTheme.MakeLabel(GameSaveService.FormatPhaseLabel(meta), 12, ShopTheme.StageInkMuted);
            phaseLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            phaseLbl.ClipText = true;
            phaseLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            phaseLbl.VerticalAlignment = VerticalAlignment.Center;
            midRow.AddChild(phaseLbl);
        }
        else if (slot.IsCorrupted)
        {
            col.AddChild(ShopTheme.MakeHeading("存档损坏", 13, new Color("E06B58")));
        }
        else
        {
            col.AddChild(ShopTheme.MakeLabel("空档位", 13, ShopTheme.StageInkMuted));
        }

        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        // Row 3: Financial / stock chips + actions
        var botRow = new HBoxContainer();
        botRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(botRow);

        if (slot.IsUsable && slot.Metadata is not null)
        {
            var meta = slot.Metadata;
            var cashColor = meta.Cash < 0 ? new Color("E06B58") : ShopTheme.StageInkBrass;
            var cashLbl = ShopTheme.MakeHeading(ShopTheme.FormatMoney(meta.Cash), 16, cashColor);
            cashLbl.VerticalAlignment = VerticalAlignment.Center;
            botRow.AddChild(cashLbl);

            var stockLbl = ShopTheme.MakeLabel($"货架 {meta.StockCount}", 12, ShopTheme.StageInkMuted);
            stockLbl.VerticalAlignment = VerticalAlignment.Center;
            botRow.AddChild(stockLbl);

            if (meta.MemorialCount > 0)
            {
                var memLbl = ShopTheme.MakeLabel($"留念 {meta.MemorialCount}", 12, ShopTheme.StageInkMuted);
                memLbl.VerticalAlignment = VerticalAlignment.Center;
                botRow.AddChild(memLbl);
            }
        }

        botRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (slot.HasSave || slot.IsCorrupted)
        {
            botRow.AddChild(MakeDeleteButton(slot, $"ManualSlotDeleteButton_{slot.SlotIndex}"));
        }

        if (_mode == SaveLoadMode.Save)
        {
            botRow.AddChild(MakeSaveButton(slot, $"ManualSlotActionButton_{slot.SlotIndex}"));
        }
        else if (slot.IsUsable)
        {
            botRow.AddChild(MakeLoadButton(slot, $"ManualSlotActionButton_{slot.SlotIndex}"));
        }

        return card;
    }

    private Button MakeSaveButton(SaveSlotSummary slot, string name)
    {
        bool isFlashed = string.Equals(_flashedSlotId, slot.SlotId, StringComparison.Ordinal);
        bool isArmed = _armedAction == PendingSlotAction.Overwrite &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        string label = isArmed
            ? "确认覆盖"
            : isFlashed
                ? "已存档"
                : (slot.HasSave || slot.IsCorrupted ? "覆盖" : "存入");

        var btn = new Button
        {
            Name = name,
            Text = label,
            CustomMinimumSize = new Vector2(isArmed ? 78 : 62, 28),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };

        if (isArmed)
        {
            ShopTheme.StyleStampButton(btn, 10, 3, 12);
        }
        else if (isFlashed)
        {
            ShopTheme.StyleStageButton(btn, active: true, padH: 10, padV: 3, fontSize: 12);
        }
        else
        {
            ShopTheme.StyleStageButton(btn, active: false, hasNotice: true, padH: 10, padV: 3, fontSize: 12);
        }

        btn.Pressed += () => OnSaveSlotClicked(slot);
        return btn;
    }

    private Button MakeLoadButton(SaveSlotSummary slot, string name)
    {
        bool isArmed = _armedAction == PendingSlotAction.LoadInGame &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        var btn = new Button
        {
            Name = name,
            Text = isArmed ? "确认读取" : "读取",
            CustomMinimumSize = new Vector2(isArmed ? 78 : 62, 28),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };

        if (isArmed)
        {
            ShopTheme.StyleStampButton(btn, 10, 3, 12);
        }
        else
        {
            ShopTheme.StyleStageButton(btn, active: false, hasNotice: true, padH: 10, padV: 3, fontSize: 12);
        }

        btn.Pressed += () => OnLoadSlotClicked(slot);
        return btn;
    }

    private Button MakeDeleteButton(SaveSlotSummary slot, string name)
    {
        bool isArmed = _armedAction == PendingSlotAction.Delete &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        var btn = new Button
        {
            Name = name,
            Text = isArmed ? "确认删除" : "删除",
            CustomMinimumSize = new Vector2(isArmed ? 78 : 52, 28),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };

        if (isArmed)
        {
            ShopTheme.StyleStampButton(btn, 10, 3, 12);
        }
        else
        {
            ShopTheme.StyleStageButton(btn, active: false, hasNotice: false, padH: 10, padV: 3, fontSize: 12);
        }

        btn.Pressed += () => OnDeleteSlotClicked(slot);
        return btn;
    }

    private void OnSaveSlotClicked(SaveSlotSummary slot)
    {
        if (!_canSave || slot.IsAutoSave) return;

        bool needsConfirm = slot.HasSave || slot.IsCorrupted;
        if (needsConfirm && !IsArmed(slot.SlotId, PendingSlotAction.Overwrite))
        {
            ArmAction(slot.SlotId, PendingSlotAction.Overwrite);
            return;
        }

        ClearArmedAction();
        SaveToManualSlotRequested?.Invoke(slot.SlotIndex);
    }

    private void OnLoadSlotClicked(SaveSlotSummary slot)
    {
        if (!slot.IsUsable) return;

        bool needsConfirm = _context == SaveLoadContext.InGame;
        if (needsConfirm && !IsArmed(slot.SlotId, PendingSlotAction.LoadInGame))
        {
            ArmAction(slot.SlotId, PendingSlotAction.LoadInGame);
            return;
        }

        ClearArmedAction();
        LoadFromSlotRequested?.Invoke(slot.SlotId);
    }

    private void OnDeleteSlotClicked(SaveSlotSummary slot)
    {
        if (!slot.HasSave && !slot.IsCorrupted) return;

        if (!IsArmed(slot.SlotId, PendingSlotAction.Delete))
        {
            ArmAction(slot.SlotId, PendingSlotAction.Delete);
            return;
        }

        ClearArmedAction();
        DeleteSlotRequested?.Invoke(slot.SlotId);
    }

    private bool IsArmed(string slotId, PendingSlotAction action) =>
        _armedAction == action && string.Equals(_armedSlotId, slotId, StringComparison.Ordinal);

    private void ArmAction(string slotId, PendingSlotAction action)
    {
        ClearFlash();
        _armedSlotId = slotId;
        _armedAction = action;
        _armedTimer = 3.0f;
        Refresh();
    }

    private void ClearArmedAction()
    {
        _armedSlotId = null;
        _armedAction = PendingSlotAction.None;
        _armedTimer = 0f;
    }

    private void ClearFlash()
    {
        _flashedSlotId = null;
        _flashTimer = 0f;
    }

    private void OnScrimGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Close();
            AcceptEvent();
        }
    }

    private static Button MakeModeTabButton(string name, string text, Action onPressed)
    {
        var btn = new Button
        {
            Name = name,
            Text = text,
            CustomMinimumSize = new Vector2(88, 32),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        btn.Pressed += onPressed;
        return btn;
    }

    private static void StyleModeTab(Button btn, bool active)
    {
        if (active)
        {
            var activeBg = new Color("35241A");
            var activeHover = new Color("422D20");
            btn.AddThemeFontOverride("font", ShopTheme.FontSemibold);
            btn.AddThemeFontSizeOverride("font_size", 14);
            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(activeBg, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 14, 4, 1));
            btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(activeHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 14, 4, 1));
            btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(activeBg, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 14, 4, 1));
            btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(activeHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 14, 4, 1));
            btn.AddThemeColorOverride("font_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", ShopTheme.StageInk);
        }
        else
        {
            ShopTheme.StyleStageButton(btn, active: false, hasNotice: false, padH: 14, padV: 4, fontSize: 14);
        }
    }
}
