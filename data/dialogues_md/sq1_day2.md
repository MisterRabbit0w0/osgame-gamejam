---
id: sq1_day2
entry: start
---

## start
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_2 1
- next: n02

小李好

## n02
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n03

欢迎光临

## n03
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n04

最近生意怎么样？

## n04
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n05

还算好，多亏了您第一天帮我熟悉这里

## n05
- speaker: 纪叔
- portrait: t1_older
- expression: smile

那就好。这是我新收的一些菜，如果你觉得成色不错就收下来吧

### Choices
- [按固定价收下纪叔带来的新鲜蔬菜] -> n06
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n06

## n06
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n07

看到你，我就想起你父亲第一次开店时的样子

## n07
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n08

那时候第一次来店里给他练手的也是我呢

## n08
- speaker: 阿林
- portrait: t1_older
- expression: smile
- next: n09

让您当我们两代人的陪练，真是辛苦了

## n09
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n10

没事没事，当时我刚和前一个店主告了别，还以为这家店就这么关门了呢

## n10
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n11

结果第二天，你父亲就坐到这个位置上了

## n11
- speaker: 纪叔
- portrait: t1_older
- expression: smile
- next: n12

有一个一直能开下去的店，对这个镇上的居民来说挺幸福的

## n12
- speaker: 纪叔
- portrait: t1_older
- expression: neutral
- next: n13

那我先走了

## n13
- speaker: 阿林
- portrait: t1_older
- expression: smile

您慢走
