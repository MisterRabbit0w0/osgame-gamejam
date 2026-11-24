---
id: sq3_zhou_steal
entry: start
---

## start
- speaker: 阿林
- portrait: poor_zhou
- expression: nervous
- next: decide

（巷尾打零工的小周在食品货架前转悠了好几圈，脸色发青。趁你低头记账的工夫，他那双起满老茧的手抖得厉害，正慌张地把一盒奶糖往破袖口里塞。）

## decide
- speaker: 小周
- portrait: poor_zhou
- expression: nervous

（察觉到你的目光，小周整个人僵在货架旁，嘴唇发白，手指死死攥着衣角，却没敢立刻挪步。）

### Choices
- [把人悄悄叫到柜台边，递一份吃食并塞十块钱应急] -> kind
  - requireMinCash: 10
  - do: AdjustCash -10, SetFlag sq3_resolved 1, SetFlag sq3_helped 1, SetFlag sq3_helped_cash 1, SetStoryVar sq3_route cash, UnlockStory sq3_thief_followup, UnlockStory mail_sq3_zhou_helped_day15, AdvanceQuest sq3 1, RecordNeighborHelp 2
- [轻咳一声移开视线，不点破也不收钱，留他一份体面] -> subtle
  - do: SetFlag sq3_resolved 1, SetFlag sq3_helped 1, SetStoryVar sq3_route subtle, UnlockStory sq3_thief_followup, UnlockStory mail_sq3_zhou_helped_day15, AdvanceQuest sq3 1, RecordNeighborHelp 1
- [当场沉下脸严厉制止，请他把东西放回原处并离开] -> strict
  - do: SetFlag sq3_resolved 1, SetFlag sq3_strict 1, SetStoryVar sq3_route strict, UnlockStory mail_sq3_zhou_strict_day12, UnlockStory sq3_thief_strict_followup, AdvanceQuest sq3 1

## kind
- speaker: 小周
- portrait: poor_zhou
- expression: ashamed
- next: kind_2

（小周眼圈一下子红了，慌忙把奶糖放回货架，声音发哑。）对不住老板……秋收完找不到零工，我妹妹发烧两天啥也吃不下，我实在走投无路才起了糊涂念头。

## kind_2
- speaker: 小周
- portrait: poor_zhou
- expression: grateful

这十块钱我死记在心里！听说县城建筑队在招小工，我明儿一早就去扛活，结了第一笔工钱一定双倍还你！

## subtle
- speaker: 小周
- portrait: poor_zhou
- expression: ashamed
- next: subtle_2

（小周耳根涨得通红，愣了两秒，轻轻把铁盒摆回货架最整齐的位置，朝柜台深深鞠了一躬。）

## subtle_2
- speaker: 小周
- portrait: poor_zhou
- expression: grateful

谢谢老板没让我当街丢尽脸面……是我糊涂了。我这就去县城建筑队找正经活干，绝不再动歪心思。

## strict
- speaker: 小周
- portrait: poor_zhou
- expression: ashamed
- next: strict_2

对不起老板……是我鬼迷心窍，我这就放回去，马上走。

## strict_2
- speaker: 阿林
- portrait: poor_zhou
- expression: somber

（小周低着头快步钻出布帘。你把那盒奶糖摆正，心里五味杂陈。店规不能破，可街坊落难时的分寸，从来没那么好拿捏。）
