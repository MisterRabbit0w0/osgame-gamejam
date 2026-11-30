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

    private sealed class SlotVisualRefs
    {
        public required SaveSlotSummary Slot { get; init; }
        public required PanelContainer Card { get; init; }
        public required bool IsActive { get; init; }
        public required bool IsMostRecent { get; init; }
        public required bool IsAutoCard { get; init; }
        public ShopIcons.IconActionButton? SaveButton { get; set; }
        public ShopIcons.IconActionButton? LoadButton { get; set; }
        public ShopIcons.IconActionButton? DeleteButton { get; set; }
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
    private ShopIcons.IconActionButton _saveTabBtn = null!;
    private ShopIcons.IconActionButton _loadTabBtn = null!;
    private Label _titleHeading = null!;
    private Label _currentChip = null!;
    private ShopIcons.VectorIconButton _closeBtn = null!;

    private PanelContainer _autoSlotHost = null!;
    private GridContainer _manualGrid = null!;

    private IReadOnlyList<SaveSlotSummary> _cachedSlots = Array.Empty<SaveSlotSummary>();
    private readonly Dictionary<string, SlotVisualRefs> _slotVisuals = new(StringComparer.Ordinal);

    private string? _armedSlotId;
    private PendingSlotAction _armedAction;
    private float _armedTimer;

    private string? _flashedSlotId;
    private float _flashTimer;

    public bool IsOpen => Visible;
#if DEBUG
    internal SaveLoadMode CurrentMode => _mode;
    internal SaveLoadContext CurrentContext => _context;
#endif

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

        _saveTabBtn = MakeModeTabButton("SaveModeTabButton", ShopIconKind.SaveDisk, "存档", () => SwitchMode(SaveLoadMode.Save));
        _loadTabBtn = MakeModeTabButton("LoadModeTabButton", ShopIconKind.Load, "读档", () => SwitchMode(SaveLoadMode.Load));
        _modeTabs.AddChild(_saveTabBtn);
        _modeTabs.AddChild(_loadTabBtn);

        _titleHeading = ShopTheme.MakeHeading("读档", 20, ShopTheme.StageInk);
        header.AddChild(_titleHeading);

        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _currentChip = ShopTheme.MakeLabel("", 14, ShopTheme.StageInkMuted);
        _currentChip.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(_currentChip);

        _closeBtn = ShopIcons.IconButton(ShopIconKind.Close, "SaveLoadCloseButton", "关闭", useStagePalette: true, width: 36f, height: 32f);
        _closeBtn.HasNotice = true;
        _closeBtn.Pressed += CloseWithSfx;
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
        bool stateChanged = false;

        if (_armedAction != PendingSlotAction.None && _armedTimer > 0f)
        {
            _armedTimer -= dt;
            if (_armedTimer <= 0f)
            {
                ClearArmedAction();
                stateChanged = true;
            }
        }

        if (_flashedSlotId is not null && _flashTimer > 0f)
        {
            _flashTimer -= dt;
            if (_flashTimer <= 0f)
            {
                _flashedSlotId = null;
                _flashTimer = 0f;
                stateChanged = true;
            }
        }

        if (stateChanged)
        {
            UpdateActionButtonStates();
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            CloseWithSfx();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            CloseWithSfx();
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
        Refresh(reloadSlots: true);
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

    private void CloseWithSfx()
    {
        if (!Visible) return;
        Sfx.Play(SfxId.UiClick);
        Close();
    }

    public void NotifySlotSaved(string slotId)
    {
        ClearArmedAction();
        _flashedSlotId = slotId;
        _flashTimer = 1.2f;
        if (Visible)
        {
            Refresh(reloadSlots: true);
        }
    }

    public void Refresh(bool reloadSlots = true)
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
            _currentChip.Text = $"第 {st.Day} / {_session.Data.Config.TotalDays} 日  {ShopTheme.FormatMoney(st.Cash)}";
        }
        else
        {
            _currentChip.Visible = false;
        }

        int totalDays = _session.Data.Config.TotalDays;
        if (reloadSlots || _cachedSlots.Count == 0)
        {
            _cachedSlots = _saveService.ListSlots(totalDays);
        }

        var slots = _cachedSlots;
        var mostRecent = slots
            .Where(s => s.IsUsable)
            .OrderByDescending(s => s.Metadata!.SavedAtUtc)
            .ThenByDescending(s => !s.IsAutoSave)
            .ThenBy(s => s.SlotIndex)
            .FirstOrDefault();
        var mostRecentId = mostRecent?.SlotId;
        var activeManualId = _context == SaveLoadContext.InGame ? _saveService.ActiveManualSlotId : null;

        _slotVisuals.Clear();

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
        Sfx.Play(SfxId.UiClick);
        Refresh(reloadSlots: false);
    }

    private void UpdateActionButtonStates()
    {
        if (_slotVisuals.Count == 0) return;

        foreach (var visual in _slotVisuals.Values)
        {
            ApplyCardBorderStyle(visual);

            if (visual.SaveButton is { } saveBtn && IsInstanceValid(saveBtn))
            {
                StyleSaveButton(saveBtn, visual.Slot);
            }
            if (visual.LoadButton is { } loadBtn && IsInstanceValid(loadBtn))
            {
                StyleLoadButton(loadBtn, visual.Slot);
            }
            if (visual.DeleteButton is { } delBtn && IsInstanceValid(delBtn))
            {
                StyleDeleteButton(delBtn, visual.Slot);
            }
        }
    }

    private void ApplyCardBorderStyle(SlotVisualRefs visual)
    {
        if (!IsInstanceValid(visual.Card)) return;
        var slot = visual.Slot;
        bool isFlashed = string.Equals(_flashedSlotId, slot.SlotId, StringComparison.Ordinal);
        bool highlight = visual.IsAutoCard
            ? slot.IsUsable && (visual.IsMostRecent || isFlashed)
            : slot.IsUsable && (isFlashed || (_mode == SaveLoadMode.Save ? visual.IsActive : (visual.IsActive || visual.IsMostRecent)));

        Color bg = slot.IsUsable ? ShopTheme.StageSurface : ShopTheme.StageDisabled;
        Color border = highlight
            ? ShopTheme.StageInkBrass
            : (slot.IsCorrupted ? new Color("9A4032") : (slot.IsUsable ? ShopTheme.StageRuleStrong : new Color(0.32f, 0.24f, 0.18f, 0.55f)));

        int padH = visual.IsAutoCard ? 16 : 14;
        visual.Card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(bg, border, padH, 10, 10, padH, 1, ShopTheme.RadiusSmall));
    }

    private void BuildAutoSlotContent(SaveSlotSummary slot, bool isMostRecent)
    {
        ShopTheme.ClearChildrenImmediate(_autoSlotHost);

        var visual = new SlotVisualRefs
        {
            Slot = slot,
            Card = _autoSlotHost,
            IsActive = false,
            IsMostRecent = isMostRecent,
            IsAutoCard = true
        };
        _slotVisuals[slot.SlotId] = visual;
        ApplyCardBorderStyle(visual);

        if (!slot.HasSave)
        {
            var emptyRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            emptyRow.AddThemeConstantOverride("separation", 10);
            _autoSlotHost.AddChild(emptyRow);

            var title = ShopTheme.MakeHeading("自动存档", 14, ShopTheme.StageInkMuted);
            title.VerticalAlignment = VerticalAlignment.Center;
            emptyRow.AddChild(title);

            emptyRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

            var emptyLbl = ShopTheme.MakeLabel("空档位", 14, ShopTheme.StageInkMuted);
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

            var errLbl = ShopTheme.MakeHeading(slot.IsIncompatibleVersion ? "版本不兼容" : "存档损坏", 14, ShopTheme.DangerInk);
            errLbl.VerticalAlignment = VerticalAlignment.Center;
            corruptRow.AddChild(errLbl);

            corruptRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var delBtn = MakeDeleteButton(slot, "AutoSaveDeleteButton");
            visual.DeleteButton = delBtn;
            corruptRow.AddChild(delBtn);
            return;
        }

        var meta = slot.Metadata;
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        _autoSlotHost.AddChild(col);

        // Top line: 自动存档 [最新]  第 X / 20 日  清晨       MM-dd HH:mm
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

        var phaseLbl = ShopTheme.MakeLabel(GameSaveService.FormatPhaseLabel(meta), 14, ShopTheme.StageInkMuted);
        phaseLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        phaseLbl.ClipText = true;
        phaseLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        phaseLbl.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(phaseLbl);

        var timeLbl = ShopTheme.MakeLabel(GameSaveService.FormatTimestamp(meta.SavedAtUtc), 12, ShopTheme.StageInkMuted);
        timeLbl.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(timeLbl);

        // Bottom line: ¥218  [Warehouse] 8  [Memorial] 1       [删除] [读取]
        var botRow = new HBoxContainer();
        botRow.AddThemeConstantOverride("separation", 10);
        col.AddChild(botRow);

        var cashColor = meta.Cash < 0 ? ShopTheme.DangerInk : ShopTheme.StageInkBrass;
        var cashLbl = ShopTheme.MakeHeading(ShopTheme.FormatMoney(meta.Cash), 16, cashColor);
        cashLbl.VerticalAlignment = VerticalAlignment.Center;
        botRow.AddChild(cashLbl);

        var (stockChip, _, _) = ShopIcons.IconMetricChip(
            ShopIconKind.Warehouse,
            meta.StockCount.ToString(),
            fontSize: 12,
            iconColor: ShopTheme.StageInkMuted,
            textColor: ShopTheme.StageInkMuted,
            iconSize: 14f,
            tooltip: $"仓库 {meta.StockCount}");
        botRow.AddChild(stockChip);

        if (meta.MemorialCount > 0)
        {
            var (memChip, _, _) = ShopIcons.IconMetricChip(
                ShopIconKind.Memorial,
                meta.MemorialCount.ToString(),
                fontSize: 12,
                iconColor: ShopTheme.StageInkMuted,
                textColor: ShopTheme.StageInkMuted,
                iconSize: 14f,
                tooltip: $"留念库 {meta.MemorialCount}");
            botRow.AddChild(memChip);
        }

        botRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        var autoDeleteBtn = MakeDeleteButton(slot, "AutoSaveDeleteButton");
        var autoLoadBtn = MakeLoadButton(slot, "AutoSaveLoadButton");
        visual.DeleteButton = autoDeleteBtn;
        visual.LoadButton = autoLoadBtn;
        botRow.AddChild(autoDeleteBtn);
        botRow.AddChild(autoLoadBtn);
    }

    private PanelContainer BuildManualSlotCard(SaveSlotSummary slot, bool isActive, bool isMostRecent)
    {
        var card = new PanelContainer
        {
            Name = $"ManualSlotCard_{slot.SlotIndex}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 112)
        };

        var visual = new SlotVisualRefs
        {
            Slot = slot,
            Card = card,
            IsActive = isActive,
            IsMostRecent = isMostRecent,
            IsAutoCard = false
        };
        _slotVisuals[slot.SlotId] = visual;
        ApplyCardBorderStyle(visual);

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

            midRow.AddChild(ShopTheme.MakeHeading($"第 {meta.Day} / {meta.TotalDays} 日", 16, ShopTheme.StageInk));

            var phaseLbl = ShopTheme.MakeLabel(GameSaveService.FormatPhaseLabel(meta), 12, ShopTheme.StageInkMuted);
            phaseLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            phaseLbl.ClipText = true;
            phaseLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            phaseLbl.VerticalAlignment = VerticalAlignment.Center;
            midRow.AddChild(phaseLbl);
        }
        else if (slot.IsCorrupted)
        {
            col.AddChild(ShopTheme.MakeHeading(slot.IsIncompatibleVersion ? "版本不兼容" : "存档损坏", 14, ShopTheme.DangerInk));
        }
        else
        {
            col.AddChild(ShopTheme.MakeLabel("空档位", 14, ShopTheme.StageInkMuted));
        }

        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        // Row 3: Financial / stock chips + actions
        var botRow = new HBoxContainer();
        botRow.AddThemeConstantOverride("separation", 8);
        col.AddChild(botRow);

        if (slot.IsUsable && slot.Metadata is not null)
        {
            var meta = slot.Metadata;
            var cashColor = meta.Cash < 0 ? ShopTheme.DangerInk : ShopTheme.StageInkBrass;
            var cashLbl = ShopTheme.MakeHeading(ShopTheme.FormatMoney(meta.Cash), 16, cashColor);
            cashLbl.VerticalAlignment = VerticalAlignment.Center;
            botRow.AddChild(cashLbl);

            var (stockChip, _, _) = ShopIcons.IconMetricChip(
                ShopIconKind.Warehouse,
                meta.StockCount.ToString(),
                fontSize: 12,
                iconColor: ShopTheme.StageInkMuted,
                textColor: ShopTheme.StageInkMuted,
                iconSize: 14f,
                tooltip: $"仓库 {meta.StockCount}");
            botRow.AddChild(stockChip);

            if (meta.MemorialCount > 0)
            {
                var (memChip, _, _) = ShopIcons.IconMetricChip(
                    ShopIconKind.Memorial,
                    meta.MemorialCount.ToString(),
                    fontSize: 12,
                    iconColor: ShopTheme.StageInkMuted,
                    textColor: ShopTheme.StageInkMuted,
                    iconSize: 14f,
                    tooltip: $"留念库 {meta.MemorialCount}");
                botRow.AddChild(memChip);
            }
        }

        botRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        if (slot.HasSave || slot.IsCorrupted)
        {
            var delBtn = MakeDeleteButton(slot, $"ManualSlotDeleteButton_{slot.SlotIndex}");
            visual.DeleteButton = delBtn;
            botRow.AddChild(delBtn);
        }

        if (_mode == SaveLoadMode.Save)
        {
            var saveBtn = MakeSaveButton(slot, $"ManualSlotActionButton_{slot.SlotIndex}");
            visual.SaveButton = saveBtn;
            botRow.AddChild(saveBtn);
        }
        else if (slot.IsUsable)
        {
            var loadBtn = MakeLoadButton(slot, $"ManualSlotActionButton_{slot.SlotIndex}");
            visual.LoadButton = loadBtn;
            botRow.AddChild(loadBtn);
        }

        return card;
    }

    private ShopIcons.IconActionButton MakeSaveButton(SaveSlotSummary slot, string name)
    {
        var btn = ShopIcons.CreateActionButton(
            ShopIconKind.SaveDisk,
            "",
            name,
            padH: 9,
            padV: 3,
            fontSize: 12,
            minWidth: 76,
            minHeight: 32,
            iconSize: 13f,
            iconGap: 4f);
        StyleSaveButton(btn, slot);
        btn.Pressed += () => OnSaveSlotClicked(slot);
        return btn;
    }

    private void StyleSaveButton(ShopIcons.IconActionButton btn, SaveSlotSummary slot)
    {
        bool isFlashed = string.Equals(_flashedSlotId, slot.SlotId, StringComparison.Ordinal);
        bool isArmed = _armedAction == PendingSlotAction.Overwrite &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        btn.Text = isArmed
            ? "确认覆盖"
            : isFlashed
                ? "已存档"
                : (slot.HasSave || slot.IsCorrupted ? "覆盖" : "存入");
        btn.CustomMinimumSize = new Vector2(isArmed ? 96 : 76, 32);

        if (isArmed)
        {
            btn.ApplyStampStyle(padH: 9, padV: 3, fontSize: 12);
        }
        else
        {
            btn.ApplyStageStyle(active: isFlashed, hasNotice: !isFlashed, padH: 9, padV: 3, fontSize: 12);
        }
    }

    private ShopIcons.IconActionButton MakeLoadButton(SaveSlotSummary slot, string name)
    {
        var btn = ShopIcons.CreateActionButton(
            ShopIconKind.Load,
            "",
            name,
            padH: 9,
            padV: 3,
            fontSize: 12,
            minWidth: 76,
            minHeight: 32,
            iconSize: 13f,
            iconGap: 4f);
        StyleLoadButton(btn, slot);
        btn.Pressed += () => OnLoadSlotClicked(slot);
        return btn;
    }

    private void StyleLoadButton(ShopIcons.IconActionButton btn, SaveSlotSummary slot)
    {
        bool isArmed = _armedAction == PendingSlotAction.LoadInGame &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        btn.Text = isArmed ? "确认读取" : "读取";
        btn.CustomMinimumSize = new Vector2(isArmed ? 96 : 76, 32);

        if (isArmed)
        {
            btn.ApplyStampStyle(padH: 9, padV: 3, fontSize: 12);
        }
        else
        {
            btn.ApplyStageStyle(active: false, hasNotice: true, padH: 9, padV: 3, fontSize: 12);
        }
    }

    private ShopIcons.IconActionButton MakeDeleteButton(SaveSlotSummary slot, string name)
    {
        var btn = ShopIcons.CreateActionButton(
            ShopIconKind.Delete,
            "",
            name,
            padH: 9,
            padV: 3,
            fontSize: 12,
            minWidth: 68,
            minHeight: 32,
            iconSize: 13f,
            iconGap: 4f);
        StyleDeleteButton(btn, slot);
        btn.Pressed += () => OnDeleteSlotClicked(slot);
        return btn;
    }

    private void StyleDeleteButton(ShopIcons.IconActionButton btn, SaveSlotSummary slot)
    {
        bool isArmed = _armedAction == PendingSlotAction.Delete &&
                       string.Equals(_armedSlotId, slot.SlotId, StringComparison.Ordinal);

        btn.Text = isArmed ? "确认删除" : "删除";
        btn.CustomMinimumSize = new Vector2(isArmed ? 96 : 68, 32);

        if (isArmed)
        {
            btn.ApplyStampStyle(padH: 9, padV: 3, fontSize: 12);
        }
        else
        {
            btn.ApplyStageStyle(active: false, hasNotice: false, padH: 9, padV: 3, fontSize: 12);
        }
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
        Sfx.Play(SfxId.UiArm);
        UpdateActionButtonStates();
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
            CloseWithSfx();
            AcceptEvent();
        }
    }

    private static ShopIcons.IconActionButton MakeModeTabButton(string name, ShopIconKind icon, string text, Action onPressed)
    {
        var btn = ShopIcons.CreateActionButton(
            icon,
            text,
            name,
            padH: 14,
            padV: 4,
            fontSize: 14,
            minWidth: 96,
            minHeight: 32,
            iconSize: 14f);
        btn.Pressed += onPressed;
        return btn;
    }

    private static void StyleModeTab(ShopIcons.IconActionButton btn, bool active)
    {
        btn.ApplyModeTabStyle(
            active,
            activeBg: new Color("35241A"),
            activeHoverBg: new Color("422D20"),
            activeBorder: ShopTheme.StageInkBrass,
            padH: 14,
            padV: 4,
            fontSize: 14,
            paperInactive: false);
    }
}
