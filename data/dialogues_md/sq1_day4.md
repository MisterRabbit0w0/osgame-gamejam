---
id: sq1_day4
entry: start
---

## start
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_4 1
- next: n02

小李，我又来了

## n02
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n03

您好！

## n03
- speaker: 纪叔
- portrait: t1_older
- expression: smile

我又收了点菜，你看看能收下吗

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

纪叔，你认识杜子隐吗？

## n05
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n06

认识，这个小伙子人还不错，就是太爱喝酒了些

## n06
- speaker: 阿林
- portrait: t1_older
- expression: serious
- next: n07

他已经来这里买了两次酒了，两次之间只隔了一天

## n07
- speaker: 阿林
- portrait: t1_older
- expression: serious
- next: n08

我感觉这有点超脱小饮怡情的范畴了

## n08
- speaker: 纪叔
- portrait: t1_older
- expression: somber
- next: n09

我和他也不太熟，没办法劝劝他

## n09
- speaker: 纪叔
- portrait: t1_older
- expression: serious
- next: n10

但要我说，你下次卖酒给他时，可以让他试试新东西

## n10
- speaker: 阿林
- portrait: t1_older
- expression: neutral
- next: n11

我懂了，他需要一些新东西把他从酒里吸引走

## n11
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n12

聪明！我喜欢和你这样的年轻人打交道

## n12
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n13

我先走了，田里还有事等着我打理

## n13
- speaker: 阿林
- portrait: t1_older
- expression: smile

您慢走
