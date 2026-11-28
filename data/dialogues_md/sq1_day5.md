<!-- 原稿第55行为“王叔好！今天也是来送菜的吗”，结合上下文统一修正姓氏笔误为“纪叔好！” -->
---
id: sq1_day5
entry: start
---

## start
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_5 1, SetSonPerspective 1
- next: n02

看到你和镇上的人越来越熟，真让人开心

## n02
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n03

纪叔好！今天也是来送菜的吗

## n03
- speaker: 纪叔
- portrait: t1_older
- expression: smile

猜对喽，刚刚从田里拿的，你看看要不要？

### Choices
- [按固定价收下纪叔带来的新鲜蔬菜] -> n04
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n04

## n04
- speaker: 阿林
- portrait: t1_older
- expression: neutral
- next: n05

纪叔，你去过别的地方吗？

## n05
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n06

去过，年轻时走南闯北的，到了不少地方

## n06
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n07

到头来，还是这个小镇最适合我

## n07
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n08

这是个很让人舒服的小镇

## n08
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n09

听到从外边来的年轻人也这么说，我就知道自己没选错

## n09
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n10

我要回去种菜了，剩下的等闲一点时再聊吧

## n10
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n11

下次来我送你些纪念品，是我年轻时到各种地方去拿到的，摆在店里也作个装饰

## n11
- speaker: 阿林
- portrait: t1_older
- expression: smile

请慢走，欢迎下次再来！
