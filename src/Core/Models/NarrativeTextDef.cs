namespace Shopkeeper.Core.Models;

public sealed class EndingsDef
{
    public BankruptcyEndingDef Bankruptcy { get; set; } = new();
    public GoodEndingDef GoodEnding { get; set; } = new();
}

public sealed class BankruptcyEndingDef
{
    public string Title { get; set; } = "周转中断 · 暂停营业";
    public string LeadParagraph { get; set; } =
        "第 {day} 日打烊扣除水电开销后，账面结余跌至 {cash}，店内已无足够现钱进货周转。";
    public List<string> Notes { get; set; } = new()
    {
        "卷闸门暂时落下，只能等父亲从县城回来后再作盘算。"
    };
}

public sealed class GoodEndingDef
{
    public string Title { get; set; } = "二十日期满 · 灯火照常";
    public string LeadParagraph { get; set; } =
        "二十天期满，父亲治好老寒腿搭早班车回到青山镇。柜台擦得干净，账本收支分明，一进一出的物件旁都记着街坊的名字。父子俩泡上热茶对完账，谁也没再提关店的事。";
    public List<EndingEpilogueDef> Epilogues { get; set; } = CreateDefaultEpilogues();

    public static List<EndingEpilogueDef> CreateDefaultEpilogues() => new()
    {
        new EndingEpilogueDef
        {
            Id = "sq1",
            ConditionFlag = "sq1_completed",
            Text = "周老伯留下的黄铜怀表与青花小杯摆在柜台后，熟客进门喝茶时总还会提起他。",
            FallbackText = "隔日登门的周老伯依旧记挂着守望小铺。"
        },
        new EndingEpilogueDef
        {
            Id = "sq2",
            ConditionFlag = "sq2_got_radio",
            Text = "老李靠着修好的红灯收音机戒掉了晚酒，每晚八点准时打开省台听评书。",
            FallbackText = "老李下班后仍时常在巷口独自发愁。"
        },
        new EndingEpilogueDef
        {
            Id = "sq3",
            Branches = new List<EndingEpilogueBranchDef>
            {
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq3_helped_cash" } },
                    Text = "小周在县城工地站稳了脚，给妹妹买上了退烧药，双倍还清了应急钱，也一直记着铺子留给他的体面。"
                },
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq3_helped" } },
                    Text = "小周在县城工地站稳了脚，给妹妹买上了退烧药，也记着铺子留给他的体面。"
                },
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq3_strict", "sq3_followup_done" } },
                    Text = "被当场喝住的小周靠扛活挣了干净钱，先寄道歉信又登门赔了不是，往后总算能挺直腰杆进门买东西。"
                }
            },
            FallbackText = "巷尾的小周之后很少再踏进店门。"
        },
        new EndingEpilogueDef
        {
            Id = "sq4",
            Branches = new List<EndingEpilogueBranchDef>
            {
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq4_completed", "sq4_toy_sales" } },
                    Text = "杨易不仅从店里收走了 {sq4_toy_sales} 件木头玩具，还亲手雕了一只略显歪扭却心意十足的小木偶送来铺子，与刚返镇的父亲一道把柜台前的故事记进了画里。"
                },
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq4_completed" } },
                    Text = "杨易带着亲手雕刻的小木头玩具来到铺子，与刚返镇的父亲照了面；她和阿林那幅墨迹歪斜的小画也摆在了柜台一角。"
                },
                new()
                {
                    Lock = new StoryPrerequisiteLockDef { RequiredFlags = new List<string> { "sq4_toy_sales" } },
                    Text = "杨易这二十天里从店里带走了 {sq4_toy_sales} 件木头玩具，每次经过铺子总要和阿林唠几句画画与镇上的趣事。"
                }
            },
            FallbackText = "小镇画师杨易常经过老街铺子打听木头玩具，虽这阵子没凑齐合眼的，仍常在巷口写生。"
        },
        new EndingEpilogueDef
        {
            Id = "sq5",
            ConditionFlag = "sq5_chats",
            Text = "老陈趴在柜台边与你聊了 {sq5_chats} 回镇报上的新变化。",
            FallbackText = "老陈仍旧夹着《青山镇报》在街口踱步，总盼着找个清闲晌午进来聊两句镇外的新鲜事。"
        }
    };
}

public sealed class EndingEpilogueBranchDef
{
    public string? ConditionFlag { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public string Text { get; set; } = "";
}

public sealed class EndingEpilogueDef
{
    public string Id { get; set; } = "";
    public string? ConditionFlag { get; set; }
    public StoryPrerequisiteLockDef? Lock { get; set; }
    public List<EndingEpilogueBranchDef> Branches { get; set; } = new();
    public string Text { get; set; } = "";
    public string? FallbackText { get; set; }
}

public sealed class NarrativeTextsDef
{
    public string DefaultBuyGreetingTemplate { get; set; } =
        "老板，店里有「{item}」吗？我按老价钱 ¥{price} 要一件。";
    public string DefaultSellGreetingTemplate { get; set; } =
        "家里闲着的，拿来给你瞧瞧。";
    public string FallbackPaperHeadlineTemplate { get; set; } =
        "青山镇报 · 第 {day} 日";
    public string FallbackPaperSubHeadline { get; set; } =
        "青山镇报 · 集市如常，秋意渐浓";
    public string FallbackPaperBody { get; set; } =
        "镇上各条巷子照常开市，供销社与个体小铺往来平稳，街坊们忙着置办入秋用的杂货。";

    public List<PerspectiveReflectionDef> SonEveningReflections { get; set; } = CreateDefaultReflections();
    public List<CollectorMilestoneDef> CollectorMilestones { get; set; } = CreateDefaultCollectorMilestones();

    public static List<PerspectiveReflectionDef> CreateDefaultReflections() => new()
    {
        new PerspectiveReflectionDef
        {
            MinPerspective = 0,
            Text = "今天又算了一笔账。老爸定下的价钱薄利得很，可街坊们拿着东西顺手聊两句家常，倒也没像我想得那样亏本。"
        },
        new PerspectiveReflectionDef
        {
            MinPerspective = 1,
            Text = "收进来的旧物件转手解了另一家人的急用。有间明码实价的铺子在街口周转，街坊调剂余缺顺当不少。"
        },
        new PerspectiveReflectionDef
        {
            MinPerspective = 2,
            Text = "柜台后的陈列越来越多，记在账本边上的街坊名字也越来越熟。现在我总算明白，老爸为什么舍不得关掉这间铺子。"
        },
        new PerspectiveReflectionDef
        {
            MinPerspective = 3,
            Text = "二十天撑过来了。守着这间铺子、照应左邻右舍，本来就是一家人传下来的本分。"
        }
    };

    public static List<CollectorMilestoneDef> CreateDefaultCollectorMilestones() => new()
    {
        new CollectorMilestoneDef
        {
            RequiredSales = 3,
            Flag = "sq4_milestone_3",
            ExtraFlags = new List<string>(),
            QuestId = "sq4",
            QuestStage = 0,
            NeighborHelpBonus = 1,
            Notification = "杨易收齐了好几件木头玩具：离做出自己心里的那套玩具又近了一步！"
        },
        new CollectorMilestoneDef
        {
            RequiredSales = 5,
            Flag = "sq4_milestone_5",
            ExtraFlags = new List<string>(),
            QuestId = "sq4",
            QuestStage = 0,
            NeighborHelpBonus = 0,
            Notification = "杨易收齐了五件心仪的木头玩具，兴奋地说这下她的手工玩具套装总算能添齐最后几处细节。"
        }
    };
}

public sealed class PerspectiveReflectionDef
{
    public int MinPerspective { get; set; }
    public string Text { get; set; } = "";
}

public sealed class CollectorMilestoneDef
{
    public int RequiredSales { get; set; }
    public string Flag { get; set; } = "";
    public List<string> ExtraFlags { get; set; } = new();
    public string? QuestId { get; set; }
    public int QuestStage { get; set; }
    public int NeighborHelpBonus { get; set; }
    public string Notification { get; set; } = "";
}
