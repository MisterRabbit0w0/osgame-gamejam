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
    private string _lastPortraitExpression = string.Empty;
    private string _lastPortraitTextureKey = string.Empty;
    private string _lastAnimToken = string.Empty;
    private float _targetStageX = 415f;
    private const float StageBaseY = 18f;
    private Tween? _stageTween;
    private Tween? _emoteTween;
    private static readonly Dictionary<string, Texture2D> TrimmedPortraits = new(StringComparer.Ordinal);

    // Top-right wooden choice container (for pure-text, 0-cash handoff, and dialogue commission choices)
    private VBoxContainer _choiceOverlay = null!;
    private ScrollContainer _choiceScroll = null!;
    private VBoxContainer _choiceList = null!;

    // Bottom Wooden AVG Dialogue Layer
    private Control _avgLayer = null!;
    private PanelContainer _namePlatePanel = null!;
    private Label _speakerNameLabel = null!;
    private Panel _avgWindow = null!;
    private Label _dialogueLabel = null!;
    private Label _ctcLabel = null!;
    private Tween? _ctcTween;

    // Playback State
    private bool _lineAllowsClickAdvance;

    // Typewriter state
    private string _currentFullText = string.Empty;
    private string _lastTextSignature = string.Empty;
    private float _visibleCharsFloat;
    private bool _isTyping;
    private float _charsPerSecond = 52f;
    private bool _settingsInstantText;
    private int _dialogueFontSizePx = 20;
    private int _dialogueLineSpacingPx = 7;

    private void ResetPortraitContinuity()
    {
        _lastPortraitKey = string.Empty;
        _lastPortraitExpression = string.Empty;
        _lastPortraitTextureKey = string.Empty;
    }

    private void BuildCharacterStage()
    {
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

        _avgWindow = new Panel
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
        _avgWindow.GuiInput += OnAvgWindowGuiInput;
        _avgLayer.AddChild(_avgWindow);

        _dialogueLabel = ShopTheme.MakeLabel("", _dialogueFontSizePx, ShopTheme.StageInk, ShopTheme.FontNarrative);
        _dialogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _dialogueLabel.MaxLinesVisible = 3;
        _dialogueLabel.ClipText = true;
        _dialogueLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogueLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dialogueLabel.MouseFilter = MouseFilterEnum.Ignore;
        _dialogueLabel.AddThemeConstantOverride("line_spacing", ResolveEffectiveDialogueLineSpacing());
        _avgWindow.AddChild(_dialogueLabel);
        ShopTheme.FillParent(_dialogueLabel);
        _dialogueLabel.OffsetLeft = 20;
        _dialogueLabel.OffsetRight = -20;
        _dialogueLabel.OffsetTop = 10;
        _dialogueLabel.OffsetBottom = -10;

        _ctcLabel = ShopTheme.MakeLabel("▼", 14, ShopTheme.StageInkBrass);
        _ctcLabel.MouseFilter = MouseFilterEnum.Ignore;
        _avgWindow.AddChild(_ctcLabel);
        _ctcLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        _ctcLabel.OffsetLeft = -20;
        _ctcLabel.OffsetRight = -8;
        _ctcLabel.OffsetTop = -20;
        _ctcLabel.OffsetBottom = -2;

        _namePlatePanel = new PanelContainer
        {
            Name = "SpeakerNameplate",
            Position = new Vector2(24, 0),
            CustomMinimumSize = new Vector2(96, 34),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _avgLayer.AddChild(_namePlatePanel);

        _speakerNameLabel = ShopTheme.MakeHeading("", 18, ShopTheme.StageInk);
        _speakerNameLabel.Name = "SpeakerName";
        _speakerNameLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _speakerNameLabel.VerticalAlignment = VerticalAlignment.Center;
        _speakerNameLabel.MouseFilter = MouseFilterEnum.Ignore;
        _namePlatePanel.AddChild(_speakerNameLabel);

        StartCtcPulse();
    }

    private void ConfigureStageAndDialogueWood()
    {
        // The sketch's left stage is two thirds of the screen; the cabinet is the right third.
        _stageClipMask.AnchorRight = 0.67f;
        _stageClipMask.AnchorBottom = 0.73f;
        _stageClipMask.OffsetBottom = 0;
        _characterStage.Size = new Vector2(450, 570);

        _avgLayer.AnchorRight = 0.67f;
        _avgLayer.AnchorTop = 0.68f;
        _avgLayer.AnchorBottom = 0.68f;
        _avgLayer.OffsetTop = -160;
        _avgLayer.OffsetBottom = 0;
        _avgLayer.OffsetLeft = 20;
        _avgLayer.OffsetRight = -20;
        _avgWindow.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("655340"), 20, 10));
        UpdateDialogueGeometry();
        _namePlatePanel.AddThemeStyleboxOverride("panel", WoodSurface.Make(new Color("9F8464"), 16, 3));
    }

    private int ResolveEffectiveDialogueLineSpacing()
    {
        // SourceHan OTFs have taller built-in vertical line metrics (~1.48em) than macOS Hiragino (~1.05em),
        // so use restrained extra line spacing to keep 3-line dialogue dense and well-proportioned.
        bool isBundledFont = ShopTheme.FontNarrative is FontFile;
        if (isBundledFont)
        {
            return _dialogueFontSizePx >= 23 ? 1 : 2;
        }
        return _dialogueLineSpacingPx;
    }

    private void UpdateDialogueGeometry()
    {
        if (_avgLayer is null || _dialogueLabel is null) return;
        int effSpacing = ResolveEffectiveDialogueLineSpacing();
        float lineHeight = ShopTheme.FontNarrative.GetHeight(_dialogueFontSizePx);
        float height = Mathf.Ceil(lineHeight * 3 + effSpacing * 2 + 20);
        _avgLayer.AnchorTop = 0.72f;
        _avgLayer.AnchorBottom = 0.72f;
        _avgLayer.OffsetTop = -height - 32;
        _avgLayer.OffsetBottom = 0;

        if (_choiceOverlay is not null)
        {
            _choiceOverlay.AnchorLeft = 0.67f;
            _choiceOverlay.AnchorRight = 0.67f;
            _choiceOverlay.OffsetLeft = -420;
            _choiceOverlay.OffsetRight = -20;
            _choiceOverlay.AnchorTop = 0f;
            _choiceOverlay.OffsetTop = 176;
            _choiceOverlay.AnchorBottom = 0.72f;
            _choiceOverlay.OffsetBottom = -height - 8;
        }
        FitDialogueLabelToBox();
    }

    /// <summary>
    /// Defensive auto-fit inside the fixed 3-line AVG box: keeps normal/3-line copy untouched,
    /// and if an unusually long or hot-overridden line ever wraps past 3 lines, gently steps
    /// font size down (or unlocks 4 compact lines) so text is never silently clipped.
    /// </summary>
    private void FitDialogueLabelToBox()
    {
        if (_dialogueLabel is null || !IsInstanceValid(_dialogueLabel)) return;
        int baseSpacing = ResolveEffectiveDialogueLineSpacing();
        int fitSize = _dialogueFontSizePx;
        _dialogueLabel.MaxLinesVisible = 3;
        _dialogueLabel.AddThemeFontOverride("font", ShopTheme.FontNarrative);
        _dialogueLabel.AddThemeFontSizeOverride("font_size", fitSize);
        _dialogueLabel.AddThemeConstantOverride("line_spacing", baseSpacing);

        if (string.IsNullOrEmpty(_dialogueLabel.Text) || _dialogueLabel.Size.X < 64f) return;

        while (_dialogueLabel.GetLineCount() > 3 && fitSize > 17)
        {
            fitSize--;
            _dialogueLabel.AddThemeFontSizeOverride("font_size", fitSize);
        }

        if (_dialogueLabel.GetLineCount() > 3)
        {
            _dialogueLabel.MaxLinesVisible = 4;
            _dialogueLabel.AddThemeConstantOverride("line_spacing", -2);
        }
    }

#if DEBUG
    internal void SetDialoguePreviewTextForCapture(string text)
    {
        _currentFullText = text;
        _dialogueLabel.Text = text;
        _dialogueLabel.VisibleCharacters = -1;
        FitDialogueLabelToBox();
    }
#endif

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
        if (!_isTyping) return;
        _visibleCharsFloat += _charsPerSecond * dt;
        int count = (int)_visibleCharsFloat;
        if (count >= _currentFullText.Length)
        {
            FinishTypingCurrentLine();
        }
        else
        {
            _dialogueLabel.VisibleCharacters = count;
        }
    }

    private bool IsStoryDialogueActive() =>
        _session is not null &&
        _session.State.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours &&
        _session.State.CurrentVisit is { Kind: VisitKind.StoryDialogue } &&
        _session.ActiveDialogue is not null;

    private void OnAvgWindowGuiInput(InputEvent @event)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (IsStorageDragging) return;

        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (IsItemDetailOpen)
                {
                    DismissItemDetail(playSfx: true);
                    AcceptEvent();
                    return;
                }
                HandleDialogueClickOrAdvance();
                AcceptEvent();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && IsInteractiveStageActive)
            {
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
            Sfx.Play(SfxId.DialogueAdvance, -3f);
            FinishTypingCurrentLine();
            return;
        }

        if (IsStoryDialogueActive())
        {
            if (_session.ActiveDialogue is { Choices.Count: > 0 })
            {
                return;
            }

            Sfx.Play(SfxId.DialogueAdvance);
            _session.AdvanceDialogue();
        }
        else if (_session.IsInPostTradeDialogue)
        {
            bool isDeparting = _session.State.CurrentVisit is { HasMorePostTradeLines: false };
            Sfx.Play(isDeparting ? SfxId.DoorLeave : SfxId.DialogueAdvance);
            _session.AdvancePostTradeDialogue();
        }
    }

    private void SetUiHidden(bool hidden)
    {
        _isUiHidden = hidden;
        if (hidden)
        {
            DismissItemDetail(playSfx: false);
            _storage.Cancel();
        }
        if (_uiRoot is not null)
        {
            _uiRoot.Visible = !hidden;
        }
        if (_stageClipMask is not null)
        {
            _stageClipMask.OffsetBottom = 0;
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

    private static Texture2D ResolveTrimmedPortrait(Texture2D tex, string cacheKey)
    {
        if (!string.IsNullOrEmpty(cacheKey) && TrimmedPortraits.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var used = tex.GetImage().GetUsedRect();
        Texture2D resolved = used.HasArea() ? new AtlasTexture { Atlas = tex, Region = used } : tex;
        if (!string.IsNullOrEmpty(cacheKey))
        {
            TrimmedPortraits[cacheKey] = resolved;
        }
        return resolved;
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
        _lastPortraitExpression = normalizedExpression;

        var (tex, resolvedKey) = AssetCatalog.GetCharacterPortraitWithKey(portraitKey, normalizedExpression, fallbackPortraitKey);
        _lastPortraitTextureKey = resolvedKey;
        var targetTint = isProtagonistSpeaking
            ? new Color(0.68f, 0.65f, 0.62f, 1.0f)
            : Colors.White;

        if (tex is not null)
        {
            _portraitTexture.Texture = ResolveTrimmedPortrait(tex, resolvedKey);
            AlignPortraitToFloor();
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
        bool isProtagonist = !isPureNarration && string.Equals(node.Speaker, "李霏", StringComparison.Ordinal);
        string portraitKey = !string.IsNullOrWhiteSpace(node.PortraitKey) ? node.PortraitKey : visit.PortraitKey;
        var glyph = string.IsNullOrEmpty(visit.DisplayName) ? "客" : visit.DisplayName[..1];

        string eventKey = string.IsNullOrWhiteSpace(visit.ScheduledEventId) ? dlg.Graph.Id : visit.ScheduledEventId;

        UpdateCharacterSprite(
            portraitKey,
            node.Expression,
            visit.PortraitKey,
            glyph,
            isProtagonist,
            $"story|{visit.VisitId}|{eventKey}|{node.Id}");

        string speaker = isPureNarration ? string.Empty : node.Speaker;

        bool linearCanAdvance = dlg.Choices.Count == 0;
        string ctcSymbol = !linearCanAdvance
            ? string.Empty
            : (string.IsNullOrWhiteSpace(node.NextNodeId) ? "▶" : "▼");

        SetAvgBoxContent(
            speaker: speaker,
            isProtagonist: isProtagonist,
            text: isPureNarration ? narrationText : node.Text,
            signature: $"dlg|{visit.VisitId}|{eventKey}|{node.Id}",
            allowsClickAdvance: linearCanAdvance,
            ctcSymbol: ctcSymbol,
            isNarration: isPureNarration);

        var storyTrade = ResolveActiveStoryTrade();
        if (dlg.Choices.Count > 0 && storyTrade is null)
        {
            RenderTopRightChoices(dlg.Choices);
        }
        else
        {
            ClearContainer(_choiceList);
            _choiceOverlay.Visible = false;
        }
    }

    private void RenderTopRightChoices(IReadOnlyList<EvaluatedChoice> choices)
    {
        ClearContainer(_choiceList);
        int estStackHeight = 0;
        for (int i = 0; i < choices.Count; i++)
        {
            var choice = choices[i];
            var clean = ShopTheme.NormalizeQuotes(choice.Definition.Text).Trim();
            int estLines = Math.Max(1, (clean.Length + 19) / 20);
            estStackHeight += 20 + estLines * 22 + (i > 0 ? 8 : 0);
            _choiceList.AddChild(BuildWoodenChoiceBanner(choice));
        }

        bool needsScroll = choices.Count > 3 || estStackHeight > 210;
        _choiceScroll.SizeFlagsVertical = needsScroll ? SizeFlags.ExpandFill : SizeFlags.ShrinkEnd;
        _choiceScroll.VerticalScrollMode = needsScroll
            ? ScrollContainer.ScrollMode.Auto
            : ScrollContainer.ScrollMode.Disabled;
        _choiceScroll.MouseFilter = needsScroll ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        _choiceScroll.CustomMinimumSize = needsScroll ? new Vector2(0, 210) : Vector2.Zero;
        _choiceOverlay.Visible = true;
    }

    private Control BuildWoodenChoiceBanner(EvaluatedChoice choice)
    {
        var cleanText = ShopTheme.NormalizeQuotes(choice.Definition.Text).Trim();
        var rightTag = choice.IsAvailable
            ? FormatChoiceEffectTag(choice)
            : FormatChoiceUnavailableTag(choice, cleanText);

        var wrapper = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 42),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        wrapper.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        var btn = new Button
        {
            Name = $"DialogueChoiceButton_{choice.Index}",
            Disabled = !choice.IsAvailable,
            CustomMinimumSize = new Vector2(0, 42),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = choice.IsAvailable ? CursorShape.PointingHand : CursorShape.Arrow
        };
        btn.AddThemeStyleboxOverride("normal", WoodSurface.MakeMargins(new Color("7E664E"), 0, 0, 0, 0));
        btn.AddThemeStyleboxOverride("hover", WoodSurface.MakeMargins(new Color("B69167"), 0, 0, 0, 0));
        btn.AddThemeStyleboxOverride("pressed", WoodSurface.MakeMargins(new Color("9C7240"), 0, 0, 0, 0));
        btn.AddThemeStyleboxOverride("focus", WoodSurface.MakeMargins(new Color("B69167"), 0, 0, 0, 0));
        btn.AddThemeStyleboxOverride("disabled", WoodSurface.MakeMargins(new Color("564B40"), 0, 0, 0, 0));
        btn.Pressed += () =>
        {
            if (!ChoiceHasNotificationSfx(choice))
            {
                Sfx.Play(SfxId.DialogueAdvance);
            }
            PickDialogueChoice(choice);
        };
        wrapper.AddChild(btn);

        var margin = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 9);
        margin.AddThemeConstantOverride("margin_bottom", 9);
        wrapper.AddChild(margin);

        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);

        var textColor = choice.IsAvailable ? ShopTheme.StageInk : ShopTheme.StageInkMuted;
        var txtLbl = ShopTheme.MakeLabel(cleanText, 15, textColor);
        txtLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        txtLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        txtLbl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        txtLbl.AddThemeConstantOverride("line_spacing", 4);
        txtLbl.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(txtLbl);

        Label? tagLbl = null;
        if (!string.IsNullOrWhiteSpace(rightTag))
        {
            var tagColor = choice.IsAvailable ? ShopTheme.StageInkBrass : new Color("F29D8B");
            tagLbl = ShopTheme.MakeHeading(rightTag, 13, tagColor);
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
                    txtLbl.AddThemeColorOverride("font_color", Colors.White);
                    tagLbl?.AddThemeColorOverride("font_color", Colors.White);
                }
                else if (isHovered)
                {
                    txtLbl.AddThemeColorOverride("font_color", Colors.White);
                    tagLbl?.AddThemeColorOverride("font_color", new Color("FFF2D1"));
                }
                else
                {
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

    private static bool ChoiceHasNotificationSfx(EvaluatedChoice choice) =>
        choice.Definition.Actions.Any(a => a.Type is
            DialogueActionType.AdjustCash or
            DialogueActionType.GivePlayerItem or
            DialogueActionType.TakePlayerItem or
            DialogueActionType.GiveMemorial or
            DialogueActionType.StartCommission);

    private static string FormatChoiceEffectTag(EvaluatedChoice choice) =>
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

    private void AlignPortraitToFloor()
    {
        if (_portraitTexture?.Texture is null || _stageClipMask is null || _characterStage is null) return;
        var textureSize = _portraitTexture.Texture.GetSize();
        if (textureSize.X <= 0f || textureSize.Y <= 0f) return;
        float bottom = _stageClipMask.Size.Y - _characterStage.Position.Y;
        if (bottom <= 0f) return;
        float scale = Mathf.Min(450f / textureSize.X, bottom / textureSize.Y);
        var size = textureSize * scale;
        _portraitTexture.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        _portraitTexture.Position = new Vector2((450f - size.X) / 2f, bottom - size.Y);
        _portraitTexture.Size = size;
    }

    private void PickDialogueChoice(EvaluatedChoice choice)
    {
        ChoiceSelectedForLog?.Invoke(choice.Definition.Text.Trim());
        _session.SelectDialogueChoice(choice.Index);
    }

    private void SetAvgBoxContent(
        string speaker,
        bool isProtagonist,
        string text,
        string signature,
        bool allowsClickAdvance,
        string ctcSymbol,
        bool isNarration = false)
    {
        _namePlatePanel.Visible = !string.IsNullOrWhiteSpace(speaker);
        _speakerNameLabel.Text = speaker;
        _speakerNameLabel.AddThemeColorOverride("font_color", isProtagonist ? ShopTheme.StageInkBrass : ShopTheme.StageInk);
        _namePlatePanel.ResetSize();
        _dialogueLabel.AddThemeColorOverride("font_color", isNarration ? new Color("E4DACB") : ShopTheme.StageInk);

        _lineAllowsClickAdvance = allowsClickAdvance;
        _ctcLabel.Text = ctcSymbol;
        _currentFullText = text;
        _dialogueLabel.Text = text;
        FitDialogueLabelToBox();

        if (!string.Equals(_lastTextSignature, signature, StringComparison.Ordinal))
        {
            _lastTextSignature = signature;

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
                _avgWindow.MouseDefaultCursorShape = CursorShape.PointingHand;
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
        _avgWindow.MouseDefaultCursorShape = _lineAllowsClickAdvance ? CursorShape.PointingHand : CursorShape.Arrow;
    }
}
