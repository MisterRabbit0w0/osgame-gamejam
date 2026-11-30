using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI.Views;

public enum SettingsContext
{
    Title,
    InGame,
    Ending
}

public partial class SettingsView : Control
{
    public event Action? QuickSaveRequested;
    public event Action? QuickLoadRequested;
    public event Action? SaveRequested;
    public event Action? LoadRequested;
    public event Action? ReturnToTitleRequested;
    public event Action? QuitRequested;
    public event Action? Closed;

    private const float LabelColumnWidth = 108f;

    private GameSettingsService _settingsService = null!;
    private SettingsContext _context = SettingsContext.Title;
    private bool _canSave;
    private bool _canLoad;
    private string? _quickLoadDigest;
    private bool _syncingUi;

    private Button _closeBtn = null!;
    private Button _windowedBtn = null!;
    private Button _fullscreenBtn = null!;
    private readonly List<(WindowSizePreset Preset, Button Button)> _sizeButtons = new();

    private HSlider _masterSlider = null!;
    private Label _masterValueLabel = null!;
    private HSlider _bgmSlider = null!;
    private Label _bgmValueLabel = null!;
    private HSlider _sfxSlider = null!;
    private Label _sfxValueLabel = null!;

    private readonly Dictionary<TextSpeedPreset, Button> _textSpeedButtons = new();
    private readonly Dictionary<AutoSpeedPreset, Button> _autoSpeedButtons = new();
    private readonly Dictionary<DialogueFontSizePreset, Button> _fontSizeButtons = new();
    private Button _autoSaveOnBtn = null!;
    private Button _autoSaveOffBtn = null!;
    private HBoxContainer _quickRowContainer = null!;
    private Button _quickSaveBtn = null!;
    private Button _quickLoadBtn = null!;

    private ShopIcons.IconActionButton _resetBtn = null!;
    private HBoxContainer _inGameActions = null!;
    private ShopIcons.IconActionButton _saveBtn = null!;
    private ShopIcons.IconActionButton _loadBtn = null!;
    private ShopIcons.IconActionButton _returnTitleBtn = null!;
    private ShopIcons.IconActionButton _quitBtn = null!;

    private bool _confirmQuickLoad;
    private float _confirmQuickLoadTimer;
    private float _quickSaveFlashTimer;
    private bool _confirmReturnTitle;
    private float _confirmReturnTimer;
    private bool _confirmQuit;
    private float _confirmQuitTimer;
    private ulong _lastVolumePreviewMsec;

    public bool IsOpen => Visible;
#if DEBUG
    internal SettingsContext CurrentContext => _context;
#endif

    public void Bind(GameSettingsService settingsService)
    {
        if (_settingsService is not null)
        {
            _settingsService.SettingsChanged -= OnSettingsChanged;
        }
        _settingsService = settingsService;
        _settingsService.SettingsChanged += OnSettingsChanged;
    }

    public override void _ExitTree()
    {
        if (_settingsService is not null)
        {
            _settingsService.SettingsChanged -= OnSettingsChanged;
        }
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        Visible = false;

        var scrim = new ColorRect { Color = new Color(0.06f, 0.04f, 0.03f, 0.62f) };
        scrim.GuiInput += OnScrimGuiInput;
        AddChild(scrim);
        ShopTheme.FillParent(scrim);

        var center = new CenterContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(center);
        ShopTheme.FillParent(center);

        var card = new PanelContainer
        {
            Name = "SettingsCard",
            CustomMinimumSize = new Vector2(640, 0)
        };
        var paper = TornPaperTooltip.CreateStyle();
        paper.ContentMarginLeft = paper.ContentMarginRight = 30;
        paper.ContentMarginTop = paper.ContentMarginBottom = 26;
        card.AddThemeStyleboxOverride("panel", paper);
        center.AddChild(card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        card.AddChild(root);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        root.AddChild(header);

        header.AddChild(ShopTheme.MakeHeading("设置", 20, ShopTheme.Ink));
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _closeBtn = new Button { Name = "SettingsCloseButton", Text = "×", CustomMinimumSize = new Vector2(36, 32), TooltipText = "关闭" };
        StylePaperControl(_closeBtn);
        _closeBtn.Pressed += () => CloseWithSfx();
        header.AddChild(_closeBtn);

        root.AddChild(new PaperInkLine());

        // Section 1: 画面
        var displaySection = MakeSection(root, ShopIconKind.Monitor, "画面");
        {
            var modeRow = MakeOptionRow(displaySection, "显示模式");
            _windowedBtn = MakeSegmentButton("窗口", () => UpdateSetting(s => s.DisplayMode = WindowDisplayMode.Windowed));
            _fullscreenBtn = MakeSegmentButton("全屏", () => UpdateSetting(s => s.DisplayMode = WindowDisplayMode.Fullscreen));
            modeRow.AddChild(_windowedBtn);
            modeRow.AddChild(_fullscreenBtn);

            var sizeRow = MakeOptionRow(displaySection, "窗口尺寸");
            foreach (var preset in GameSettings.SupportedWindowSizes)
            {
                var p = preset;
                var btn = MakeSegmentButton(p.Label, () => UpdateSetting(s =>
                {
                    s.WindowWidth = p.Width;
                    s.WindowHeight = p.Height;
                }));
                sizeRow.AddChild(btn);
                _sizeButtons.Add((p, btn));
            }
        }

        root.AddChild(new PaperInkLine());

        // Section 2: 声音
        var audioSection = MakeSection(root, ShopIconKind.Speaker, "声音");
        (_masterSlider, _masterValueLabel) = MakeVolumeRow(audioSection, ShopIconKind.Speaker, "主音量", "MasterVolumeSlider", v =>
        {
            UpdateSetting(s => s.MasterVolume = v);
            PlayVolumePreview(v);
        });
        (_bgmSlider, _bgmValueLabel) = MakeVolumeRow(audioSection, ShopIconKind.Music, "音乐", "BgmVolumeSlider", v => UpdateSetting(s => s.BgmVolume = v));
        (_sfxSlider, _sfxValueLabel) = MakeVolumeRow(audioSection, ShopIconKind.Bell, "音效", "SfxVolumeSlider", v =>
        {
            UpdateSetting(s => s.SfxVolume = v);
            PlayVolumePreview(v);
        });

        root.AddChild(new PaperInkLine());

        // Section 3: 对话与经营
        var gameplaySection = MakeSection(root, ShopIconKind.Sliders, "对话与经营");
        {
            var speedRow = MakeOptionRow(gameplaySection, "文字速度");
            AddEnumSegment(speedRow, _textSpeedButtons, TextSpeedPreset.Slow, "慢", v => UpdateSetting(s => s.TextSpeed = v));
            AddEnumSegment(speedRow, _textSpeedButtons, TextSpeedPreset.Normal, "标准", v => UpdateSetting(s => s.TextSpeed = v));
            AddEnumSegment(speedRow, _textSpeedButtons, TextSpeedPreset.Fast, "快", v => UpdateSetting(s => s.TextSpeed = v));
            AddEnumSegment(speedRow, _textSpeedButtons, TextSpeedPreset.Instant, "瞬间", v => UpdateSetting(s => s.TextSpeed = v));

            var autoRow = MakeOptionRow(gameplaySection, "自动速度");
            AddEnumSegment(autoRow, _autoSpeedButtons, AutoSpeedPreset.Slow, "慢", v => UpdateSetting(s => s.AutoSpeed = v));
            AddEnumSegment(autoRow, _autoSpeedButtons, AutoSpeedPreset.Normal, "标准", v => UpdateSetting(s => s.AutoSpeed = v));
            AddEnumSegment(autoRow, _autoSpeedButtons, AutoSpeedPreset.Fast, "快", v => UpdateSetting(s => s.AutoSpeed = v));

            var fontRow = MakeOptionRow(gameplaySection, "对话字号");
            AddEnumSegment(fontRow, _fontSizeButtons, DialogueFontSizePreset.Normal, "标准", v => UpdateSetting(s => s.DialogueFontSize = v));
            AddEnumSegment(fontRow, _fontSizeButtons, DialogueFontSizePreset.Large, "偏大", v => UpdateSetting(s => s.DialogueFontSize = v));

            var autoSaveRow = MakeOptionRow(gameplaySection, "每日自动存档");
            _autoSaveOnBtn = MakeSegmentButton("开", () => UpdateSetting(s => s.AutoSaveDaily = true));
            _autoSaveOffBtn = MakeSegmentButton("关", () => UpdateSetting(s => s.AutoSaveDaily = false));
            autoSaveRow.AddChild(_autoSaveOnBtn);
            autoSaveRow.AddChild(_autoSaveOffBtn);

            var quickControls = MakeOptionRow(gameplaySection, "快速存取");
            _quickRowContainer = (HBoxContainer)quickControls.GetParent();
            _quickRowContainer.Visible = false;

            _quickSaveBtn = new Button
            {
                Name = "SettingsQuickSaveButton",
                Text = "快存",
                CustomMinimumSize = new Vector2(0, 32),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            StylePaperControl(_quickSaveBtn);
            _quickSaveBtn.Pressed += OnQuickSavePressed;
            quickControls.AddChild(_quickSaveBtn);

            _quickLoadBtn = new Button
            {
                Name = "SettingsQuickLoadButton",
                Text = "快读",
                CustomMinimumSize = new Vector2(0, 32),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            StylePaperControl(_quickLoadBtn);
            _quickLoadBtn.Pressed += OnQuickLoadPressed;
            quickControls.AddChild(_quickLoadBtn);
        }

        root.AddChild(new PaperInkLine());

        // Footer
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);

        _resetBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Reset,
            "恢复默认",
            "ResetDefaultsButton",
            stamp: false,
            hasNotice: false,
            padH: 12,
            padV: 4,
            fontSize: 14,
            minWidth: 108,
            minHeight: 34,
            iconSize: 14f);
        _resetBtn.Pressed += () =>
        {
            Sfx.Play(SfxId.UiClick);
            ResetConfirmations();
            _settingsService?.ResetToDefaults();
        };
        footer.AddChild(_resetBtn);
        StylePaperControl(_resetBtn);

        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _inGameActions = new HBoxContainer { Visible = false };
        _inGameActions.AddThemeConstantOverride("separation", 8);
        footer.AddChild(_inGameActions);

        _saveBtn = ShopIcons.CreateActionButton(
            ShopIconKind.SaveDisk,
            "存档",
            "SettingsSaveButton",
            stamp: false,
            hasNotice: true,
            padH: 12,
            padV: 4,
            fontSize: 14,
            minWidth: 88,
            minHeight: 34,
            iconSize: 14f);
        _saveBtn.Pressed += OnSavePressed;
        _inGameActions.AddChild(_saveBtn);
        StylePaperControl(_saveBtn);

        _loadBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Load,
            "读档",
            "SettingsLoadButton",
            stamp: false,
            hasNotice: true,
            padH: 12,
            padV: 4,
            fontSize: 14,
            minWidth: 88,
            minHeight: 34,
            iconSize: 14f);
        _loadBtn.Pressed += OnLoadPressed;
        _inGameActions.AddChild(_loadBtn);
        StylePaperControl(_loadBtn);

        _returnTitleBtn = ShopIcons.CreateActionButton(
            ShopIconKind.OpenDoor,
            "返回标题",
            "SettingsReturnTitleButton",
            stamp: false,
            hasNotice: true,
            padH: 12,
            padV: 4,
            fontSize: 14,
            minWidth: 108,
            minHeight: 34,
            iconSize: 14f);
        _returnTitleBtn.Pressed += OnReturnTitlePressed;
        _inGameActions.AddChild(_returnTitleBtn);

        _quitBtn = ShopIcons.CreateActionButton(
            ShopIconKind.Exit,
            "退出游戏",
            "SettingsQuitButton",
            stamp: false,
            hasNotice: false,
            padH: 12,
            padV: 4,
            fontSize: 14,
            minWidth: 108,
            minHeight: 34,
            iconSize: 14f);
        _quitBtn.Pressed += OnQuitPressed;
        _inGameActions.AddChild(_quitBtn);

        if (_settingsService is not null)
        {
            RefreshUi(_settingsService.Current);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_confirmQuickLoad)
        {
            _confirmQuickLoadTimer -= dt;
            if (_confirmQuickLoadTimer <= 0f)
            {
                ResetQuickLoadConfirmation();
            }
        }

        if (_quickSaveFlashTimer > 0f)
        {
            _quickSaveFlashTimer -= dt;
            if (_quickSaveFlashTimer <= 0f)
            {
                _quickSaveFlashTimer = 0f;
                RefreshQuickButtons();
            }
        }

        if (_confirmReturnTitle)
        {
            _confirmReturnTimer -= dt;
            if (_confirmReturnTimer <= 0f)
            {
                ResetReturnTitleConfirmation();
            }
        }

        if (_confirmQuit)
        {
            _confirmQuitTimer -= dt;
            if (_confirmQuitTimer <= 0f)
            {
                ResetQuitConfirmation();
            }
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

    public void Open(SettingsContext context, bool canSave = false, bool canLoad = false, string? quickLoadDigest = null)
    {
        _context = context;
        _canSave = canSave;
        _canLoad = canLoad;
        _quickLoadDigest = quickLoadDigest;
        _quickSaveFlashTimer = 0f;
        ResetConfirmations();

        if (_inGameActions is not null)
        {
            _inGameActions.Visible = _context == SettingsContext.InGame;
            _saveBtn.Visible = _canSave;
            _loadBtn.Visible = _context == SettingsContext.InGame;
            _loadBtn.Disabled = !_canLoad;
            StylePaperControl(_loadBtn);
        }

        RefreshQuickButtons();

        if (_settingsService is not null)
        {
            RefreshUi(_settingsService.Current);
        }

        Visible = true;
    }

    public void UpdateQuickState(bool canSave, string? quickLoadDigest, bool flashSaved = false, bool? canLoad = null)
    {
        _canSave = canSave;
        _quickLoadDigest = quickLoadDigest;
        if (canLoad.HasValue)
        {
            _canLoad = canLoad.Value;
            if (_loadBtn is not null && IsInstanceValid(_loadBtn))
            {
                _loadBtn.Disabled = !_canLoad;
                StylePaperControl(_loadBtn);
            }
        }
        if (flashSaved)
        {
            _quickSaveFlashTimer = 1.2f;
        }
        ResetQuickLoadConfirmation();
        RefreshQuickButtons();
    }

    public void Close()
    {
        if (!Visible) return;
        ResetConfirmations();
        Visible = false;
        Closed?.Invoke();
    }

    private void CloseWithSfx()
    {
        if (!Visible) return;
        Sfx.Play(SfxId.UiClick);
        Close();
    }

    private void PlayVolumePreview(int volumePercent)
    {
        if (_syncingUi || !Visible || volumePercent <= 0) return;
        ulong now = Time.GetTicksMsec();
        if (now >= _lastVolumePreviewMsec && (now - _lastVolumePreviewMsec) < 180) return;
        _lastVolumePreviewMsec = now;
        Sfx.Play(SfxId.Coin);
    }

    private void OnScrimGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            CloseWithSfx();
            AcceptEvent();
        }
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        if (IsInsideTree())
        {
            RefreshUi(settings);
        }
    }

    private void UpdateSetting(Action<GameSettings> mutate)
    {
        if (_syncingUi || _settingsService is null) return;
        ResetConfirmations();
        _settingsService.Update(mutate);
    }

    private void RefreshUi(GameSettings s)
    {
        if (_windowedBtn is null) return;
        _syncingUi = true;
        try
        {
            bool isFullscreen = s.DisplayMode == WindowDisplayMode.Fullscreen;
            StyleSegment(_windowedBtn, active: !isFullscreen);
            StyleSegment(_fullscreenBtn, active: isFullscreen);

            foreach (var (preset, btn) in _sizeButtons)
            {
                bool active = preset.Width == s.WindowWidth && preset.Height == s.WindowHeight;
                btn.Disabled = isFullscreen;
                StyleSegment(btn, active: active && !isFullscreen);
            }

            SetSliderState(_masterSlider, _masterValueLabel, s.MasterVolume);
            SetSliderState(_bgmSlider, _bgmValueLabel, s.BgmVolume);
            SetSliderState(_sfxSlider, _sfxValueLabel, s.SfxVolume);

            foreach (var (preset, btn) in _textSpeedButtons)
            {
                StyleSegment(btn, active: s.TextSpeed == preset);
            }
            foreach (var (preset, btn) in _autoSpeedButtons)
            {
                StyleSegment(btn, active: s.AutoSpeed == preset);
            }
            foreach (var (preset, btn) in _fontSizeButtons)
            {
                StyleSegment(btn, active: s.DialogueFontSize == preset);
            }

            StyleSegment(_autoSaveOnBtn, active: s.AutoSaveDaily);
            StyleSegment(_autoSaveOffBtn, active: !s.AutoSaveDaily);
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private void OnQuickSavePressed()
    {
        if (!_canSave) return;
        ResetConfirmations();
        QuickSaveRequested?.Invoke();
    }

    private void OnQuickLoadPressed()
    {
        if (string.IsNullOrWhiteSpace(_quickLoadDigest)) return;
        ResetReturnTitleConfirmation();
        ResetQuitConfirmation();
        if (!_confirmQuickLoad)
        {
            _confirmQuickLoad = true;
            _confirmQuickLoadTimer = 3.0f;
            RefreshQuickButtons();
            Sfx.Play(SfxId.UiArm);
            return;
        }

        ResetQuickLoadConfirmation();
        Close();
        QuickLoadRequested?.Invoke();
    }

    private void OnSavePressed()
    {
        ResetConfirmations();
        Close();
        SaveRequested?.Invoke();
    }

    private void OnLoadPressed()
    {
        ResetConfirmations();
        Close();
        LoadRequested?.Invoke();
    }

    private void OnReturnTitlePressed()
    {
        ResetQuickLoadConfirmation();
        ResetQuitConfirmation();
        if (!_confirmReturnTitle)
        {
            _confirmReturnTitle = true;
            _confirmReturnTimer = 3.0f;
            _returnTitleBtn.Text = "确认返回";
            StylePaperControl(_returnTitleBtn, active: true);
            Sfx.Play(SfxId.UiArm);
            return;
        }

        Sfx.Play(SfxId.UiClick);
        Close();
        ReturnToTitleRequested?.Invoke();
    }

    private void OnQuitPressed()
    {
        ResetQuickLoadConfirmation();
        ResetReturnTitleConfirmation();
        if (!_confirmQuit)
        {
            _confirmQuit = true;
            _confirmQuitTimer = 3.0f;
            _quitBtn.Text = "确认退出";
            StylePaperControl(_quitBtn, active: true);
            Sfx.Play(SfxId.UiArm);
            return;
        }

        Sfx.Play(SfxId.UiClick);
        Close();
        QuitRequested?.Invoke();
    }

    private void ResetConfirmations()
    {
        ResetQuickLoadConfirmation();
        ResetReturnTitleConfirmation();
        ResetQuitConfirmation();
    }

    private void ResetQuickLoadConfirmation()
    {
        _confirmQuickLoad = false;
        _confirmQuickLoadTimer = 0f;
        RefreshQuickButtons();
    }

    private void RefreshQuickButtons()
    {
        if (_quickRowContainer is null || !IsInstanceValid(_quickRowContainer)) return;
        _quickRowContainer.Visible = _context == SettingsContext.InGame;
        if (!_quickRowContainer.Visible) return;

        bool isFlashed = _quickSaveFlashTimer > 0f;
        _quickSaveBtn.Disabled = !_canSave;
        _quickSaveBtn.Text = isFlashed ? "已快存" : "快存";
        StylePaperControl(_quickSaveBtn, active: isFlashed);

        bool hasQuick = !string.IsNullOrWhiteSpace(_quickLoadDigest);
        _quickLoadBtn.Disabled = !hasQuick;
        _quickLoadBtn.Text = _confirmQuickLoad && hasQuick
            ? "确认读档"
            : (hasQuick ? $"快读 {_quickLoadDigest}" : "快读");
        StylePaperControl(_quickLoadBtn, active: _confirmQuickLoad && hasQuick);
    }

    private void ResetReturnTitleConfirmation()
    {
        _confirmReturnTitle = false;
        _confirmReturnTimer = 0f;
        if (_returnTitleBtn is not null && IsInstanceValid(_returnTitleBtn))
        {
            _returnTitleBtn.Text = "返回标题";
            StylePaperControl(_returnTitleBtn);
        }
    }

    private void ResetQuitConfirmation()
    {
        _confirmQuit = false;
        _confirmQuitTimer = 0f;
        if (_quitBtn is not null && IsInstanceValid(_quitBtn))
        {
            _quitBtn.Text = "退出游戏";
            StylePaperControl(_quitBtn);
        }
    }

    private static VBoxContainer MakeSection(VBoxContainer parent, ShopIconKind icon, string title)
    {
        var section = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        section.AddThemeConstantOverride("separation", 8);
        parent.AddChild(section);

        var (chip, _, _) = ShopIcons.IconMetricChip(
            icon,
            title,
            fontSize: 14,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            font: ShopTheme.FontSemibold,
            iconSize: 15f,
            heading: true);
        chip.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        section.AddChild(chip);
        return section;
    }

    private static HBoxContainer MakeOptionRow(VBoxContainer section, string labelText)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
        section.AddChild(row);

        var lbl = ShopTheme.MakeLabel(labelText, 14, ShopTheme.InkSecondary);
        lbl.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
        lbl.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(lbl);

        var controls = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        controls.AddThemeConstantOverride("separation", 6);
        row.AddChild(controls);
        return controls;
    }

    private (HSlider Slider, Label ValueLabel) MakeVolumeRow(
        VBoxContainer section,
        ShopIconKind icon,
        string labelText,
        string sliderName,
        Action<int> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
        section.AddChild(row);

        var (lblRow, _, _) = ShopIcons.IconMetricChip(
            icon,
            labelText,
            fontSize: 14,
            iconColor: ShopTheme.InkSecondary,
            textColor: ShopTheme.InkSecondary,
            iconSize: 14f);
        lblRow.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
        row.AddChild(lblRow);

        var slider = new HSlider
        {
            Name = sliderName,
            MinValue = 0,
            MaxValue = 100,
            Step = 1,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0, 24),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        ShopTheme.StyleStageSlider(slider);
        var track = new StyleBoxLine { Color = new Color("9A8569"), Thickness = 1, ContentMarginTop = 3, ContentMarginBottom = 3 };
        var fill = new StyleBoxLine { Color = new Color("69503A"), Thickness = 2, ContentMarginTop = 3, ContentMarginBottom = 3 };
        slider.AddThemeStyleboxOverride("slider", track);
        slider.AddThemeStyleboxOverride("grabber_area", fill);
        slider.AddThemeStyleboxOverride("grabber_area_highlight", fill);
        slider.AddThemeIconOverride("grabber", PaperGrabber());
        slider.AddThemeIconOverride("grabber_highlight", PaperGrabber());
        slider.AddThemeIconOverride("grabber_disabled", PaperGrabber());
        slider.ValueChanged += value => onChanged((int)Math.Round(value));
        row.AddChild(slider);

        var valLabel = ShopTheme.MakeHeading("100%", 14, ShopTheme.InkSecondary);
        valLabel.CustomMinimumSize = new Vector2(46, 0);
        valLabel.HorizontalAlignment = HorizontalAlignment.Right;
        valLabel.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(valLabel);

        return (slider, valLabel);
    }

    private static void SetSliderState(HSlider slider, Label valueLabel, int volumePercent)
    {
        slider.SetValueNoSignal(volumePercent);
        valueLabel.Text = $"{volumePercent}%";
        valueLabel.AddThemeColorOverride("font_color", volumePercent <= 0 ? ShopTheme.InkMuted : ShopTheme.InkSecondary);
    }

    private static Button MakeSegmentButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 32),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        StyleSegment(btn, active: false);
        btn.Pressed += () =>
        {
            Sfx.Play(SfxId.UiClick);
            onPressed();
        };
        return btn;
    }

    private static void AddEnumSegment<TEnum>(
        HBoxContainer row,
        Dictionary<TEnum, Button> map,
        TEnum value,
        string label,
        Action<TEnum> onSelect) where TEnum : notnull
    {
        var btn = MakeSegmentButton(label, () => onSelect(value));
        row.AddChild(btn);
        map[value] = btn;
    }

    private static void StyleSegment(Button btn, bool active)
    {
        StylePaperControl(btn, active);
    }

    private static void StylePaperControl(Button button, bool active = false)
    {
        if (button is ShopIcons.IconActionButton action) action.IconVisible = false;
        button.AddThemeFontOverride("font", active ? ShopTheme.FontSemibold : ShopTheme.FontRegular);
        button.AddThemeFontSizeOverride("font_size", 14);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            var fill = state is "hover" or "pressed" || active ? ShopTheme.PaperSubtle : Colors.Transparent;
            button.AddThemeStyleboxOverride(state, ShopTheme.MakeBox(fill, Colors.Transparent, 0, 10, 5, 0));
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(state, ShopTheme.InkSecondary);
        button.AddThemeColorOverride("font_disabled_color", ShopTheme.InkMuted);
        var frame = button.GetNodeOrNull<PaperInkLine>("PaperOutline");
        if (frame is null)
        {
            frame = new PaperInkLine { Name = "PaperOutline", IsFrame = true };
            button.AddChild(frame);
            ShopTheme.FillParent(frame);
        }
        frame.Modulate = new Color(1, 1, 1, button.Disabled ? 0.3f : active ? 1 : 0.6f);
    }

    private static Texture2D? _paperGrabber;
    private static Texture2D PaperGrabber()
    {
        if (_paperGrabber is not null) return _paperGrabber;
        var image = Image.CreateEmpty(14, 20, false, Image.Format.Rgba8);
        for (int y = 1; y < 19; y++)
        for (int x = 2; x < 12; x++)
        {
            int left = y % 7 == 0 ? 3 : 2;
            if (x < left) continue;
            bool edge = x == left || x == 11 || y == 1 || y == 18;
            image.SetPixel(x, y, edge ? new Color("796249") : new Color("E8D9BD"));
        }
        return _paperGrabber = ImageTexture.CreateFromImage(image);
    }
}
