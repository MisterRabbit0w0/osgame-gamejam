using Godot;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.GodotUI.Views;

public partial class TitleView : Control
{
    private const string Art = "res://assets/sprites/main_menu_book/";
    private static readonly Vector2 StageSize = new(640, 360);
    private static readonly Vector2 BookPosition = new(212, 44);
    private static readonly Vector2 CoverFocus = StageSize / 2;
    private static readonly Vector2 BookmarkFocus = new(417, 113);
    private const float BookmarkZoom = 2.3f;
    private const int TextScale = 4;
    private const int PageCount = 3;
    private const int SlotsPerPage = 3;

    public event Action? StartNewGameRequested;
    public event Action<string>? LoadSaveRequested;
    public event Action<string>? DeleteSaveRequested;
    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;

    private readonly SaveSlotSummary?[,] _pages = new SaveSlotSummary?[PageCount, SlotsPerPage];
    private readonly TextureRect[] _ribbons = new TextureRect[SlotsPerPage];
    private readonly Label[] _ribbonTags = new Label[SlotsPerPage];
    private readonly Button[] _bookmarkButtons = new Button[SlotsPerPage];
    private readonly Label[] _details = new Label[SlotsPerPage];
    private readonly Tween?[] _ribbonMoves = new Tween?[SlotsPerPage];
    private SaveSlotSummary? _mostRecentSlot;

    private Control _stage = null!, _world = null!, _cover = null!, _closeup = null!;
    private TextureRect _desk = null!;
    private TextureRect _closedBook = null!, _flip = null!;
    private ColorRect _fade = null!;
    private Button _coverContinue = null!, _coverStart = null!, _coverLoad = null!, _coverSettings = null!, _coverQuit = null!;
    private Button _prevPageBtn = null!, _nextPageBtn = null!;
    private Label _pageLabel = null!;
    private Button _loadBookmark = null!, _delete = null!;
    private Tween? _motion;
    private Vector2 _focus = CoverFocus;
    private float _zoom = 1;
    private int _currentPage;
    private int _previousPage;
    private int _selected;
    private int _previousSelection;
    private bool _deleteArmed;
    private bool _lookingAtBookmarks;

    public bool IsStarting { get; private set; }
    public bool IsLookingAtBookmarks => _lookingAtBookmarks;
#if DEBUG
    internal int CurrentBookmarkPage => _currentPage;
#endif

    public override void _Ready()
    {
        ShopTheme.FillParent(this);
        ClipContents = true;

        _stage = AddGroup(this);
        _world = AddGroup(_stage);
        _world.TextureFilter = TextureFilterEnum.Nearest;

        _desk = AddArt(_world, AssetCatalog.LoadTexture(Art + "desk.png"), Vector2.Zero);
        _desk.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        _desk.StretchMode = TextureRect.StretchModeEnum.Tile;
        _desk.TextureRepeat = TextureRepeatEnum.Mirror;

        for (int i = 0; i < SlotsPerPage; i++)
        {
            Vector2 position = RibbonPosition(i);
            _ribbons[i] = AddArt(_world, AssetCatalog.LoadTexture($"{Art}bookmark_{i + 1}.png"), position);

            var tag = ShopTheme.MakeHeading("", 8 * TextScale, new Color("FFF6E8"));
            tag.Name = $"BookmarkRibbonTag_{i + 1}";
            tag.Position = new Vector2(13, 0);
            tag.Size = new Vector2(16, 16) * TextScale;
            tag.Scale = Vector2.One / TextScale;
            tag.HorizontalAlignment = HorizontalAlignment.Center;
            tag.VerticalAlignment = VerticalAlignment.Center;
            tag.TextureFilter = TextureFilterEnum.Linear;
            tag.MouseFilter = MouseFilterEnum.Ignore;
            tag.Visible = false;
            _ribbons[i].AddChild(tag);
            _ribbonTags[i] = tag;
        }

        _closedBook = AddArt(_world, AssetCatalog.LoadTexture(Art + "book_body.png"), BookPosition);
        _flip = AddArt(_world, null, BookPosition - new Vector2(183, 52));
        _flip.Hide();

        _cover = AddGroup(_world);
        _coverContinue = AddButton(_cover, "ContinueButton", "继续游戏", new Rect2(255, 132, 114, 16), ContinueMostRecentSave, 11);
        _coverContinue.Visible = false;
        _coverStart = AddButton(_cover, "StartButton", "开始游戏", new Rect2(255, 133, 114, 20), StartNewGame, 13);
        _coverLoad = AddButton(_cover, "LoadSlotsButton", "存档", new Rect2(255, 153, 114, 20), () => ShowBookmarks(true), 13);
        _coverSettings = AddButton(_cover, "SettingsButton", "设置", new Rect2(255, 173, 114, 20), () => OpenSettingsRequested?.Invoke(), 13);
        _coverQuit = AddButton(_cover, "QuitButton", "退出", new Rect2(255, 193, 114, 20), () => QuitRequested?.Invoke(), 13);

        _closeup = AddGroup(_world);

        _prevPageBtn = AddButton(_closeup, "BookmarkPrevPageButton", "‹", new Rect2(399, 48, 28, 16), () => TurnBookmarkPage(-1), 11);
        _pageLabel = ShopTheme.MakeHeading("1 / 3", 9 * TextScale, new Color("45281e"));
        _pageLabel.Name = "BookmarkPageLabel";
        _pageLabel.Position = new Vector2(427, 48);
        _pageLabel.Size = new Vector2(96, 16) * TextScale;
        _pageLabel.Scale = Vector2.One / TextScale;
        _pageLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _pageLabel.VerticalAlignment = VerticalAlignment.Center;
        _pageLabel.TextureFilter = TextureFilterEnum.Linear;
        _pageLabel.MouseFilter = MouseFilterEnum.Ignore;
        _closeup.AddChild(_pageLabel);
        _nextPageBtn = AddButton(_closeup, "BookmarkNextPageButton", "›", new Rect2(523, 48, 28, 16), () => TurnBookmarkPage(1), 11);

        for (int i = 0; i < SlotsPerPage; i++)
        {
            int index = i;
            float y = RibbonPosition(i).Y;
            var button = AddButton(_closeup, $"BookmarkButton_{i + 1}", "", new Rect2(399, y - 3, 151, 22), () =>
            {
                Sfx.Play(SfxId.UiClick);
                SelectBookmark(index);
            }, 9);
            var detail = ShopTheme.MakeLabel("", 9 * TextScale, new Color("392318"));
            detail.Name = $"BookmarkDetails_{i + 1}";
            detail.Position = new Vector2(34, 0) * TextScale;
            detail.Size = new Vector2(117, 22) * TextScale;
            detail.VerticalAlignment = VerticalAlignment.Center;
            detail.MouseFilter = MouseFilterEnum.Ignore;
            button.AddChild(detail);
            _bookmarkButtons[i] = button;
            _details[i] = detail;
            button.MouseEntered += () => MoveRibbon(index, true);
            button.MouseExited += () => MoveRibbon(index, false);
            button.ButtonDown += () => _ribbons[index].Modulate = new Color(1.42f, 1.42f, 1.42f);
            button.ButtonUp += UpdateRibbonColors;
        }
        _loadBookmark = AddButton(_closeup, "BookmarkConfirmButton", "读取", new Rect2(399, 146, 44, 16), LoadSelectedSave, 10);
        _delete = AddButton(_closeup, "BookmarkDeleteButton", "删除", new Rect2(447, 146, 56, 16), DeleteSelectedSave, 10);
        AddButton(_closeup, "BackButton", "返回", new Rect2(507, 146, 44, 16), CancelBookmarks, 10);

        _fade = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_fade);
        ShopTheme.FillParent(_fade);

        Resized += LayoutStage;
        ResetBook();
        LayoutStage();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || !_lookingAtBookmarks || IsStarting) return;

        if (@event is InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            if (keyEvent.Keycode == Key.Left)
            {
                TurnBookmarkPage(-1);
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.Right)
            {
                TurnBookmarkPage(1);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                TurnBookmarkPage(-1);
                GetViewport().SetInputAsHandled();
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                TurnBookmarkPage(1);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void ResetBook()
    {
        _motion?.Kill();
        IsStarting = false;
        _lookingAtBookmarks = false;
        _fade.Color = new Color(0, 0, 0, 0);
        _fade.MouseFilter = MouseFilterEnum.Ignore;
        _flip.Hide();
        _closedBook.Show();
        _cover.Show();
        _closeup.Hide();
        for (int i = 0; i < _ribbons.Length; i++)
        {
            _ribbonMoves[i]?.Kill();
            _ribbons[i].Position = RibbonPosition(i);
            _ribbons[i].Show();
            _ribbonTags[i].Visible = false;
        }
        SetCamera(CoverFocus, 1);
    }

    public void SetSlots(IReadOnlyList<SaveSlotSummary> slots, bool chooseDefault)
    {
        for (int i = 0; i < 3; i++)
        {
            _pages[0, i] = slots.FirstOrDefault(s => s.Kind == SaveSlotKind.Manual && s.SlotIndex == i + 1);
            _pages[1, i] = slots.FirstOrDefault(s => s.Kind == SaveSlotKind.Manual && s.SlotIndex == i + 4);
        }
        _pages[2, 0] = slots.FirstOrDefault(s => s.IsQuickSave);
        _pages[2, 1] = slots.FirstOrDefault(s => s.IsAutoSave);
        _pages[2, 2] = null;

        _mostRecentSlot = SaveSlotStore.ResolveMostRecentSlot(slots);
        LayoutCoverButtons(_mostRecentSlot is { IsUsable: true });

        if (chooseDefault)
        {
            if (_mostRecentSlot is { IsUsable: true } latest && TryFindSlotLocation(latest.SlotId, out int page, out int row))
            {
                _currentPage = page;
                _selected = row;
            }
            else
            {
                _currentPage = 0;
                _selected = 0;
            }
        }

        RefreshCurrentBookmarkPage(animateRibbons: false);
    }

    public bool TryCloseBookmarks()
    {
        if (IsStarting) return true;
        if (!_lookingAtBookmarks) return false;
        CancelBookmarks();
        return true;
    }

    private void LayoutCoverButtons(bool hasContinue)
    {
        if (_coverContinue is null) return;
        _coverContinue.Visible = hasContinue;
        _coverContinue.Disabled = !hasContinue;
        _coverContinue.TooltipText = hasContinue && _mostRecentSlot is not null
            ? GameSaveService.FormatTitleContinueSummary(_mostRecentSlot)
            : string.Empty;

        Button[] ordered = hasContinue
            ? [_coverContinue, _coverStart, _coverLoad, _coverSettings, _coverQuit]
            : [_coverStart, _coverLoad, _coverSettings, _coverQuit];
        float startY = hasContinue ? 132f : 133f;
        float stepY = hasContinue ? 16f : 20f;
        int fontSize = hasContinue ? 11 : 13;

        for (int i = 0; i < ordered.Length; i++)
        {
            var btn = ordered[i];
            btn.Position = new Vector2(255f, startY + i * stepY);
            btn.Size = new Vector2(114f, stepY) * TextScale;
            btn.AddThemeFontSizeOverride("font_size", fontSize * TextScale);
        }
    }

    private bool TryFindSlotLocation(string slotId, out int page, out int row)
    {
        for (int p = 0; p < PageCount; p++)
        {
            int count = GetSlotCountForPage(p);
            for (int r = 0; r < count; r++)
            {
                if (string.Equals(_pages[p, r]?.SlotId, slotId, StringComparison.Ordinal))
                {
                    page = p;
                    row = r;
                    return true;
                }
            }
        }
        page = 0;
        row = 0;
        return false;
    }

    private static int GetSlotCountForPage(int page) => page == 2 ? 2 : SlotsPerPage;

    private static string GetRibbonTagText(int page, int row) => (page, row) switch
    {
        (0, 0) => "1",
        (0, 1) => "2",
        (0, 2) => "3",
        (1, 0) => "4",
        (1, 1) => "5",
        (1, 2) => "6",
        (2, 0) => "快",
        (2, 1) => "自",
        _ => string.Empty
    };

    private static string FormatBookmarkSlotDetail(SaveSlotSummary? slot, int page, int row)
    {
        string title = slot is not null
            ? GameSaveService.FormatSlotTitle(slot)
            : (page, row) switch
            {
                (0, _) => $"存档 {row + 1}",
                (1, _) => $"存档 {row + 4}",
                (2, 0) => "快速存档",
                (2, 1) => "自动存档",
                _ => string.Empty
            };

        return slot switch
        {
            { IsUsable: true, Metadata: { } meta } =>
                $"{title} {GameSaveService.FormatTimestamp(meta.SavedAtUtc)}\n第 {meta.Day} 日 {GameSaveService.FormatPhaseLabel(meta)}",
            { IsCorrupted: true, IsIncompatibleVersion: true } => $"{title}\n版本不兼容",
            { IsCorrupted: true } => $"{title}\n存档损坏",
            _ => $"{title}\n空存档"
        };
    }

    private void TurnBookmarkPage(int delta)
    {
        if (IsStarting || !_lookingAtBookmarks) return;
        Sfx.Play(SfxId.Paper);
        _currentPage = (_currentPage + delta + PageCount) % PageCount;
        int visibleCount = GetSlotCountForPage(_currentPage);

        // Pick first usable slot on the newly flipped page, or row 0 if all empty.
        int preferred = 0;
        for (int i = 0; i < visibleCount; i++)
        {
            if (_pages[_currentPage, i] is { IsUsable: true })
            {
                preferred = i;
                break;
            }
        }
        _selected = preferred;
        RefreshCurrentBookmarkPage(animateRibbons: true);
    }

    private void RefreshCurrentBookmarkPage(bool animateRibbons)
    {
        if (_pageLabel is null) return;

        int visibleCount = GetSlotCountForPage(_currentPage);
        _selected = Math.Clamp(_selected, 0, Math.Max(0, visibleCount - 1));
        _pageLabel.Text = $"{_currentPage + 1} / {PageCount}";

        for (int i = 0; i < SlotsPerPage; i++)
        {
            bool rowActive = i < visibleCount;
            var slot = rowActive ? _pages[_currentPage, i] : null;
            _details[i].Text = rowActive ? FormatBookmarkSlotDetail(slot, _currentPage, i) : string.Empty;
            _bookmarkButtons[i].Visible = rowActive;
            _bookmarkButtons[i].Disabled = !rowActive;

            _ribbonTags[i].Text = rowActive ? GetRibbonTagText(_currentPage, i) : string.Empty;
            _ribbonTags[i].Visible = _lookingAtBookmarks && rowActive;

            if (_lookingAtBookmarks)
            {
                _ribbons[i].Visible = rowActive;
                if (animateRibbons && rowActive)
                {
                    _ribbonMoves[i]?.Kill();
                    _ribbons[i].Position = RibbonPosition(i) + new Vector2(-10, 0);
                    _ribbonMoves[i] = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                    _ribbonMoves[i]!.TweenProperty(_ribbons[i], "position", RibbonPosition(i), 0.14);
                }
                else
                {
                    _ribbonMoves[i]?.Kill();
                    _ribbons[i].Position = RibbonPosition(i);
                }
            }
            else
            {
                _ribbons[i].Visible = true;
            }
        }

        SelectBookmark(_selected);
    }

    private void CancelBookmarks()
    {
        _currentPage = _previousPage;
        _selected = _previousSelection;
        ShowBookmarks(false);
    }

    private void ShowBookmarks(bool show)
    {
        if (IsStarting) return;
        Sfx.Play(SfxId.Paper);
        if (show)
        {
            _previousPage = _currentPage;
            _previousSelection = _selected;
        }
        ResetDeleteButton();
        _lookingAtBookmarks = show;
        _cover.Hide();
        _closeup.Hide();
        for (int i = 0; i < _ribbons.Length; i++)
        {
            MoveRibbon(i, false);
            if (!show)
            {
                _ribbons[i].Show();
                _ribbonTags[i].Visible = false;
            }
        }

        if (show)
        {
            RefreshCurrentBookmarkPage(animateRibbons: false);
        }

        _motion?.Kill();
        _motion = CreateTween();
        TweenCamera(_motion, show ? BookmarkFocus : CoverFocus, show ? BookmarkZoom : 1, 0.38);
        _motion.TweenCallback(Callable.From(() => (show ? _closeup : _cover).Show()));
    }

    private void SelectBookmark(int index)
    {
        int visibleCount = GetSlotCountForPage(_currentPage);
        _selected = Math.Clamp(index, 0, Math.Max(0, visibleCount - 1));
        UpdateRibbonColors();
        _coverStart.Disabled = false;
        _loadBookmark.Disabled = _pages[_currentPage, _selected] is not { IsUsable: true };
        ResetDeleteButton();
    }

    private void ResetDeleteButton()
    {
        _deleteArmed = false;
        _delete.Text = "删除";
        _delete.Disabled = _pages[_currentPage, _selected] is not ({ HasSave: true } or { IsCorrupted: true });
    }

    private void DeleteSelectedSave()
    {
        if (_delete.Disabled || _pages[_currentPage, _selected] is not { } slot) return;
        if (!_deleteArmed)
        {
            _deleteArmed = true;
            _delete.Text = "确认删除";
            Sfx.Play(SfxId.UiArm);
            return;
        }
        ResetDeleteButton();
        DeleteSaveRequested?.Invoke(slot.SlotId);
    }

    private void UpdateRibbonColors()
    {
        int visibleCount = GetSlotCountForPage(_currentPage);
        for (int i = 0; i < _ribbons.Length; i++)
        {
            bool active = i < visibleCount;
            float light = active && i == _selected ? 1.24f : 0.85f;
            _ribbons[i].Modulate = new Color(light, light, light);
            _details[i].Visible = active && i == _selected;
        }
    }

    private void MoveRibbon(int index, bool hover, double duration = 0.13)
    {
        if (_lookingAtBookmarks && index >= GetSlotCountForPage(_currentPage)) return;
        _ribbonMoves[index]?.Kill();
        _ribbonMoves[index] = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _ribbonMoves[index]!.TweenProperty(_ribbons[index], "position",
            RibbonPosition(index) + new Vector2(hover ? 7 : 0, 0), duration);
    }

    private void StartNewGame()
    {
        if (IsStarting) return;
        StartBook(bookmarkIndex: 0, onFinished: () => StartNewGameRequested?.Invoke());
    }

    private void ContinueMostRecentSave()
    {
        if (IsStarting || _mostRecentSlot is not { IsUsable: true } slot) return;
        int bookmarkIndex = slot.Kind == SaveSlotKind.Manual && slot.SlotIndex is >= 1 and <= 3
            ? slot.SlotIndex - 1
            : 0;
        string slotId = slot.SlotId;
        StartBook(bookmarkIndex, onFinished: () => LoadSaveRequested?.Invoke(slotId));
    }

    private void LoadSelectedSave()
    {
        if (IsStarting || _pages[_currentPage, _selected] is not { IsUsable: true } slot) return;
        string slotId = slot.SlotId;
        StartBook(bookmarkIndex: _selected, onFinished: () => LoadSaveRequested?.Invoke(slotId));
    }

    private void StartBook(int bookmarkIndex, Action onFinished)
    {
        int index = Math.Clamp(bookmarkIndex, 0, SlotsPerPage - 1);
        IsStarting = true;
        Sfx.Play(SfxId.BookFlip);
        _fade.MouseFilter = MouseFilterEnum.Stop;
        _cover.Hide();
        _closeup.Hide();
        _motion?.Kill();

        var flipTex = AssetCatalog.LoadTexture($"{Art}book_flip_{index + 1}.png");
        AtlasTexture? atlas = flipTex is not null
            ? new AtlasTexture
            {
                Atlas = flipTex,
                Region = new Rect2(0, 0, 399, 328),
                FilterClip = true
            }
            : null;
        _flip.Texture = atlas;

        // Use the live cover and ribbons for frame zero, including any remaining hover motion.
        for (int i = 0; i < _ribbons.Length; i++)
        {
            _ribbonTags[i].Visible = false;
            MoveRibbon(i, false, 0.76 / 11);
        }

        _motion = CreateTween();
        Vector2 initialFocus = _focus;
        float initialZoom = _zoom;
        Vector2 spreadCenter = _flip.Position + new Vector2(197, 185);
        _motion.TweenMethod(Callable.From((float elapsed) =>
        {
            float pan = Mathf.SmoothStep(0f, 0.76f, elapsed);
            float pushIn = Mathf.SmoothStep(0.32f, 0.91f, elapsed);
            float zoom = Mathf.Lerp(initialZoom, 1f, Mathf.SmoothStep(0f, 0.32f, elapsed));
            SetCamera(initialFocus.Lerp(spreadCenter, pan), Mathf.Lerp(zoom, 1.7f, pushIn));
        }), 0f, 0.91f, 0.91);
        _motion.Parallel().TweenMethod(Callable.From((float progress) =>
        {
            int frame = Mathf.FloorToInt(progress);
            if (frame == 0 || atlas is null) return;
            atlas.Region = new Rect2(frame * 399, 0, 399, 328);
            if (_flip.Visible) return;
            _flip.Show();
            _closedBook.Hide();
            foreach (var ribbon in _ribbons) ribbon.Hide();
        }), 0f, 11f, 0.76);
        _motion.TweenProperty(_fade, "color", Colors.Black, 0.42);
        _motion.TweenCallback(Callable.From(() =>
        {
            onFinished();
            if (Visible) ResetBook();
        }));
    }

    private void TweenCamera(Tween tween, Vector2 focus, float zoom, double duration)
    {
        Vector2 initialFocus = _focus;
        float initialZoom = _zoom;
        tween.TweenMethod(Callable.From((float t) =>
            SetCamera(initialFocus.Lerp(focus, t), Mathf.Lerp(initialZoom, zoom, t))), 0f, 1f, duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void SetCamera(Vector2 focus, float zoom)
    {
        _focus = focus;
        _zoom = zoom;
        _world.Scale = Vector2.One * zoom;
        _world.Position = StageSize / 2 - focus * zoom;
        ExtendDesk();
    }

    private void LayoutStage()
    {
        float scale = Mathf.Min(Size.X / StageSize.X, Size.Y / StageSize.Y);
        if (scale <= 0) return;
        _stage.Scale = Vector2.One * scale;
        _stage.Position = (Size - StageSize * scale) / 2;
        ExtendDesk();
    }

    private void ExtendDesk()
    {
        if (_desk?.Texture is null || _stage is null || _world is null ||
            _zoom <= 0f || _stage.Scale.X <= 0f || _stage.Scale.Y <= 0f)
        {
            return;
        }

        // Start on a whole mirrored repeat so the grain stays anchored as the camera moves.
        Vector2 period = _desk.Texture.GetSize() * 2;
        if (period.X <= 0f || period.Y <= 0f) return;
        Vector2 topLeft = (-_stage.Position / _stage.Scale - _world.Position) / _zoom;
        Vector2 bottomRight = topLeft + Size / _stage.Scale / _zoom;
        _desk.Position = (topLeft / period).Floor() * period;
        _desk.Size = (bottomRight / period).Ceil() * period - _desk.Position;
    }

    private static Vector2 RibbonPosition(int index) => BookPosition + new Vector2(174, 26 + index * 24);

    private static Control AddGroup(Control parent)
    {
        var group = new Control { MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(group);
        return group;
    }

    private static TextureRect AddArt(Control parent, Texture2D? texture, Vector2 position)
    {
        var art = new TextureRect { Texture = texture, Position = position, MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(art);
        return art;
    }

    private static Button AddButton(Control parent, string name, string text, Rect2 bounds, Action action, int fontSize)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            Position = bounds.Position,
            Size = bounds.Size * TextScale,
            Scale = Vector2.One / TextScale,
            TextureFilter = TextureFilterEnum.Linear,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        foreach (string style in new[] { "normal", "hover", "pressed", "disabled" })
            button.AddThemeStyleboxOverride(style, new StyleBoxEmpty());
        button.AddThemeFontSizeOverride("font_size", fontSize * TextScale);
        button.AddThemeColorOverride("font_color", new Color("45281e"));
        button.AddThemeColorOverride("font_focus_color", new Color("45281e"));
        button.AddThemeColorOverride("font_hover_color", new Color("926149"));
        button.AddThemeColorOverride("font_hover_pressed_color", new Color("c08c6b"));
        button.AddThemeColorOverride("font_pressed_color", new Color("c08c6b"));
        button.AddThemeColorOverride("font_disabled_color", new Color("977d6a"));
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }
}
