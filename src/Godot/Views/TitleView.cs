using Godot;
using Shopkeeper.Core.Models;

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

    public event Action? StartNewGameRequested;
    public event Action<string>? LoadSaveRequested;
    public event Action? OpenAllSavesRequested;
    public event Action<string>? DeleteSaveRequested;
    public event Action? OpenSettingsRequested;
    public event Action? QuitRequested;

    private readonly SaveSlotSummary?[] _slots = new SaveSlotSummary?[3];
    private readonly TextureRect[] _ribbons = new TextureRect[3];
    private readonly Label[] _details = new Label[3];
    private readonly Tween?[] _ribbonMoves = new Tween?[3];
    private Control _stage = null!, _world = null!, _cover = null!, _closeup = null!;
    private TextureRect _desk = null!;
    private TextureRect _closedBook = null!, _flip = null!;
    private ColorRect _fade = null!;
    private Button _coverStart = null!, _loadBookmark = null!, _delete = null!;
    private Tween? _motion;
    private Vector2 _focus = CoverFocus;
    private float _zoom = 1;
    private int _selected;
    private int _previousSelection;
    private bool _deleteArmed;
    private bool _lookingAtBookmarks;

    public bool IsStarting { get; private set; }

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

        for (int i = 0; i < _slots.Length; i++)
        {
            Vector2 position = RibbonPosition(i);
            _ribbons[i] = AddArt(_world, AssetCatalog.LoadTexture($"{Art}bookmark_{i + 1}.png"), position);
        }

        _closedBook = AddArt(_world, AssetCatalog.LoadTexture(Art + "book_body.png"), BookPosition);
        _flip = AddArt(_world, null, BookPosition - new Vector2(183, 52));
        _flip.Hide();

        _cover = AddGroup(_world);
        _coverStart = AddButton(_cover, "StartButton", "开始游戏", new Rect2(255, 133, 114, 20), StartNewGame, 13);
        AddButton(_cover, "LoadSlotsButton", "存档", new Rect2(255, 153, 114, 20), () => ShowBookmarks(true), 13);
        AddButton(_cover, "SettingsButton", "设置", new Rect2(255, 173, 114, 20), () => OpenSettingsRequested?.Invoke(), 13);
        AddButton(_cover, "QuitButton", "退出", new Rect2(255, 193, 114, 20), () => QuitRequested?.Invoke(), 13);

        _closeup = AddGroup(_world);
        for (int i = 0; i < _slots.Length; i++)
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
            _details[i] = detail;
            button.MouseEntered += () => MoveRibbon(index, true);
            button.MouseExited += () => MoveRibbon(index, false);
            button.ButtonDown += () => _ribbons[index].Modulate = new Color(1.42f, 1.42f, 1.42f);
            button.ButtonUp += UpdateRibbonColors;
        }
        _loadBookmark = AddButton(_closeup, "BookmarkConfirmButton", "读取", new Rect2(399, 146, 36, 16), LoadSelectedSave, 10);
        _delete = AddButton(_closeup, "BookmarkDeleteButton", "删除", new Rect2(435, 146, 48, 16), DeleteSelectedSave, 10);
        AddButton(_closeup, "BookmarkAllSavesButton", "全部", new Rect2(483, 146, 34, 16), () => OpenAllSavesRequested?.Invoke(), 10);
        AddButton(_closeup, "BackButton", "返回", new Rect2(517, 146, 34, 16), CancelBookmarks, 10);

        _fade = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_fade);
        ShopTheme.FillParent(_fade);

        Resized += LayoutStage;
        ResetBook();
        LayoutStage();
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
        }
        SetCamera(CoverFocus, 1);
    }

    public void SetSlots(IReadOnlyList<SaveSlotSummary> slots, bool chooseDefault)
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = slots.FirstOrDefault(s => !s.IsAutoSave && s.SlotIndex == i + 1);
            _slots[i] = slot;
            _details[i].Text = slot switch
            {
                { IsUsable: true, Metadata: { } meta } =>
                    $"{GameSaveService.FormatTimestamp(meta.SavedAtUtc)}\n第 {meta.Day} 日 {GameSaveService.FormatPhaseLabel(meta)}",
                { IsCorrupted: true, IsIncompatibleVersion: true } => "版本不兼容",
                { IsCorrupted: true } => "存档损坏",
                _ => "空存档"
            };
        }
        if (chooseDefault)
        {
            var latest = _slots.Where(s => s is { IsUsable: true })
                .MaxBy(s => s!.Metadata!.SavedAtUtc);
            _selected = latest is not null ? latest.SlotIndex - 1 : 0;
        }
        SelectBookmark(_selected);
    }

    public bool TryCloseBookmarks()
    {
        if (IsStarting) return true;
        if (!_lookingAtBookmarks) return false;
        CancelBookmarks();
        return true;
    }

    private void CancelBookmarks()
    {
        SelectBookmark(_previousSelection);
        ShowBookmarks(false);
    }

    private void ShowBookmarks(bool show)
    {
        if (IsStarting) return;
        Sfx.Play(SfxId.Paper);
        if (show) _previousSelection = _selected;
        ResetDeleteButton();
        _lookingAtBookmarks = show;
        _cover.Hide();
        _closeup.Hide();
        for (int i = 0; i < _ribbons.Length; i++) MoveRibbon(i, false);
        _motion?.Kill();
        _motion = CreateTween();
        TweenCamera(_motion, show ? BookmarkFocus : CoverFocus, show ? BookmarkZoom : 1, 0.38);
        _motion.TweenCallback(Callable.From(() => (show ? _closeup : _cover).Show()));
    }

    private void SelectBookmark(int index)
    {
        _selected = Math.Clamp(index, 0, _slots.Length - 1);
        UpdateRibbonColors();
        _coverStart.Disabled = false;
        _loadBookmark.Disabled = _slots[_selected] is not { IsUsable: true };
        ResetDeleteButton();
    }

    private void ResetDeleteButton()
    {
        _deleteArmed = false;
        _delete.Text = "删除";
        _delete.Disabled = _slots[_selected] is not ({ HasSave: true } or { IsCorrupted: true });
    }

    private void DeleteSelectedSave()
    {
        if (_delete.Disabled || _slots[_selected] is not { } slot) return;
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
        for (int i = 0; i < _ribbons.Length; i++)
        {
            float light = i == _selected ? 1.24f : 0.85f;
            _ribbons[i].Modulate = new Color(light, light, light);
            _details[i].Visible = i == _selected;
        }
    }

    private void MoveRibbon(int index, bool hover, double duration = 0.13)
    {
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

    private void LoadSelectedSave()
    {
        if (IsStarting || _slots[_selected] is not { IsUsable: true } slot) return;
        string slotId = slot.SlotId;
        StartBook(bookmarkIndex: _selected, onFinished: () => LoadSaveRequested?.Invoke(slotId));
    }

    private void StartBook(int bookmarkIndex, Action onFinished)
    {
        int index = Math.Clamp(bookmarkIndex, 0, _slots.Length - 1);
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
        for (int i = 0; i < _ribbons.Length; i++) MoveRibbon(i, false, 0.76 / 11);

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
