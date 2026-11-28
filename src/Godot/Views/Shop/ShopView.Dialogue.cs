using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView
{
    // Character Tachi-e stage & visual continuity tokens
    private Control _stageClipMask = null!;
    private Control _characterStage = null!;
    private TextureRect _portraitTexture = null!;
    private PanelContainer _portraitFallback = null!;
    private Label _portraitGlyph = null!;
    private string _lastPortraitKey = string.Empty;
#if DEBUG
    private string _lastPortraitExpression = string.Empty;
    private string _lastPortraitTextureKey = string.Empty;
#endif
    private string _lastAnimToken = string.Empty;
    private float _targetStageX = 415f;
    private const float StageBaseY = 124f;
    private Tween? _stageTween;
    private Tween? _emoteTween;

    // Right-Stage AVG Branching Choices (《千恋万花》)
    private VBoxContainer _choiceOverlay = null!;
    private ScrollContainer _choiceScroll = null!;
    private VBoxContainer _choiceList = null!;

    // Bottom Full-Width AVG Dialogue Layer (《千恋万花》)
    private Control _avgLayer = null!;
    private PanelContainer _namePlatePanel = null!;
    private Label _speakerNameLabel = null!;
    private Label _speakerRoleLabel = null!;
    private PanelContainer _avgWindow = null!;
    private Label _dialogueLabel = null!;
    private Label _ctcLabel = null!;
    private Tween? _ctcTween;

    // AVG Quick Buttons & Playback State
    private ShopIcons.VectorIconButton _autoBtn = null!;
    private ShopIcons.VectorIconButton _skipBtn = null!;
    private ShopIcons.VectorIconButton _saveQuickBtn = null!;
    private bool _autoMode;
    private bool _skipMode;
    private bool _lineAllowsClickAdvance;

    // Typewriter state
    private string _currentFullText = string.Empty;
    private string _lastTextSignature = string.Empty;
    private float _visibleCharsFloat;
    private bool _isTyping;
    private float _autoWaitTimer;
    private float _skipStepTimer;
    private float _charsPerSecond = 52f;
    private bool _settingsInstantText;
    private float _autoHoldMultiplier = 1.0f;
    private int _dialogueFontSizePx = 20;
    private int _dialogueLineSpacingPx = 7;

    private void ResetPortraitContinuity()
    {
        _lastPortraitKey = string.Empty;
#if DEBUG
        _lastPortraitExpression = string.Empty;
        _lastPortraitTextureKey = string.Empty;
#endif
    }

    private void BuildCharacterStage()
    {
        // Clips character torso cleanly at the bottom edge of _avgWindow (Y = 704) when UI is visible
        _stageClipMask = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 0,
            OffsetBottom = -16,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_stageClipMask);

        _characterStage = new Control
        {
            Position = new Vector2(415, StageBaseY),
            Size = new Vector2(450, 600),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _stageClipMask.AddChild(_characterStage);

        _portraitTexture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _characterStage.AddChild(_portraitTexture);
        ShopTheme.FillParent(_portraitTexture);

        _portraitFallback = new PanelContainer
        {
            CustomMinimumSize = new Vector2(220, 280),
            Position = new Vector2(115, 96),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _portraitFallback.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.StageSurface, ShopTheme.StageRuleStrong, 1, ShopTheme.RadiusPanel, 16));
        _characterStage.AddChild(_portraitFallback);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _portraitFallback.AddChild(center);
        _portraitGlyph = ShopTheme.MakeHeading("客", 64, ShopTheme.StageInk);
        center.AddChild(_portraitGlyph);
    }

    private void BuildFloatingChoices()
    {
        _choiceOverlay = new VBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 612,
            OffsetRight = -36,
            OffsetTop = 104,
            OffsetBottom = -256,
            GrowVertical = GrowDirection.Begin,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _choiceOverlay.AddThemeConstantOverride("separation", 0);
        _uiRoot.AddChild(_choiceOverlay);

        _choiceScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = MouseFilterEnum.Pass
        };
        _choiceOverlay.AddChild(_choiceScroll);

        _choiceList = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _choiceList.AddThemeConstantOverride("separation", 8);
        _choiceScroll.AddChild(_choiceList);
    }

    private void BuildAvgDialogueLayer()
    {
        _avgLayer = new Control
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 24,
            OffsetRight = -24,
            OffsetTop = -236,
            OffsetBottom = -16,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        _uiRoot.AddChild(_avgLayer);

        // Main AVG dialogue window (top = 516, bottom = 704 on 720p viewport)
        _avgWindow = new PanelContainer
        {
            Name = "AvgDialogueWindow",
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0,
            OffsetRight = 0,
            OffsetTop = 32,
            OffsetBottom = 0,
            MouseFilter = MouseFilterEnum.Stop
        };
        _avgWindow.AddThemeStyleboxOverride("panel", ShopTheme.MakeAvgWindowStyle());
        _avgWindow.GuiInput += OnAvgWindowGuiInput;
        _avgLayer.AddChild(_avgWindow);

        var bodyBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bodyBox.AddThemeConstantOverride("separation", 6);
        _avgWindow.AddChild(bodyBox);

        _dialogueLabel = ShopTheme.MakeLabel("", _dialogueFontSizePx, ShopTheme.StageInk, ShopTheme.DialogueFontRegular);
        _dialogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogueLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogueLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dialogueLabel.VerticalAlignment = VerticalAlignment.Center;
        _dialogueLabel.MouseFilter = MouseFilterEnum.Ignore;
        _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        bodyBox.AddChild(_dialogueLabel);

        var bottomIndicatorRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bottomIndicatorRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        _ctcLabel = ShopTheme.MakeLabel("▼", 14, ShopTheme.StageInkBrass, ShopTheme.DialogueFontRegular);
        _ctcLabel.MouseFilter = MouseFilterEnum.Ignore;
        bottomIndicatorRow.AddChild(_ctcLabel);
        bodyBox.AddChild(bottomIndicatorRow);

        // Clean architectural Nameplate straddling top-left edge (《千恋万花》 style)
        _namePlatePanel = new PanelContainer
        {
            Name = "SpeakerNameplate",
            Position = new Vector2(24, 0),
            CustomMinimumSize = new Vector2(156, 34),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _namePlatePanel.AddThemeStyleboxOverride("panel", ShopTheme.MakeAvgNameplateStyle());
        _avgLayer.AddChild(_namePlatePanel);

        var npRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        npRow.AddThemeConstantOverride("separation", 10);
        _namePlatePanel.AddChild(npRow);

        _speakerNameLabel = ShopTheme.MakeHeading("", 20, ShopTheme.NameplateText, ShopTheme.DialogueFontMedium);
        _speakerNameLabel.Name = "SpeakerName";
        _speakerNameLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerNameLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerNameLabel);

        _speakerRoleLabel = ShopTheme.MakeLabel("", 12, new Color("C9B6A0"), ShopTheme.DialogueFontRegular);
        _speakerRoleLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerRoleLabel.MouseFilter = MouseFilterEnum.Ignore;
        npRow.AddChild(_speakerRoleLabel);

        // AVG Quick Utility Strip docked along top-right rim of AVG window
        var quickRow = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -240,
            OffsetRight = -8,
            OffsetTop = 0,
            OffsetBottom = 32,
            GrowHorizontal = GrowDirection.Begin,
            Alignment = BoxContainer.AlignmentMode.End
        };
        quickRow.AddThemeConstantOverride("separation", 6);
        _avgLayer.AddChild(quickRow);

        var logBtn = ShopIcons.IconButton(ShopIconKind.LogScroll, "QuickLogButton", "记录", darkSurface: true, width: 36f, height: 32f);
        logBtn.Pressed += () =>
        {
            DisableAutoSkip();
            OpenBacklogRequested?.Invoke();
        };
        quickRow.AddChild(logBtn);

        _autoBtn = ShopIcons.IconButton(ShopIconKind.AutoPlay, "QuickAutoButton", "自动", darkSurface: true, width: 36f, height: 32f);
        _autoBtn.Pressed += ToggleAutoMode;
        quickRow.AddChild(_autoBtn);

        _skipBtn = ShopIcons.IconButton(ShopIconKind.FastForward, "QuickFastButton", "快进", darkSurface: true, width: 36f, height: 32f);
        _skipBtn.Pressed += ToggleSkipMode;
        quickRow.AddChild(_skipBtn);

        var hideBtn = ShopIcons.IconButton(ShopIconKind.HideEye, "QuickHideButton", "隐藏", darkSurface: true, width: 36f, height: 32f);
        hideBtn.Pressed += () => SetUiHidden(true);
        quickRow.AddChild(hideBtn);

        _saveQuickBtn = ShopIcons.IconButton(ShopIconKind.SaveDisk, "QuickSaveButton", "存档", darkSurface: true, width: 36f, height: 32f);
        _saveQuickBtn.Pressed += () =>
        {
            DisableAutoSkip();
            SaveRequested?.Invoke();
        };
        quickRow.AddChild(_saveQuickBtn);

        StartCtcPulse();
    }

    private void StartCtcPulse()
    {
        if (!IsInsideTree()) return;
        _ctcTween?.Kill();
        _ctcTween = CreateTween().SetLoops();
        _ctcTween.TweenProperty(_ctcLabel, "modulate:a", 0.40f, 0.65f).SetTrans(Tween.TransitionType.Sine);
        _ctcTween.TweenProperty(_ctcLabel, "modulate:a", 1.0f, 0.65f).SetTrans(Tween.TransitionType.Sine);
    }

    private void ProcessDialogueStep(float dt)
    {
        // Typewriter progression
        if (_isTyping)
        {
            float speed = _skipMode ? _charsPerSecond * 8f : _charsPerSecond;
            _visibleCharsFloat += speed * dt;
            int count = (int)_visibleCharsFloat;
            if (count >= _currentFullText.Length)
            {
                FinishTypingCurrentLine();
            }
            else
            {
                _dialogueLabel.VisibleCharacters = count;
            }
            return;
        }

        // Skip / Auto-advance in linear StoryDialogue nodes
        if (_session.State.Phase == GamePhase.CustomerServe &&
            _session.State.CurrentVisit?.Kind == VisitKind.StoryDialogue &&
            _session.ActiveDialogue is { Choices.Count: 0 })
        {
            if (_skipMode)
            {
                _skipStepTimer += dt;
                if (_skipStepTimer >= 0.11f)
                {
                    _skipStepTimer = 0f;
                    _session.AdvanceDialogue();
                }
            }
            else if (_autoMode)
            {
                _autoWaitTimer += dt;
                float hold = Math.Clamp(0.85f + _currentFullText.Length * 0.035f, 1.0f, 2.8f) * _autoHoldMultiplier;
                if (_autoWaitTimer >= hold)
                {
                    _autoWaitTimer = 0f;
                    _session.AdvanceDialogue();
                }
            }
        }
        else if (_skipMode)
        {
            SetSkipMode(false);
        }
    }

    private bool IsStoryDialogueActive() =>
        _session is not null &&
        _session.State.Phase == GamePhase.CustomerServe &&
        _session.State.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
        _session.ActiveDialogue is not null;

    private void OnAvgWindowGuiInput(InputEvent @event)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (_dragController?.IsDragging == true) return;

        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                HandleDialogueClickOrAdvance();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && IsStoryDialogueActive())
            {
                DisableAutoSkip();
                OpenBacklogRequested?.Invoke();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.Right && IsStoryDialogueActive())
            {
                SetUiHidden(true);
                AcceptEvent();
            }
        }
    }

    private void HandleDialogueClickOrAdvance()
    {
        if (_isTyping)
        {
            FinishTypingCurrentLine();
            return;
        }

        if (IsStoryDialogueActive() &&
            _session.ActiveDialogue is { Choices.Count: 0 })
        {
            _autoWaitTimer = 0f;
            _session.AdvanceDialogue();
        }
    }

    private void ToggleAutoMode()
    {
        SetAutoMode(!_autoMode);
        if (_autoMode) SetSkipMode(false);
    }

    private void ToggleSkipMode()
    {
        SetSkipMode(!_skipMode);
        if (_skipMode) SetAutoMode(false);
    }

    private void DisableAutoSkip()
    {
        SetAutoMode(false);
        SetSkipMode(false);
    }

    private void SetAutoMode(bool enabled)
    {
        _autoMode = enabled;
        _autoWaitTimer = 0f;
        if (_autoBtn is not null)
        {
            _autoBtn.Active = enabled;
        }
    }

    private void SetSkipMode(bool enabled)
    {
        _skipMode = enabled;
        _skipStepTimer = 0f;
        if (_skipBtn is not null)
        {
            _skipBtn.Active = enabled;
        }
    }

    private void SetUiHidden(bool hidden)
    {
        _isUiHidden = hidden;
        if (hidden)
        {
            SetHudTelemetryOpen(false);
            _dragController?.CancelDrag();
        }
        if (_uiRoot is not null)
        {
            _uiRoot.Visible = !hidden;
        }
        if (_stageClipMask is not null)
        {
            _stageClipMask.OffsetBottom = hidden ? 0 : -16;
        }
    }

    private void MoveCharacterStage(float targetX, bool immediate = false)
    {
        bool alreadyAtTarget = Math.Abs(_targetStageX - targetX) < 1f &&
                               (_stageTween?.IsRunning() == true || Math.Abs(_characterStage.Position.X - targetX) < 1f);
        if (alreadyAtTarget)
        {
            if (immediate)
            {
                _stageTween?.Kill();
                _characterStage.Position = new Vector2(targetX, _characterStage.Position.Y);
            }
            return;
        }
        _targetStageX = targetX;

        _stageTween?.Kill();
        if (IsInsideTree() && !IsInstantTextForced && !immediate)
        {
            _stageTween = CreateTween();
            _stageTween
                .TweenProperty(_characterStage, "position:x", targetX, 0.20f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        else
        {
            _characterStage.Position = new Vector2(targetX, _characterStage.Position.Y);
        }
    }

    private void UpdateCharacterSprite(
        string portraitKey,
        string? expression,
        string? fallbackPortraitKey,
        string fallbackGlyph,
        bool isProtagonistSpeaking,
        string animToken)
    {
        var normalizedExpression = DialoguePortraitRules.NormalizeExpression(expression);
        bool keyChanged = !string.Equals(_lastPortraitKey, portraitKey, StringComparison.Ordinal);
        _lastPortraitKey = portraitKey;
#if DEBUG
        _lastPortraitExpression = normalizedExpression;

        var (tex, resolvedKey) = AssetCatalog.GetCharacterPortraitWithKey(portraitKey, normalizedExpression, fallbackPortraitKey);
        _lastPortraitTextureKey = resolvedKey;
#else
        var tex = AssetCatalog.GetCharacterPortrait(portraitKey, normalizedExpression, fallbackPortraitKey);
#endif
        var targetTint = isProtagonistSpeaking
            ? new Color(0.68f, 0.65f, 0.62f, 1.0f)
            : Colors.White;

        if (tex is not null)
        {
            _portraitTexture.Texture = tex;
            _portraitTexture.Visible = true;
            _portraitFallback.Visible = false;

            if (IsInsideTree() && !IsInstantTextForced)
            {
                if (keyChanged)
                {
                    _emoteTween?.Kill();
                    _portraitTexture.Modulate = new Color(targetTint.R, targetTint.G, targetTint.B, 0f);
                    _characterStage.Position = new Vector2(_characterStage.Position.X, StageBaseY + 8f);
                    _emoteTween = CreateTween();
                    _emoteTween.SetParallel(true);
                    _emoteTween.TweenProperty(_portraitTexture, "modulate", targetTint, 0.18f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                    _emoteTween.TweenProperty(_characterStage, "position:y", StageBaseY, 0.18f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else if (!string.Equals(_lastAnimToken, animToken, StringComparison.Ordinal))
                {
                    _emoteTween?.Kill();
                    _emoteTween = CreateTween();
                    _emoteTween.TweenProperty(_portraitTexture, "modulate", targetTint, 0.14f)
                        .SetTrans(Tween.TransitionType.Cubic)
                        .SetEase(Tween.EaseType.Out);
                }
                else
                {
                    _portraitTexture.Modulate = targetTint;
                }
            }
            else
            {
                _characterStage.Position = new Vector2(_targetStageX, StageBaseY);
                _portraitTexture.Modulate = targetTint;
            }
        }
        else
        {
            _portraitTexture.Visible = false;
            _portraitFallback.Visible = true;
            _portraitGlyph.Text = fallbackGlyph;
        }

        _lastAnimToken = animToken;
    }

    private void RenderStoryDialogueStage(CustomerVisit visit, ActiveDialogueState dlg)
    {
        var node = dlg.CurrentNode;
        bool isPureNarration = ShopTheme.TryUnwrapPureNarration(node.Text, out var narrationText);
        bool isProtagonist = !isPureNarration && string.Equals(node.Speaker, "阿林", StringComparison.Ordinal);
        string portraitKey = !string.IsNullOrWhiteSpace(node.PortraitKey) ? node.PortraitKey : visit.PortraitKey;
        var glyph = string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1];

        UpdateCharacterSprite(
            portraitKey,
            node.Expression,
            visit.PortraitKey,
            glyph,
            isProtagonist,
            $"story|{visit.VisitId}|{node.Id}");

        string speaker = isPureNarration ? string.Empty : node.Speaker;
        string role = isPureNarration
            ? string.Empty
            : (isProtagonist
                ? "代理店主"
                : (string.Equals(node.Speaker, visit.DisplayName, StringComparison.Ordinal) ? visit.RoleTitle : ""));

        bool linearCanAdvance = dlg.Choices.Count == 0;
        string ctcSymbol = string.IsNullOrWhiteSpace(node.NextNodeId) ? "▸" : "▼";

        SetAvgBoxContent(
            speaker: speaker,
            role: role,
            isProtagonist: isProtagonist,
            text: isPureNarration ? narrationText : node.Text,
            signature: $"dlg|{visit.VisitId}|{node.Id}",
            allowsClickAdvance: linearCanAdvance,
            ctcSymbol: ctcSymbol,
            isNarration: isPureNarration);

        ClearContainer(_choiceList);
        if (dlg.Choices.Count > 0)
        {
            _choiceOverlay.Visible = true;
            int estStackHeight = 0;
            for (int i = 0; i < dlg.Choices.Count; i++)
            {
                var choice = dlg.Choices[i];
                var clean = ShopTheme.NormalizeQuotes(choice.Definition.Text).Trim();
                int estLines = Math.Max(1, (clean.Length + 25) / 26);
                estStackHeight += 22 + estLines * 22 + (i > 0 ? 8 : 0);
                _choiceList.AddChild(BuildAvgChoiceBanner(choice, i + 1));
            }

            bool needsScroll = dlg.Choices.Count > 4 || estStackHeight > 352;
            _choiceScroll.VerticalScrollMode = needsScroll
                ? ScrollContainer.ScrollMode.Auto
                : ScrollContainer.ScrollMode.Disabled;
            _choiceScroll.CustomMinimumSize = needsScroll ? new Vector2(0, 360) : Vector2.Zero;
        }
        else
        {
            _choiceOverlay.Visible = false;
        }
    }

    private Control BuildAvgChoiceBanner(EvaluatedChoice choice, int displayNumber)
    {
        var cleanText = ShopTheme.NormalizeQuotes(choice.Definition.Text).Trim();
        var rightTag = choice.IsAvailable
            ? FormatChoiceEffectTag(choice)
            : FormatChoiceUnavailableTag(choice, cleanText);

        var wrapper = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        wrapper.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        var btn = new Button
        {
            Disabled = !choice.IsAvailable,
            CustomMinimumSize = new Vector2(0, 44),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = choice.IsAvailable ? CursorShape.PointingHand : CursorShape.Arrow
        };
        btn.AddThemeStyleboxOverride("normal", MakeChoiceBox(ShopTheme.StageBg, ShopTheme.StageRuleStrong));
        btn.AddThemeStyleboxOverride("hover", MakeChoiceBox(ShopTheme.StageHover, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("pressed", MakeChoiceBox(ShopTheme.StampRedPressed, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("focus", MakeChoiceBox(ShopTheme.StageHover, ShopTheme.StageInkBrass));
        btn.AddThemeStyleboxOverride("disabled", MakeChoiceBox(ShopTheme.StageDisabled, ShopTheme.StageRule));
        btn.Pressed += () => PickDialogueChoice(choice);
        wrapper.AddChild(btn);

        var margin = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 11);
        margin.AddThemeConstantOverride("margin_bottom", 11);
        wrapper.AddChild(margin);

        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);

        var numColor = choice.IsAvailable ? ShopTheme.StageInkBrass : ShopTheme.InkMuted;
        var textColor = choice.IsAvailable ? ShopTheme.StageInk : ShopTheme.InkMuted;

        var numLbl = ShopTheme.MakeHeading($"{displayNumber}.", 16, numColor, ShopTheme.DialogueFontMedium);
        numLbl.CustomMinimumSize = new Vector2(22, 0);
        numLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        numLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(numLbl);

        var txtLbl = ShopTheme.MakeLabel(cleanText, 16, textColor, ShopTheme.DialogueFontRegular);
        txtLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        txtLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        txtLbl.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        txtLbl.AddThemeConstantOverride("line_spacing", 4);
        txtLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(txtLbl);

        Label? tagLbl = null;
        if (!string.IsNullOrWhiteSpace(rightTag))
        {
            var tagColor = choice.IsAvailable ? ShopTheme.StageInkBrass : ShopTheme.DangerInk;
            tagLbl = ShopTheme.MakeHeading(rightTag, 14, tagColor, ShopTheme.DialogueFontMedium);
            tagLbl.HorizontalAlignment = HorizontalAlignment.Right;
            tagLbl.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            tagLbl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            tagLbl.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(tagLbl);
        }

        if (choice.IsAvailable)
        {
            bool isHovered = false;
            bool isPressed = false;
            void UpdateChoiceColors()
            {
                if (isPressed && isHovered)
                {
                    numLbl.AddThemeColorOverride("font_color", Colors.White);
                    txtLbl.AddThemeColorOverride("font_color", Colors.White);
                    tagLbl?.AddThemeColorOverride("font_color", Colors.White);
                }
                else if (isHovered)
                {
                    numLbl.AddThemeColorOverride("font_color", ShopTheme.InkSecondary);
                    txtLbl.AddThemeColorOverride("font_color", ShopTheme.StageInk);
                    tagLbl?.AddThemeColorOverride("font_color", ShopTheme.InkSecondary);
                }
                else
                {
                    numLbl.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
                    txtLbl.AddThemeColorOverride("font_color", ShopTheme.StageInk);
                    tagLbl?.AddThemeColorOverride("font_color", ShopTheme.StageInkBrass);
                }
            }

            btn.MouseEntered += () => { isHovered = true; UpdateChoiceColors(); };
            btn.MouseExited += () => { isHovered = false; UpdateChoiceColors(); };
            btn.ButtonDown += () => { isPressed = true; UpdateChoiceColors(); };
            btn.ButtonUp += () => { isPressed = false; UpdateChoiceColors(); };
        }

        return wrapper;
    }

    private static StyleBoxFlat MakeChoiceBox(Color bg, Color border)
    {
        var box = ShopTheme.MakeBox(bg, border, ShopTheme.RadiusSmall, 0, 0, 1);
        box.ShadowColor = new Color(0f, 0f, 0f, 0.26f);
        box.ShadowSize = 6;
        box.ShadowOffset = new Vector2(0, 2);
        return box;
    }

    private string FormatChoiceEffectTag(EvaluatedChoice choice) =>
        choice.NetCashDelta != 0 ? ShopTheme.FormatSignedMoney(choice.NetCashDelta) : string.Empty;

    private string FormatChoiceUnavailableTag(EvaluatedChoice choice, string cleanText)
    {
        return choice.UnavailableKind switch
        {
            ChoiceUnavailableKind.MissingItem when !string.IsNullOrWhiteSpace(choice.RequiredItemId) =>
                FormatMissingItemTag(choice.RequiredItemId, Math.Max(1, choice.RequiredItemQty), cleanText),
            ChoiceUnavailableKind.InsufficientCash when choice.RequiredMinCash > 0 =>
                $"需现金 ¥{choice.RequiredMinCash}",
            _ => choice.UnavailableReason ?? "不可选"
        };
    }

    private string FormatMissingItemTag(string itemId, int reqQty, string cleanText)
    {
        var itemName = _session.Data.GetItem(itemId)?.Name ?? itemId;
        if (reqQty == 1 && cleanText.Contains(itemName, StringComparison.Ordinal))
        {
            return "无现货";
        }
        return reqQty > 1 ? $"缺 {itemName} ×{reqQty}" : $"缺 {itemName}";
    }

    private void PickDialogueChoice(EvaluatedChoice choice)
    {
        ChoiceSelectedForLog?.Invoke(choice.Definition.Text.Trim());
        _session.SelectDialogueChoice(choice.Index);
    }

    private void SetAvgBoxContent(
        string speaker,
        string role,
        bool isProtagonist,
        string text,
        string signature,
        bool allowsClickAdvance,
        string ctcSymbol,
        bool isNarration = false)
    {
        _namePlatePanel.Visible = !string.IsNullOrWhiteSpace(speaker);
        _speakerNameLabel.Text = speaker;
        _speakerNameLabel.AddThemeColorOverride("font_color", isProtagonist ? ShopTheme.NameplateGold : ShopTheme.NameplateText);
        _speakerRoleLabel.Text = role;
        _speakerRoleLabel.Visible = !string.IsNullOrWhiteSpace(role);
        _namePlatePanel.ResetSize();
        _dialogueLabel.AddThemeColorOverride("font_color", isNarration ? ShopTheme.InkSecondary : ShopTheme.StageInk);
        // Narration is "printed" voice; speech is spoken. Serif vs sans carries the distinction without colour.
        _dialogueLabel.AddThemeFontOverride("font", isNarration ? ShopTheme.FontSerif : ShopTheme.DialogueFontRegular);

        _lineAllowsClickAdvance = allowsClickAdvance;
        _ctcLabel.Text = ctcSymbol;
        _currentFullText = text;
        _dialogueLabel.Text = text;

        if (!string.Equals(_lastTextSignature, signature, StringComparison.Ordinal))
        {
            _lastTextSignature = signature;
            _autoWaitTimer = 0f;

            if (IsInstantTextForced || _settingsInstantText || !IsInsideTree())
            {
                FinishTypingCurrentLine();
            }
            else
            {
                _isTyping = true;
                _visibleCharsFloat = 0f;
                _dialogueLabel.VisibleCharacters = 0;
                _ctcLabel.Visible = false;
            }
        }
        else if (!_isTyping)
        {
            FinishTypingCurrentLine();
        }
    }

    private void FinishTypingCurrentLine()
    {
        _isTyping = false;
        _visibleCharsFloat = _currentFullText.Length;
        _dialogueLabel.VisibleCharacters = -1;
        _ctcLabel.Visible = _lineAllowsClickAdvance && !string.IsNullOrWhiteSpace(_ctcLabel.Text);
    }
}
