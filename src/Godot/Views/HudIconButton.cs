using Godot;
using Shopkeeper.GodotUI.Views;

namespace Shopkeeper.GodotUI;

public enum HudIconKind
{
    Warehouse,
    Commission,
    Mailbox,
    Ledger,
    Settings
}

/// <summary>
/// HUD 功能按钮：用代码绘制的线性图标替代文字标签，计数以角标呈现，
/// 完整名称放在 tooltip。美术产出正式图标后可替换为 texture。
/// </summary>
public partial class HudIconButton : Button
{
    private HudIconKind _kind;
    private int _count = -1;
    private bool _hasNotice;
    private bool _active;

    public HudIconKind Kind { get => _kind; set { _kind = value; QueueRedraw(); } }
    public int Count { get => _count; set { _count = value; QueueRedraw(); } }
    public bool HasNotice { get => _hasNotice; set { _hasNotice = value; QueueRedraw(); } }
    public bool Active { get => _active; set { _active = value; QueueRedraw(); } }

    public HudIconButton()
    {
        Flat = true;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(36, 32);
        MouseDefaultCursorShape = CursorShape.PointingHand;
    }

    public override void _Draw()
    {
        var s = Size;
        var mode = GetDrawMode();
        bool isPressed = mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;

        if (_active)
            DrawRect(new Rect2(0, 0, s.X, s.Y), new Color("A63A28"));
        else if (isPressed)
            DrawRect(new Rect2(0, 0, s.X, s.Y), new Color("7E2A1C"));
        else if (mode == BaseButton.DrawMode.Hover)
            DrawRect(new Rect2(0, 0, s.X, s.Y), ShopTheme.StageHover);

        float ox = (s.X - 20f) * 0.5f;
        float oy = (s.Y - 20f) * 0.5f;
        // Notice is carried by the badge only: a red glyph plus a red dot reads as a broken icon.
        var ink = (_active || isPressed) ? Colors.White : ShopTheme.Ink;
        const float w = 1.8f;

        ShopIcons.DrawIcon(this, MapKind(_kind), new Rect2(ox, oy, 20f, 20f), ink, w);

        if (_count > 0) ShopIcons.DrawCountBadge(this, new Vector2(s.X - 10f, 9.5f), _count);
    }

    private static ShopIconKind MapKind(HudIconKind kind) => kind switch
    {
        HudIconKind.Warehouse => ShopIconKind.Warehouse,
        HudIconKind.Commission => ShopIconKind.Commission,
        HudIconKind.Mailbox => ShopIconKind.Mailbox,
        HudIconKind.Ledger => ShopIconKind.Ledger,
        HudIconKind.Settings => ShopIconKind.Settings,
        _ => ShopIconKind.Settings
    };
}
