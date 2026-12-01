---
id: sq1_day3
entry: start
---

## start
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_3 1
- next: n02

李霏，今天生意怎么样？

## n02
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n03

纪爷爷好！和平常一样，大差不差。

## n03
- speaker: 纪仪
- portrait: t1_older
- expression: smile

这是这两天收的蔬菜，你看看品相怎么样？

### Choices
- [按固定价收下纪爷爷带来的新鲜蔬菜] -> n03_accept
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n03_decline

## n03_accept
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n04

好嘞，刚摘下来的青菜还带着露水呢，摆店里准好卖。

## n03_decline
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n04

不打紧，铺子得先顾着周转，这菜我拎回去分给街坊吃。

## n04
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n05

您菜园有多大呢，看您每两天就来一趟？

## n05
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n06

不小了，把每个季节收的菜放一起，足够把这儿放得满满当当。

## n06
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n07

您种这么多菜，是为了卖钱吗？

## n07
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n08

大部分要么吃了，要么送人了。

## n08
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n09

留一些像这样卖出来，攒些钱来年买种子种。

## n09
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n10

您费这么大功夫侍弄这片菜园，是打从年轻时就喜欢种地吗？

## n10
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n11

以前是我老伴在种。

## n11
- speaker: 纪仪
- portrait: t1_older
- expression: somber
- next: n12

老伴走后，我看着这些没打理的菜地，心里空落落的。

## n12
- speaker: 纪仪
- portrait: t1_older
- expression: somber
- next: n13

知道我老伴的人越来越少了，知道我老伴喜欢种菜的人也越来越少了。

## n13
- speaker: 纪仪
- portrait: t1_older
- expression: serious
- next: n14

种些东西拿去和别人讲，就会有新的人知道，我老伴是喜欢种菜的。

## n14
- speaker: 李霏
- portrait: t1_older
- expression: serious
- next: n15

您老伴生前，一定是个顶好的人。

## n15
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n16

那是当然。

## n16
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n17

天阴了，要下雨，我就先走了。

## n17
- speaker: 李霏
- portrait: t1_older
- expression: smile

纪爷爷，您路上慢着点儿！
