using Godot;
using Shopkeeper.Core;
using Shopkeeper.Core.State;

namespace Shopkeeper.GodotUI.Views;

public partial class EndingView : Control
{
    public event Action? ReturnToTitleRequested;

    private Label _titleLabel = null!;
    private HBoxContainer _statsRow = null!;
    private VBoxContainer _epilogueList = null!;
    private VBoxContainer _memorialSection = null!;
    private HFlowContainer _memorialStrip = null!;

    public override void _Ready()
    {
        ShopTheme.FillParent(this);

        var bgFallback = new ColorRect { Color = ShopTheme.PaperBg };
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
                Color = new Color(0.08f, 0.05f, 0.03f, 0.48f),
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
            CustomMinimumSize = new Vector2(780, 0)
        };
        card.AddThemeStyleboxOverride(
            "panel",
            ShopTheme.MakePanelPadding(ShopTheme.StageBg, ShopTheme.StageRuleStrong, 28, 24, 22, 28, 1, ShopTheme.RadiusPanel, withShadow: true));
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        card.AddChild(vbox);

        _titleLabel = ShopTheme.MakeHeading("", 28, ShopTheme.StageInk);
        vbox.AddChild(_titleLabel);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        _statsRow = new HBoxContainer();
        _statsRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(_statsRow);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var bodyVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyVBox.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(bodyVBox);

        _epilogueList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _epilogueList.AddThemeConstantOverride("separation", 7);
        bodyVBox.AddChild(_epilogueList);

        _memorialSection = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        _memorialSection.AddThemeConstantOverride("separation", 8);
        bodyVBox.AddChild(_memorialSection);

        _memorialSection.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));
        _memorialSection.AddChild(ShopTheme.MakeLabel("店墙留念", 13, ShopTheme.StageInkMuted));

        _memorialStrip = new HFlowContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _memorialStrip.AddThemeConstantOverride("h_separation", 14);
        _memorialStrip.AddThemeConstantOverride("v_separation", 8);
        _memorialSection.AddChild(_memorialStrip);

        vbox.AddChild(ShopTheme.MakeRule(ShopTheme.StageRule, 1));

        var backBtn = new Button
        {
            Text = "返回标题",
            CustomMinimumSize = new Vector2(148, 40),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd
        };
        ShopTheme.StyleStampButton(backBtn, 16, 8, 15);
        backBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        vbox.AddChild(backBtn);
    }

    public void ShowEnding(GameSession session)
    {
        var st = session.State;
        int totalTrades = st.LedgerHistory.Sum(l => l.TradesCompleted);

        ShopTheme.ClearChildrenImmediate(_statsRow);
        ShopTheme.ClearChildrenImmediate(_epilogueList);
        ShopTheme.ClearChildrenImmediate(_memorialStrip);

        AddStatCell(_statsRow, "经营天数", $"第 {st.Day} 日", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "账面结余", ShopTheme.FormatMoney(st.Cash), st.Cash < 0 ? new Color("E06B58") : ShopTheme.StageInkBrass);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "累计成交", $"{totalTrades} 笔", ShopTheme.StageInk);
        _statsRow.AddChild(ShopTheme.MakeVRule(ShopTheme.StageRule, 30));
        AddStatCell(_statsRow, "店墙留念", $"{st.MemorialIds.Count} 件", ShopTheme.StageInk);

        if (st.Phase == GamePhase.Bankruptcy)
        {
            _titleLabel.Text = "周转中断 · 暂停营业";
            _titleLabel.AddThemeColorOverride("font_color", new Color("E06B58"));

            AddParagraph(
                $"第 {st.Day} 日打烊扣除水电开销后，账面结余跌至 {ShopTheme.FormatMoney(st.Cash)}，店内已无足够现钱进货周转。",
                ShopTheme.StageInk,
                18);
            AddParagraph(
                "卷闸门暂时落下，只能等父亲从县城回来后再作盘算。",
                ShopTheme.StageInkMuted,
                16);
            _memorialSection.Visible = false;
        }
        else
        {
            _titleLabel.Text = "二十日期满 · 灯火照常";
            _titleLabel.AddThemeColorOverride("font_color", ShopTheme.StageInk);

            AddParagraph(
                "二十天期满，父亲治好老寒腿搭早班车回到青山镇。柜台擦得干净，账本收支分明，一进一出的物件旁都记着街坊的名字。父子俩泡上热茶对完账，谁也没再提关店的事。",
                ShopTheme.StageInk,
                17);

            var notes = new[]
            {
                st.Story.HasFlag("sq1_completed")
                    ? "周老伯留下的黄铜怀表与青花小杯摆在柜台后，熟客进门喝茶时总还会提起他。"
                    : "隔日登门的周老伯依旧记挂着老街小铺。",
                st.Story.HasFlag("sq2_got_radio")
                    ? "老李靠着修好的红灯收音机戒掉了晚酒，每晚八点准时打开省台听评书。"
                    : "老李下班后仍时常在巷口独自发愁。",
                st.Story.HasFlag("sq3_helped")
                    ? "小周在县城工地站稳了脚，给妹妹买上了退烧药，也记着小铺留给他的体面。"
                    : "巷尾的小周之后很少再踏进店门。",
                $"阿明二十天里从店里淘走了 {st.Story.GetFlag("collector_sales_count")} 件老物件，编好号摆进了镇小学的旧物展。",
                $"老陈趴在柜台边与你聊了 {st.Story.GetFlag("sq5_chats")} 回镇报上的新变化。"
            };

            foreach (var line in notes)
            {
                AddParagraph(line, ShopTheme.StageInkMuted, 15);
            }

            _memorialSection.Visible = st.MemorialIds.Count > 0;
            foreach (var mid in st.MemorialIds)
            {
                var def = session.Data.GetItem(mid);
                var name = def?.Name ?? mid;

                var itemRow = new HBoxContainer();
                itemRow.AddThemeConstantOverride("separation", 8);
                itemRow.AddChild(ShopTheme.MakeItemIconWidget(mid, name, 36, isMemorial: true, onDarkSurface: true));

                var lbl = ShopTheme.MakeLabel(name, 14, ShopTheme.StageInk);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                itemRow.AddChild(lbl);

                _memorialStrip.AddChild(itemRow);
            }
        }
    }

    private static void AddStatCell(HBoxContainer parent, string key, string val, Color valColor)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 2);
        col.AddChild(ShopTheme.MakeLabel(key, 12, ShopTheme.StageInkMuted));
        col.AddChild(ShopTheme.MakeHeading(val, 20, valColor));
        parent.AddChild(col);
    }

    private void AddParagraph(string text, Color color, int fontSize)
    {
        var lbl = ShopTheme.MakeLabel(text, fontSize, color);
        lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        lbl.AddThemeConstantOverride("line_spacing", 5);
        _epilogueList.AddChild(lbl);
    }
}
