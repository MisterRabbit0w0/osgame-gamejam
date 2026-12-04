using Godot;
using Shopkeeper.Core.Models;

namespace Shopkeeper.GodotUI.Views;

public sealed record ItemDetailViewModel(
    string EntryKey,
    string ItemId,
    string Name,
    string CategoryLabel,
    string Description,
    int BuyPrice,
    int SellPrice,
    int GridWidth,
    int GridHeight,
    int OwnedCount,
    bool IsOffer,
    bool IsKeepsake,
    bool IsRequestedByVisitor,
    bool IsCustomOfferPrice,
    IReadOnlyList<string> CommissionOutputs,
    bool CanDiscard = false);

/// <summary>
/// Non-modal torn-paper item inspection slip anchored outside the clicked storage board.
/// Reuses TornPaperTooltip, PaperInkLine, and StorageBoard item cutout rendering.
/// </summary>
public partial class ItemDetailCard : PanelContainer
{
    private const float CardWidth = 316f;
    private const float ContentPadH = 22f;
    private const float BodyTextWidth = CardWidth - ContentPadH * 2f;
    private const float TitleMinWidth = BodyTextWidth - 68f - 12f - 28f - 6f;
    private const float ViewportMargin = 10f;
    private const float AnchorGap = 8f;

    public event Action? CloseRequested;
    public event Action<string>? DiscardRequested;

    private ItemArtworkControl _artwork = null!;
    private Label _nameLabel = null!;
    private Button _closeButton = null!;
    private Label _categoryLabel = null!;
    private Label _statusTagLabel = null!;
    private FootprintMiniGrid _footprintGrid = null!;
    private Label _footprintStockLabel = null!;

    private VBoxContainer _priceSection = null!;
    private Label _buyCaptionLabel = null!;
    private Label _buyValueLabel = null!;
    private Label _sellValueLabel = null!;

    private Label _descriptionLabel = null!;
    private VBoxContainer _commissionSection = null!;
    private Label _commissionLabel = null!;
    private VBoxContainer _discardSection = null!;
    private Button _discardButton = null!;
    private bool _discardArmed;
    private float _discardArmedTimer;

    private ItemDetailViewModel? _current;
    private Rect2 _lastAnchorItemGlobalRect;
    private string _lastArea = "cabinet";

    public bool IsOpen => Visible && _current is not null;
    public string? InspectedEntryKey => IsOpen ? _current?.EntryKey : null;
    public string? InspectedItemId => IsOpen ? _current?.ItemId : null;

#if DEBUG
    internal string DisplayedName => _nameLabel?.Text ?? string.Empty;
    internal string DisplayedCategory => _categoryLabel?.Text ?? string.Empty;
    internal string DisplayedStatusTag => _statusTagLabel?.Visible == true ? _statusTagLabel.Text : string.Empty;
    internal string DisplayedMeta => _footprintStockLabel?.Text ?? string.Empty;
    internal bool IsPriceSectionVisible => _priceSection?.Visible ?? false;
    internal string DisplayedBuyPrice => _buyValueLabel?.Text ?? string.Empty;
    internal string DisplayedSellPrice => _sellValueLabel?.Text ?? string.Empty;
    internal string DisplayedDescription => _descriptionLabel?.Text ?? string.Empty;
    internal string DisplayedCommission => _commissionSection?.Visible == true ? (_commissionLabel?.Text ?? string.Empty) : string.Empty;
#endif

    public override void _Ready()
    {
        Name = "ItemDetailCard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(CardWidth, 0);

        var paper = TornPaperTooltip.CreateStyle();
        paper.ContentMarginLeft = ContentPadH;
        paper.ContentMarginRight = ContentPadH;
        paper.ContentMarginTop = 18;
        paper.ContentMarginBottom = 20;
        AddThemeStyleboxOverride("panel", paper);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 8);
        AddChild(root);

        // Header: cutout item artwork + name / category / footprint & stock
        var header = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 12);
        root.AddChild(header);

        _artwork = new ItemArtworkControl();
        header.AddChild(_artwork);

        var headRight = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        headRight.AddThemeConstantOverride("separation", 3);
        header.AddChild(headRight);

        var titleRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleRow.AddThemeConstantOverride("separation", 6);
        headRight.AddChild(titleRow);

        _nameLabel = ShopTheme.MakeHeading("", 18, ShopTheme.Ink);
        _nameLabel.CustomMinimumSize = new Vector2(TitleMinWidth, 0);
        _nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _nameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nameLabel.VerticalAlignment = VerticalAlignment.Center;
        titleRow.AddChild(_nameLabel);

        _closeButton = new Button
        {
            Name = "ItemDetailCloseButton",
            Text = "×",
            CustomMinimumSize = new Vector2(28, 26),
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        StylePaperCloseButton(_closeButton);
        _closeButton.Pressed += () => CloseRequested?.Invoke();
        titleRow.AddChild(_closeButton);

        var metaRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        metaRow.AddThemeConstantOverride("separation", 8);
        headRight.AddChild(metaRow);

        _categoryLabel = ShopTheme.MakeLabel("", 12, ShopTheme.InkMuted);
        _categoryLabel.VerticalAlignment = VerticalAlignment.Center;
        metaRow.AddChild(_categoryLabel);

        _statusTagLabel = ShopTheme.MakeHeading("", 12, ShopTheme.StampRed);
        _statusTagLabel.VerticalAlignment = VerticalAlignment.Center;
        _statusTagLabel.Visible = false;
        metaRow.AddChild(_statusTagLabel);

        var sizeRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        sizeRow.AddThemeConstantOverride("separation", 6);
        headRight.AddChild(sizeRow);

        _footprintGrid = new FootprintMiniGrid();
        sizeRow.AddChild(_footprintGrid);

        _footprintStockLabel = ShopTheme.MakeLabel("", 13, ShopTheme.InkSecondary);
        _footprintStockLabel.VerticalAlignment = VerticalAlignment.Center;
        sizeRow.AddChild(_footprintStockLabel);

        // Price block (hidden for non-sellable keepsakes)
        _priceSection = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _priceSection.AddThemeConstantOverride("separation", 6);
        root.AddChild(_priceSection);

        _priceSection.AddChild(new PaperInkLine());

        var priceRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        priceRow.AddThemeConstantOverride("separation", 6);
        _priceSection.AddChild(priceRow);

        (_buyCaptionLabel, _buyValueLabel) = AddPriceColumn(priceRow, "收购", ShopTheme.Ink);
        priceRow.AddChild(ShopTheme.MakeVRule(ShopTheme.PaperRule, 30));
        (_, _sellValueLabel) = AddPriceColumn(priceRow, "售价", ShopTheme.Ink);

        // Flavor description
        root.AddChild(new PaperInkLine());

        _descriptionLabel = ShopTheme.MakeLabel("", 14, ShopTheme.InkSecondary);
        _descriptionLabel.CustomMinimumSize = new Vector2(BodyTextWidth, 0);
        _descriptionLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _descriptionLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _descriptionLabel.AddThemeConstantOverride("line_spacing", 4);
        root.AddChild(_descriptionLabel);

        // Optional unlocked commission usage hint
        _commissionSection = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _commissionSection.AddThemeConstantOverride("separation", 6);
        root.AddChild(_commissionSection);

        _commissionSection.AddChild(new PaperInkLine());

        _commissionLabel = ShopTheme.MakeLabel("", 13, ShopTheme.InkMuted);
        _commissionLabel.CustomMinimumSize = new Vector2(BodyTextWidth, 0);
        _commissionLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _commissionLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _commissionLabel.AddThemeConstantOverride("line_spacing", 3);
        _commissionSection.AddChild(_commissionLabel);

        // Optional inline 2-click discard action for owned tradable stock (zero explanatory text)
        _discardSection = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _discardSection.AddThemeConstantOverride("separation", 6);
        root.AddChild(_discardSection);

        _discardSection.AddChild(new PaperInkLine());

        var discardRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        discardRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _discardSection.AddChild(discardRow);

        _discardButton = new Button
        {
            Name = "ItemDetailDiscardButton",
            Text = "丢弃",
            CustomMinimumSize = new Vector2(78, 28),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        StyleDiscardButton(armed: false);
        _discardButton.Pressed += OnDiscardButtonPressed;
        discardRow.AddChild(_discardButton);
    }

    public override void _Process(double delta)
    {
        if (!_discardArmed) return;
        _discardArmedTimer -= (float)delta;
        if (_discardArmedTimer <= 0f)
        {
            ResetDiscardArm();
        }
    }

    private void ResetDiscardArm()
    {
        _discardArmed = false;
        _discardArmedTimer = 0f;
        if (_discardButton is not null && IsInstanceValid(_discardButton))
        {
            _discardButton.Text = "丢弃";
            _discardButton.CustomMinimumSize = new Vector2(78, 28);
            StyleDiscardButton(armed: false);
        }
    }

    private void OnDiscardButtonPressed()
    {
        if (_current is null || !_current.CanDiscard) return;
        if (!_discardArmed)
        {
            _discardArmed = true;
            _discardArmedTimer = 3.0f;
            _discardButton.Text = "确认丢弃";
            _discardButton.CustomMinimumSize = new Vector2(96, 28);
            StyleDiscardButton(armed: true);
            Sfx.Play(SfxId.UiArm);
            return;
        }

        var entryKey = _current.EntryKey;
        ResetDiscardArm();
        DiscardRequested?.Invoke(entryKey);
    }

    private void StyleDiscardButton(bool armed)
    {
        if (armed)
        {
            ShopTheme.StyleStampButton(_discardButton, padH: 10, padV: 3, fontSize: 13);
            var existingFrame = _discardButton.GetNodeOrNull<Control>("PaperOutline");
            if (existingFrame is not null) existingFrame.Visible = false;
            return;
        }

        _discardButton.AddThemeFontOverride("font", ShopTheme.FontRegular);
        _discardButton.AddThemeFontSizeOverride("font_size", 13);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            var fill = state is "hover" or "pressed" ? ShopTheme.PaperSubtle : Colors.Transparent;
            _discardButton.AddThemeStyleboxOverride(state, ShopTheme.MakeBox(fill, Colors.Transparent, 0, 10, 3, 0));
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
        {
            _discardButton.AddThemeColorOverride(state, ShopTheme.DangerInk);
        }
        var frame = _discardButton.GetNodeOrNull<PaperInkLine>("PaperOutline");
        if (frame is null)
        {
            frame = new PaperInkLine { Name = "PaperOutline", IsFrame = true };
            _discardButton.AddChild(frame);
            ShopTheme.FillParent(frame);
        }
        frame.Visible = true;
        frame.Modulate = new Color(1f, 0.72f, 0.68f, 0.75f);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
        }
    }

    public void Present(
        ItemDetailViewModel model,
        Rect2 anchorItemGlobalRect,
        string area)
    {
        _current = model;
        _lastAnchorItemGlobalRect = anchorItemGlobalRect;
        _lastArea = area;

        ApplyViewModel(model);
        Visible = true;
        ApplyAnchorPosition();
        Callable.From(ApplyAnchorPosition).CallDeferred();
    }

    public void RefreshContent(ItemDetailViewModel model)
    {
        if (!Visible) return;
        _current = model;
        ApplyViewModel(model);
        ApplyAnchorPosition();
        Callable.From(ApplyAnchorPosition).CallDeferred();
    }

    public void HideCard()
    {
        ResetDiscardArm();
        _current = null;
        Visible = false;
    }

    private void ApplyViewModel(ItemDetailViewModel m)
    {
        ResetDiscardArm();
        _artwork.SetItem(m.ItemId, m.Name);
        _nameLabel.Text = m.Name;
        _categoryLabel.Text = m.CategoryLabel;

        if (m.IsOffer)
        {
            _statusTagLabel.Text = "客售";
            _statusTagLabel.AddThemeColorOverride("font_color", ShopTheme.StampRed);
            _statusTagLabel.Visible = true;
        }
        else if (m.IsKeepsake)
        {
            _statusTagLabel.Text = "留念";
            _statusTagLabel.AddThemeColorOverride("font_color", ShopTheme.InkSecondary);
            _statusTagLabel.Visible = true;
        }
        else if (m.IsRequestedByVisitor)
        {
            _statusTagLabel.Text = "客求";
            _statusTagLabel.AddThemeColorOverride("font_color", ShopTheme.PineInk);
            _statusTagLabel.Visible = true;
        }
        else
        {
            _statusTagLabel.Text = string.Empty;
            _statusTagLabel.Visible = false;
        }

        _footprintGrid.SetFootprint(m.GridWidth, m.GridHeight);
        if (m.IsKeepsake)
        {
            _footprintStockLabel.Text = $"{m.GridWidth}×{m.GridHeight}  ·  非卖留念";
        }
        else if (m.IsOffer)
        {
            string stockPart = m.OwnedCount > 0 ? $"现有 {m.OwnedCount} 件" : "店内无现货";
            _footprintStockLabel.Text = $"{m.GridWidth}×{m.GridHeight}  ·  {stockPart}";
        }
        else
        {
            _footprintStockLabel.Text = $"{m.GridWidth}×{m.GridHeight}  ·  库存 {m.OwnedCount} 件";
        }

        _priceSection.Visible = !m.IsKeepsake;
        if (!m.IsKeepsake)
        {
            _buyCaptionLabel.Text = m.IsOffer && m.IsCustomOfferPrice ? "报价" : "收购";
            _buyValueLabel.Text = ShopTheme.FormatMoney(m.BuyPrice);
            _sellValueLabel.Text = ShopTheme.FormatMoney(m.SellPrice);
        }

        _descriptionLabel.Text = string.IsNullOrWhiteSpace(m.Description) ? "暂无描述。" : m.Description.Trim();

        if (m.CommissionOutputs.Count > 0)
        {
            _commissionLabel.Text = $"委托加工  {string.Join("、", m.CommissionOutputs)}";
            _commissionSection.Visible = true;
        }
        else
        {
            _commissionLabel.Text = string.Empty;
            _commissionSection.Visible = false;
        }

        _discardSection.Visible = m.CanDiscard;
    }

    private void ApplyAnchorPosition()
    {
        if (!Visible || !IsInsideTree()) return;

        Size = new Vector2(CardWidth, 0f);
        ResetSize();
        var minSize = GetCombinedMinimumSize();
        var cardSize = new Vector2(MathF.Max(CardWidth, minSize.X), MathF.Max(112f, minSize.Y));
        Size = cardSize;

        var viewportSize = GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
        {
            viewportSize = new Vector2(1280f, 720f);
        }

        // Place directly to the left or right of the clicked item, top-aligned with the item itself.
        float leftCandidate = _lastAnchorItemGlobalRect.Position.X - AnchorGap - cardSize.X;
        float rightCandidate = _lastAnchorItemGlobalRect.End.X + AnchorGap;
        bool fitsLeft = leftCandidate >= ViewportMargin;
        bool fitsRight = rightCandidate + cardSize.X <= viewportSize.X - ViewportMargin;

        float posX;
        if (_lastArea == "counter")
        {
            posX = fitsRight
                ? rightCandidate
                : (fitsLeft ? leftCandidate : Math.Clamp(rightCandidate, ViewportMargin, MathF.Max(ViewportMargin, viewportSize.X - cardSize.X - ViewportMargin)));
        }
        else
        {
            posX = fitsLeft
                ? leftCandidate
                : (fitsRight ? rightCandidate : Math.Clamp(leftCandidate, ViewportMargin, MathF.Max(ViewportMargin, viewportSize.X - cardSize.X - ViewportMargin)));
        }

        float maxY = MathF.Max(ViewportMargin, viewportSize.Y - cardSize.Y - ViewportMargin);
        float posY = Math.Clamp(_lastAnchorItemGlobalRect.Position.Y, ViewportMargin, maxY);

        GlobalPosition = new Vector2(MathF.Round(posX), MathF.Round(posY));
    }

    private static (Label Caption, Label Value) AddPriceColumn(HBoxContainer row, string caption, Color valueColor)
    {
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 1);
        row.AddChild(col);

        var cap = ShopTheme.MakeLabel(caption, 11, ShopTheme.InkMuted);
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(cap);

        var val = ShopTheme.MakeHeading("", 16, valueColor);
        val.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(val);
        return (cap, val);
    }

    private static void StylePaperCloseButton(Button button)
    {
        button.AddThemeFontOverride("font", ShopTheme.FontSemibold);
        button.AddThemeFontSizeOverride("font_size", 14);
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            var fill = state is "hover" or "pressed" ? ShopTheme.PaperSubtle : Colors.Transparent;
            button.AddThemeStyleboxOverride(state, ShopTheme.MakeBox(fill, Colors.Transparent, 0, 4, 0, 0));
        }
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
        {
            button.AddThemeColorOverride(state, ShopTheme.InkSecondary);
        }
        var frame = new PaperInkLine { Name = "PaperOutline", IsFrame = true };
        button.AddChild(frame);
        ShopTheme.FillParent(frame);
        frame.Modulate = new Color(1, 1, 1, 0.55f);
    }

    private partial class ItemArtworkControl : Control
    {
        private string _itemId = string.Empty;
        private string _fallbackName = string.Empty;

        public ItemArtworkControl()
        {
            CustomMinimumSize = new Vector2(68, 68);
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            MouseFilter = MouseFilterEnum.Ignore;

            var outline = new PaperInkLine { IsFrame = true };
            AddChild(outline);
            ShopTheme.FillParent(outline);
            outline.Modulate = new Color(1, 1, 1, 0.65f);
        }

        public void SetItem(string itemId, string fallbackName)
        {
            _itemId = itemId;
            _fallbackName = fallbackName;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size);
            DrawRect(rect.Grow(-4), new Color(ShopTheme.PaperSubtle.R, ShopTheme.PaperSubtle.G, ShopTheme.PaperSubtle.B, 0.72f));

            if (!string.IsNullOrEmpty(_itemId) && AssetCatalog.GetItemIcon(_itemId) is not null)
            {
                StorageBoard.PaintItem(this, _itemId, rect.Grow(-8), rotated: false, alpha: 1f);
                return;
            }

            var glyph = string.IsNullOrEmpty(_fallbackName) ? "物" : _fallbackName[..1];
            DrawString(
                ShopTheme.FontSemibold,
                new Vector2(0, Size.Y * 0.64f),
                glyph,
                HorizontalAlignment.Center,
                Size.X,
                26,
                ShopTheme.InkSecondary);
        }
    }

    private partial class FootprintMiniGrid : Control
    {
        private int _width = 1;
        private int _height = 1;

        public FootprintMiniGrid()
        {
            CustomMinimumSize = new Vector2(14, 14);
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public void SetFootprint(int width, int height)
        {
            _width = Math.Clamp(width, 1, 2);
            _height = Math.Clamp(height, 1, 2);
            QueueRedraw();
        }

        public override void _Draw()
        {
            const float cell = 5.5f;
            const float gap = 2f;
            float totalW = 2 * cell + gap;
            float totalH = 2 * cell + gap;
            var origin = (Size - new Vector2(totalW, totalH)) * 0.5f;

            for (int y = 0; y < 2; y++)
            {
                for (int x = 0; x < 2; x++)
                {
                    bool filled = x < _width && y < _height;
                    var r = new Rect2(origin.X + x * (cell + gap), origin.Y + y * (cell + gap), cell, cell);
                    DrawRect(r, filled ? ShopTheme.InkSecondary : new Color(ShopTheme.PaperRuleStrong.R, ShopTheme.PaperRuleStrong.G, ShopTheme.PaperRuleStrong.B, 0.28f));
                }
            }
        }
    }
}
