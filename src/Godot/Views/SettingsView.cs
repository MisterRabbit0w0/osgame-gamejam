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

    private Button _resetBtn = null!;
    private HBoxContainer _inGameActions = null!;
    private Button _saveBtn = null!;
    private Button _loadBtn = null!;
    private Button _returnTitleBtn = null!;
    private Button _quitBtn = null!;

    private bool _confirmReturnTitle;
    private float _confirmReturnTimer;
    private bool _confirmQuit;
    private float _confirmQuitTimer;

    public bool IsOpen => Visible;
    public SettingsContext CurrentContext => _context;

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
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 28, 22, 22, 28, 1, ShopTheme.RadiusPanel, withShadow: true));
        center.AddChild(card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 12);
        card.AddChild(root);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        root.AddChild(header);

        header.AddChild(ShopTheme.MakeHeading("设置", 21, ShopTheme.StageInk));
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _closeBtn = new Button
        {
            Name = "SettingsCloseButton",
            Text = "关闭",
            CustomMinimumSize = new Vector2(60, 32),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_closeBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        _closeBtn.Pressed += Close;
        header.AddChild(_closeBtn);

        root.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Section 1: 画面
        var displaySection = MakeSection(root, "画面");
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

        root.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Section 2: 声音
        var audioSection = MakeSection(root, "声音");
        (_masterSlider, _masterValueLabel) = MakeVolumeRow(audioSection, "主音量", "MasterVolumeSlider", v => UpdateSetting(s => s.MasterVolume = v));
        (_bgmSlider, _bgmValueLabel) = MakeVolumeRow(audioSection, "音乐", "BgmVolumeSlider", v => UpdateSetting(s => s.BgmVolume = v));
        (_sfxSlider, _sfxValueLabel) = MakeVolumeRow(audioSection, "音效", "SfxVolumeSlider", v => UpdateSetting(s => s.SfxVolume = v));

        root.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Section 3: 对话与经营
        var gameplaySection = MakeSection(root, "对话与经营");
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
        }

        root.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        // Footer
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);

        _resetBtn = new Button
        {
            Name = "ResetDefaultsButton",
            Text = "恢复默认",
            CustomMinimumSize = new Vector2(88, 34),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_resetBtn, active: false, hasNotice: false, padH: 12, padV: 4, fontSize: 13);
        _resetBtn.Pressed += () =>
        {
            ResetConfirmations();
            _settingsService?.ResetToDefaults();
        };
        footer.AddChild(_resetBtn);

        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _inGameActions = new HBoxContainer { Visible = false };
        _inGameActions.AddThemeConstantOverride("separation", 8);
        footer.AddChild(_inGameActions);

        _saveBtn = new Button
        {
            Name = "SettingsSaveButton",
            Text = "存档",
            CustomMinimumSize = new Vector2(72, 34),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_saveBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        _saveBtn.Pressed += OnSavePressed;
        _inGameActions.AddChild(_saveBtn);

        _loadBtn = new Button
        {
            Name = "SettingsLoadButton",
            Text = "读档",
            CustomMinimumSize = new Vector2(72, 34),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_loadBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        _loadBtn.Pressed += OnLoadPressed;
        _inGameActions.AddChild(_loadBtn);

        _returnTitleBtn = new Button
        {
            Name = "SettingsReturnTitleButton",
            Text = "返回标题",
            CustomMinimumSize = new Vector2(88, 34),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_returnTitleBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        _returnTitleBtn.Pressed += OnReturnTitlePressed;
        _inGameActions.AddChild(_returnTitleBtn);

        _quitBtn = new Button
        {
            Name = "SettingsQuitButton",
            Text = "退出游戏",
            CustomMinimumSize = new Vector2(88, 34),
            FocusMode = FocusModeEnum.None
        };
        ShopTheme.StyleStageButton(_quitBtn, active: false, hasNotice: false, padH: 12, padV: 4, fontSize: 13);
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
            Close();
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(SettingsContext context, bool canSave = false, bool canLoad = false)
    {
        _context = context;
        _canSave = canSave;
        _canLoad = canLoad;
        ResetConfirmations();

        if (_inGameActions is not null)
        {
            _inGameActions.Visible = _context == SettingsContext.InGame;
            _saveBtn.Visible = _canSave;
            _loadBtn.Visible = _context == SettingsContext.InGame;
            _loadBtn.Disabled = !_canLoad;
            ShopTheme.StyleStageButton(_loadBtn, active: false, hasNotice: _canLoad, padH: 12, padV: 4, fontSize: 13);
        }

        if (_settingsService is not null)
        {
            RefreshUi(_settingsService.Current);
        }

        Visible = true;
    }

    public void Close()
    {
        if (!Visible) return;
        ResetConfirmations();
        Visible = false;
        Closed?.Invoke();
    }

    private void OnScrimGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Close();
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
        ResetQuitConfirmation();
        if (!_confirmReturnTitle)
        {
            _confirmReturnTitle = true;
            _confirmReturnTimer = 3.0f;
            _returnTitleBtn.Text = "确认返回";
            ShopTheme.StyleStampButton(_returnTitleBtn, 12, 4, 13);
            return;
        }

        Close();
        ReturnToTitleRequested?.Invoke();
    }

    private void OnQuitPressed()
    {
        ResetReturnTitleConfirmation();
        if (!_confirmQuit)
        {
            _confirmQuit = true;
            _confirmQuitTimer = 3.0f;
            _quitBtn.Text = "确认退出";
            ShopTheme.StyleStampButton(_quitBtn, 12, 4, 13);
            return;
        }

        Close();
        QuitRequested?.Invoke();
    }

    private void ResetConfirmations()
    {
        ResetReturnTitleConfirmation();
        ResetQuitConfirmation();
    }

    private void ResetReturnTitleConfirmation()
    {
        _confirmReturnTitle = false;
        _confirmReturnTimer = 0f;
        if (_returnTitleBtn is not null && IsInstanceValid(_returnTitleBtn))
        {
            _returnTitleBtn.Text = "返回标题";
            ShopTheme.StyleStageButton(_returnTitleBtn, active: false, hasNotice: true, padH: 12, padV: 4, fontSize: 13);
        }
    }

    private void ResetQuitConfirmation()
    {
        _confirmQuit = false;
        _confirmQuitTimer = 0f;
        if (_quitBtn is not null && IsInstanceValid(_quitBtn))
        {
            _quitBtn.Text = "退出游戏";
            ShopTheme.StyleStageButton(_quitBtn, active: false, hasNotice: false, padH: 12, padV: 4, fontSize: 13);
        }
    }

    private static VBoxContainer MakeSection(VBoxContainer parent, string title)
    {
        var section = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        section.AddThemeConstantOverride("separation", 8);
        parent.AddChild(section);

        section.AddChild(ShopTheme.MakeHeading(title, 13, ShopTheme.StageInkBrass));
        return section;
    }

    private static HBoxContainer MakeOptionRow(VBoxContainer section, string labelText)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
        section.AddChild(row);

        var lbl = ShopTheme.MakeLabel(labelText, 14, ShopTheme.StageInk);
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
        string labelText,
        string sliderName,
        Action<int> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
        section.AddChild(row);

        var lbl = ShopTheme.MakeLabel(labelText, 14, ShopTheme.StageInk);
        lbl.CustomMinimumSize = new Vector2(LabelColumnWidth, 0);
        lbl.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(lbl);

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
        slider.ValueChanged += value => onChanged((int)Math.Round(value));
        row.AddChild(slider);

        var valLabel = ShopTheme.MakeHeading("100%", 13, ShopTheme.StageInk);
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
        valueLabel.AddThemeColorOverride("font_color", volumePercent <= 0 ? ShopTheme.StageInkMuted : ShopTheme.StageInk);
    }

    private static Button MakeSegmentButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 30),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        StyleSegment(btn, active: false);
        btn.Pressed += onPressed;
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
        if (active)
        {
            var activeBg = new Color("35241A");
            var activeHover = new Color("422D20");
            btn.AddThemeFontOverride("font", ShopTheme.FontSemibold);
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(activeBg, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 10, 4, 1));
            btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(activeHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 10, 4, 1));
            btn.AddThemeStyleboxOverride("pressed", ShopTheme.MakeBox(activeBg, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 10, 4, 1));
            btn.AddThemeStyleboxOverride("focus", ShopTheme.MakeBox(activeHover, ShopTheme.StageInkBrass, ShopTheme.RadiusSmall, 10, 4, 1));
            btn.AddThemeStyleboxOverride("disabled", ShopTheme.MakeBox(ShopTheme.StageDisabled, ShopTheme.StageRule, ShopTheme.RadiusSmall, 10, 4, 1));
            btn.AddThemeColorOverride("font_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", ShopTheme.StageInk);
            btn.AddThemeColorOverride("font_disabled_color", new Color(0.58f, 0.50f, 0.43f, 0.72f));
        }
        else
        {
            ShopTheme.StyleStageButton(btn, active: false, hasNotice: false, padH: 10, padV: 4, fontSize: 13);
        }
    }
}
