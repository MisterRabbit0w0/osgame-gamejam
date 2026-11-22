using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class EndingView : Control
{
    public event Action? ReturnToTitleRequested;

    private Label _titleLabel = null!;
    private Label _bodyLabel = null!;
    private HFlowContainer _memorialStrip = null!;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.BgCream };
        AddChild(bgFallback);
        ShopTheme.FillParent(bgFallback);

        var bgTex = AssetCatalog.GetBackground("title_bg");
        if (bgTex is not null)
        {
            var bgArt = new TextureRect
            {
                Texture = bgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(bgArt);
            ShopTheme.FillParent(bgArt);

            var veil = new ColorRect
            {
                Color = new Color(0.16f, 0.10f, 0.05f, 0.36f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(veil);
            ShopTheme.FillParent(veil);
        }

        var center = new CenterContainer();
        AddChild(center);
        ShopTheme.FillParent(center);

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(780, 540)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanel(ShopTheme.BgPaperTranslucent, ShopTheme.WoodDark, 3, 14, 30, withShadow: true));
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 16);
        card.AddChild(vbox);

        _titleLabel = ShopTheme.MakeTitleLabel("", 36, ShopTheme.WoodDark);
        _titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_titleLabel);

        vbox.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(scroll);

        var bodyVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyVBox.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(bodyVBox);

        _bodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _bodyLabel.AddThemeFontSizeOverride("font_size", 19);
        bodyVBox.AddChild(_bodyLabel);

        _memorialStrip = new HFlowContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _memorialStrip.AddThemeConstantOverride("h_separation", 10);
        _memorialStrip.AddThemeConstantOverride("v_separation", 8);
        bodyVBox.AddChild(_memorialStrip);

        var backBtn = new Button
        {
            Text = "返回标题页",
            CustomMinimumSize = new Vector2(220, 48)
        };
        ShopTheme.StylePrimaryButton(backBtn, ShopTheme.Terracotta, ShopTheme.TerracottaHover);
        backBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        vbox.AddChild(backBtn);
    }

    public void ShowEnding(GameSession session)
    {
        var st = session.State;

        foreach (var child in _memorialStrip.GetChildren())
        {
            child.QueueFree();
        }

        if (st.Phase == GamePhase.Bankruptcy)
        {
            _titleLabel.Text = "资金链断裂 · 停业整顿";
            _titleLabel.AddThemeColorOverride("font_color", ShopTheme.Terracotta);
            _bodyLabel.Text =
                $"在第 {st.Day} 天打烊结算水电费后，店里账面仅剩 ¥{st.Cash}，周转资金彻底断裂。\n\n" +
                $"累计成交 {st.LedgerHistory.Sum(l => l.TradesCompleted)} 笔交易。\n" +
                "小本生意既要守住街坊人情，也得盯紧每日水电与现金流。整理好思路，再试一次吧。";
        }
        else
        {
            _titleLabel.Text = "二十日守望 · 灯火长明";
            _titleLabel.AddThemeColorOverride("font_color", ShopTheme.SageGreen);

            var lines = new List<string>
            {
                $"你稳稳撑过了 {session.Data.Config.TotalDays} 天，最终账面结余 ¥{st.Cash}，累计完成 {st.LedgerHistory.Sum(l => l.TradesCompleted)} 笔街坊往来。",
                "父亲治好老寒腿回到青山镇，看着擦得锃亮的柜台和贴满人情的账本，父子俩相视一笑。你不再把这间铺子只看作冰冷的利润表，而明白了守望邻里、代际传承的分量。",
                "",
                "—— 街坊近况回顾 ——",
                st.Story.HasFlag("sq1_completed")
                    ? "• 周老伯的黄铜怀表与青花小杯稳稳摆在店墙陈列架上，老街坊来喝茶时总还会提起他。"
                    : "• 隔日登门的周老伯依旧记挂着小铺。",
                st.Story.HasFlag("sq2_got_radio")
                    ? "• 老李靠着你修好的红灯收音机戒掉了晚酒，听着省台评书重拾了干劲。"
                    : "• 老李下班后仍时常在巷口独自发愁。",
                st.Story.HasFlag("sq3_helped")
                    ? "• 小周在县城稳住了零工，给妹妹买上了药，也记着小铺给过的那份体面。"
                    : "• 巷尾的小周之后很少再踏进店门。",
                $"• 收藏客阿明从你手里淘走了 {st.Story.GetFlag("collector_sales_count")} 件心爱的老物件。",
                $"• 爱看报的老陈一共与你畅聊了 {st.Story.GetFlag("sq5_chats")} 次镇外的新鲜变化。"
            };
            _bodyLabel.Text = string.Join("\n", lines);

            foreach (var mid in st.MemorialIds)
            {
                var def = session.Data.GetItem(mid);
                var name = def?.Name ?? mid;

                var plaque = new PanelContainer();
                plaque.AddThemeStyleboxOverride("panel", ShopTheme.MakePanel(ShopTheme.BgCream, ShopTheme.GoldAccent, 2, 8, 8));

                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                plaque.AddChild(row);

                row.AddChild(ShopTheme.MakeItemIconWidget(mid, name, 44, isMemorial: true));
                var lbl = new Label
                {
                    Text = name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                lbl.AddThemeFontSizeOverride("font_size", 15);
                lbl.AddThemeColorOverride("font_color", ShopTheme.WoodDark);
                row.AddChild(lbl);

                _memorialStrip.AddChild(plaque);
            }
        }
    }
}
