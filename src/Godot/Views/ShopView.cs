using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class ShopView : Control
{
    public event Action? OpenCommissionsRequested;
    public event Action? OpenStorageOverflowRequested;
    public event Action? OpenLedgerRequested;
    public event Action? OpenBacklogRequested;
    public event Action? OpenSettingsRequested;
    public event Action<string>? ChoiceSelectedForLog;

    public Func<bool>? IsOverlayBlockingInput { get; set; }
    internal bool IsUiHidden => _isUiHidden;
    internal bool IsItemDetailOpen => _itemDetailCard?.IsOpen == true;

#if DEBUG
    internal bool InstantTextMode { get; set; }
    private bool IsInstantTextForced => InstantTextMode;
    internal bool IsNameplateVisible => _namePlatePanel?.Visible ?? false;
    internal string CurrentPortraitKey => _lastPortraitKey;
    internal string CurrentPortraitExpression => _lastPortraitExpression;
    internal string CurrentPortraitTextureKey => _lastPortraitTextureKey;
    internal int CurrentDialogueFontSizePx => _dialogueFontSizePx;
    internal string DisplayedTime => _clock?.TimeText ?? "08:00";
    internal Color CurrentLightingVeilColor => _lightingVeil?.Color ?? ShopTheme.ClearVeil;
    internal Rect2 DialogueWindowGlobalRect => _avgWindow?.GetGlobalRect() ?? new Rect2();
    internal Rect2 AvgWindowGlobalRect => _avgWindow?.GetGlobalRect() ?? new Rect2();
    internal Rect2 CharacterStageGlobalRect => _characterStage?.GetGlobalRect() ?? new Rect2();
    internal Rect2 ChoiceOverlayGlobalRect => _choiceList?.GetGlobalRect() ?? new Rect2();
    internal Rect2 ChoiceViewportGlobalRect => _choiceScroll?.GetGlobalRect() ?? new Rect2();
    internal bool IsChoiceOverlayVisible => _choiceOverlay?.Visible ?? false;
    internal Rect2 TradeFeedGlobalRect => _tradeFeed?.GetGlobalRect() ?? new Rect2();
    internal Rect2 CabinetHeaderGlobalRect => _cabinetHeader?.GetGlobalRect() ?? new Rect2();
    internal int VisibleTradeFeedCount => _tradeFeed?.GetChildren().OfType<Control>().Count(c => c.Visible) ?? 0;
    internal string LastCashDeltaText => _lastCashDeltaText;
    internal int RenderedChoiceCount => _choiceList?.GetChildCount() ?? 0;
    internal StorageBoard CabinetBoard => _cabinetBoard;
    internal StorageBoard CounterBoard => _counterBoard;
    internal string? InspectedItemId => _itemDetailCard?.InspectedItemId;
    internal string? InspectedEntryKey => _itemDetailCard?.InspectedEntryKey;
    internal ItemDetailCard ItemDetailCard => _itemDetailCard;
    internal Rect2 ItemDetailGlobalRect => _itemDetailCard?.GetGlobalRect() ?? new Rect2();

    internal void SetSkipForTest(bool enabled) => SetSkipMode(enabled);

    internal List<string> GetRenderedChoiceTexts()
    {
        var list = new List<string>();
        if (_choiceList is null) return list;
        CollectLabelTexts(_choiceList, list);
        return list;
    }

    private static void CollectLabelTexts(Node node, List<string> acc)
    {
        if (node is Label lbl && !string.IsNullOrEmpty(lbl.Text))
        {
            acc.Add(lbl.Text);
        }
        for (int i = 0; i < node.GetChildCount(); i++)
        {
            CollectLabelTexts(node.GetChild(i), acc);
        }
    }
#else
    private static bool IsInstantTextForced => false;
#endif

    private const SessionChangeKind HudChangeMask =
        SessionChangeKind.Phase |
        SessionChangeKind.Economy |
        SessionChangeKind.Inventory |
        SessionChangeKind.Customer |
        SessionChangeKind.Dialogue |
        SessionChangeKind.Commissions;

    private const SessionChangeKind StorageChangeMask =
        SessionChangeKind.Phase |
        SessionChangeKind.Inventory |
        SessionChangeKind.Customer |
        SessionChangeKind.Dialogue |
        SessionChangeKind.Commissions;

    private GameSession _session = null!;

    // Ambient lighting & root UI chrome
    private ColorRect _bgGrade = null!;
    private ColorRect _lightingVeil = null!;
    private TextureRect _lampGlow = null!;
    private static Texture2D? _shopLampGlowTex;
    private Control _uiRoot = null!;
    private bool _isUiHidden;
    private OverlayMode _activeOverlay = OverlayMode.None;
    private string? _lastObservedVisitId;
    private bool _suppressNextDoorEnter;

    public void Bind(GameSession session)
    {
        if (_session is not null)
        {
            _session.NotificationRaised -= OnNotificationRaised;
        }
        _session = session;
        _session.NotificationRaised += OnNotificationRaised;
    }

    public override void _ExitTree()
    {
        if (_session is not null)
        {
            _session.NotificationRaised -= OnNotificationRaised;
        }
    }

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        MouseFilter = MouseFilterEnum.Stop;

        // Layer 0: Full-bleed 1990s rural shop scene
        var bgFallback = new ColorRect { Color = ShopTheme.PaperBg, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var shopBgTex = AssetCatalog.GetBackground("shop_bg");
        if (shopBgTex is not null)
        {
            var bgArt = new TextureRect
            {
                Texture = shopBgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(bgArt);
            ShopTheme.FillParent(bgArt);
        }

        _bgGrade = new ColorRect
        {
            Color = Colors.White,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _bgGrade.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul };
        AddChild(_bgGrade);
        ShopTheme.FillParent(_bgGrade);

        _lightingVeil = new ColorRect
        {
            Color = ShopTheme.ClearVeil,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_lightingVeil);
        ShopTheme.FillParent(_lightingVeil);

        // Layer 1: Standing Character Stage (Tachi-e tucked seamlessly behind AVG textbox)
        BuildCharacterStage();

        _lampGlow = new TextureRect
        {
            Texture = BuildShopLampGlow(),
            StretchMode = TextureRect.StretchModeEnum.Scale,
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 240f,
            OffsetTop = -250f,
            OffsetRight = 1076f,
            OffsetBottom = 560f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _lampGlow.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        AddChild(_lampGlow);

        // Layer 2: Diegetic HUD + Wooden Counter & Cabinet + AVG Layer
        _uiRoot = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_uiRoot);
        ShopTheme.FillParent(_uiRoot);

        BuildTopHud();
        BuildCabinetRack();
        BuildMorningDesk();
        BuildFloatingChoices();
        BuildAvgDialogueLayer();
        BuildWoodenShopLayout();
        BuildFloatingFeed();
        BuildItemDetailCard();
    }

    private void BuildWoodenShopLayout()
    {
        _storage.Layout = new StorageLayout(_session.State, _session.Data.GetItem);
        _storage.Layout.Sync();
        _storage.IsBlocked = () => !Visible || _isUiHidden || IsOverlayBlockingInput?.Invoke() == true;
        _storage.LayoutChanged = () =>
        {
            RefreshWallRack(_session.State);
            RefreshCounterButtons();
        };
        _storage.ItemClicked = OnStorageItemClicked;
        _storage.EmptyClicked = () => DismissItemDetail(playSfx: true);
        _storage.DragStarted = () => DismissItemDetail(playSfx: false);

        ConfigureWoodenHudAndFooter();
        ConfigureStageAndDialogueWood();
        BuildWoodenCounter();
        AttachCabinetBoard();
    }

    public void ResetPlaybackModes() => DisableAutoSkip();

    public void ResetSceneState()
    {
        DisableAutoSkip();
        ResetDeclineConfirmation();
        DismissItemDetail(playSfx: false);
        _storage.Cancel();
        ResetHudFeedbackState();
        ResetPortraitContinuity();
        _lastObservedVisitId = null;
        _suppressNextDoorEnter = true;
        _lastAnimToken = string.Empty;
        _lastTextSignature = string.Empty;
        _isTyping = false;
    }

    public void ApplySettings(GameSettings settings)
    {
        _settingsInstantText = settings.IsInstantText();
        _charsPerSecond = _settingsInstantText ? 52f : settings.GetCharsPerSecond();
        _autoHoldMultiplier = settings.GetAutoHoldMultiplier();
        _dialogueFontSizePx = settings.GetDialogueFontSizePx();
        _dialogueLineSpacingPx = settings.GetDialogueLineSpacingPx();

        if (_dialogueLabel is not null && IsInstanceValid(_dialogueLabel))
        {
            _dialogueLabel.AddThemeFontSizeOverride("font_size", _dialogueFontSizePx);
            _dialogueLabel.AddThemeConstantOverride("line_spacing", _dialogueLineSpacingPx);
        }

        if (_settingsInstantText && _isTyping)
        {
            FinishTypingCurrentLine();
        }
        UpdateDialogueGeometry();
    }

    public void SetActiveOverlay(OverlayMode mode)
    {
        _activeOverlay = mode;
        if (mode != OverlayMode.None)
        {
            DismissItemDetail(playSfx: false);
            _storage.Cancel();
            ResetDeclineConfirmation();
        }
    }

    private bool IsStorageDragging =>
        _storage.DragKey is not null || (IsInsideTree() && GetViewport().GuiIsDragging());

    private bool IsInteractiveStageActive =>
        _session is not null &&
        _session.State.CurrentVisit is not null &&
        _session.State.Phase is GamePhase.MorningBriefing
            or GamePhase.CustomerServe
            or GamePhase.ClosingSettlement
            or GamePhase.AfterHours;

    public override void _Process(double delta)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        float dt = (float)delta;
        ProcessTradeConfirmations(dt);
        AlignPortraitToFloor();
        if (IsOverlayBlockingInput?.Invoke() == true)
        {
            if (IsItemDetailOpen)
            {
                DismissItemDetail(playSfx: false);
            }
            return;
        }
        if (IsStorageDragging) return;
        ProcessDialogueStep(dt);
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || _session is null) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (IsStorageDragging) return;

        if (_isUiHidden)
        {
            if (@event is InputEventMouseButton { Pressed: true } ||
                @event is InputEventKey { Pressed: true, Echo: false })
            {
                SetUiHidden(false);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (IsItemDetailOpen)
        {
            if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } ||
                @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            {
                DismissItemDetail(playSfx: true);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.Right && IsInteractiveStageActive && IsStoryDialogueActive())
            {
                SetUiHidden(true);
                GetViewport().SetInputAsHandled();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp &&
                     _session.State.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe or GamePhase.ClosingSettlement or GamePhase.AfterHours &&
                     mb.Position.X <= Size.X * 0.67f)
            {
                DisableAutoSkip();
                OpenBacklogRequested?.Invoke();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!Visible || _session is null || _isUiHidden) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (IsStorageDragging) return;

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (IsItemDetailOpen)
            {
                DismissItemDetail(playSfx: true);
                AcceptEvent();
                return;
            }

            if (IsInteractiveStageActive)
            {
                HandleDialogueClickOrAdvance();
                AcceptEvent();
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || _session is null) return;
        if (IsOverlayBlockingInput?.Invoke() == true) return;
        if (IsStorageDragging) return;

        if (_isUiHidden)
        {
            if (@event is InputEventMouseButton { Pressed: true } ||
                @event is InputEventKey { Pressed: true, Echo: false })
            {
                SetUiHidden(false);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (IsItemDetailOpen)
            {
                DismissItemDetail(playSfx: true);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (IsInteractiveStageActive)
            {
                HandleDialogueClickOrAdvance();
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } keyEvent &&
            keyEvent.Keycode is Key.Space or Key.Enter or Key.KpEnter)
        {
            if (IsItemDetailOpen)
            {
                DismissItemDetail(playSfx: true);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (IsInteractiveStageActive)
            {
                HandleDialogueClickOrAdvance();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void Refresh(SessionChangeKind changes = SessionChangeKind.All)
    {
        if (_session is null || changes == SessionChangeKind.None) return;
        var st = _session.State;

        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Inventory | SessionChangeKind.Customer | SessionChangeKind.Dialogue)) != 0)
        {
            _storage.Cancel();
        }
        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Customer)) != 0)
        {
            DismissItemDetail(playSfx: false);
        }
        if ((changes & (SessionChangeKind.Phase | SessionChangeKind.Customer | SessionChangeKind.Dialogue)) != 0)
        {
            SetUiHidden(false);
            ResetDeclineConfirmation();
        }

        if ((changes & HudChangeMask) != 0)
        {
            RefreshTopHud(st, changes);
        }

        if (changes == SessionChangeKind.All || (changes & StorageChangeMask) != 0)
        {
            RefreshWallRack(st);
        }
        SyncItemDetailAfterRefresh();

        RefreshCounterButtons();
        ClearContainer(_choiceList);
        UpdateDialogueGeometry();
        _wallRack.Visible = true;

        if (st.Period == DayPeriod.Night)
        {
            _bgGrade.Color = new Color("4C5B7A");
            _lightingVeil.Color = ShopTheme.NightVeil;
            _lightingVeil.Modulate = new Color(1f, 1f, 1f, 0.42f);
            _lampGlow.Modulate = new Color(1f, 1f, 1f, 0.92f);
        }
        else if (st.Period == DayPeriod.Closing)
        {
            _bgGrade.Color = new Color("C99B6B");
            _lightingVeil.Color = ShopTheme.DuskVeil;
            _lightingVeil.Modulate = new Color(1f, 1f, 1f, 0.36f);
            _lampGlow.Modulate = new Color(1f, 1f, 1f, 0.50f);
        }
        else
        {
            _bgGrade.Color = Colors.White;
            _lightingVeil.Color = ShopTheme.ResolveLightingVeil(st.Period, st.Moment);
            _lightingVeil.Modulate = Colors.White;
            _lampGlow.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        if (st.CurrentVisit is not null &&
            st.Phase is GamePhase.MorningBriefing or GamePhase.CustomerServe or GamePhase.ClosingSettlement or GamePhase.AfterHours)
        {
            _morningDesk.Visible = false;
            _characterStage.Visible = true;
            _avgLayer.Visible = true;

            var v = st.CurrentVisit;
            bool isNewVisit = !string.Equals(_lastObservedVisitId, v.VisitId, StringComparison.Ordinal);
            if (isNewVisit)
            {
                if (!_suppressNextDoorEnter &&
                    st.Phase == GamePhase.CustomerServe &&
                    !Sfx.WasPlayedWithin(SfxId.ShutterOpen, 450))
                {
                    Sfx.Play(SfxId.DoorEnter);
                }
                _lastObservedVisitId = v.VisitId;
            }
            _suppressNextDoorEnter = false;

            bool isStory = v.Kind == VisitKind.StoryDialogue && _session.ActiveDialogue is not null;
            string nextPortraitKey = isStory && !string.IsNullOrWhiteSpace(_session.ActiveDialogue!.CurrentNode.PortraitKey)
                ? _session.ActiveDialogue.CurrentNode.PortraitKey
                : v.PortraitKey;
            bool switchingCharacter = !string.Equals(_lastPortraitKey, nextPortraitKey, StringComparison.Ordinal);

            _wallRack.Visible = true;
            MoveCharacterStage(190f, immediate: switchingCharacter);

            if (isStory && _session.ActiveDialogue is not null)
            {
                RenderStoryDialogueStage(v, _session.ActiveDialogue);
            }
            else
            {
                DisableAutoSkip();
                _choiceOverlay.Visible = false;
                RenderTradeStage(v);
            }
        }
        else if (st.Phase == GamePhase.MorningBriefing)
        {
            DisableAutoSkip();
            _characterStage.Visible = false;
            _wallRack.Visible = true;
            _choiceOverlay.Visible = false;
            _avgLayer.Visible = false;
            _morningDesk.Visible = true;
            _lastObservedVisitId = null;
            _suppressNextDoorEnter = false;
            ResetPortraitContinuity();
            RefreshMorningDesk(st);
        }
        else
        {
            DisableAutoSkip();
            _characterStage.Visible = false;
            _wallRack.Visible = true;
            _morningDesk.Visible = false;
            _choiceOverlay.Visible = false;
            _avgLayer.Visible = false;
            _lastObservedVisitId = null;
            _suppressNextDoorEnter = false;
            ResetPortraitContinuity();
        }
    }

    private static Texture2D BuildShopLampGlow()
    {
        if (_shopLampGlowTex is not null) return _shopLampGlowTex;
        var gradient = new Gradient
        {
            Colors = new[]
            {
                new Color(1.00f, 0.88f, 0.62f, 0.72f),
                new Color(1.00f, 0.74f, 0.42f, 0.34f),
                new Color(0.95f, 0.62f, 0.30f, 0.12f),
                new Color(0.90f, 0.56f, 0.26f, 0.00f)
            },
            Offsets = new[] { 0f, 0.16f, 0.52f, 1f }
        };
        _shopLampGlowTex = new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.50f, 0.42f),
            FillTo = new Vector2(0.50f, 0.00f),
            Width = 256,
            Height = 256
        };
        return _shopLampGlowTex;
    }

    private static void ClearContainer(Container? container)
    {
        ShopTheme.ClearChildrenImmediate(container);
    }

    public static string CategoryLabel(ItemCategory category) => category switch
    {
        ItemCategory.Daily => "日用百货",
        ItemCategory.Food => "食品副食",
        ItemCategory.Appliance => "家电照明",
        ItemCategory.Collectible => "老物件收藏",
        ItemCategory.Material => "原料配件",
        ItemCategory.Memorial => "街坊留念",
        _ => "杂项"
    };
}
