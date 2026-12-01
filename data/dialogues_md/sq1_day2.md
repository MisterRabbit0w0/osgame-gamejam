---
id: sq1_day2
entry: start
---

## start
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_2 1
- next: n02

李霏，头两天站柜台还顺手吗？

## n02
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n03

纪爷爷好，您请进。

## n03
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n04

这两天生意怎么样？

## n04
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n05

还算稳当，多亏了您第一天帮我熟悉这里。

## n05
- speaker: 纪仪
- portrait: t1_older
- expression: smile

那就好。这是我早晨刚从园子里摘的菜，成色不错，你看着收吗？

### Choices
- [按固定价收下纪爷爷带来的新鲜蔬菜] -> n06
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1, SetFlag sq1_day2_bought 1
- [手头周转不便，今天先不收菜了] -> n06

## n06
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- branch: sq1_day2_bought -> n06_accept
- next: n06_decline

嗯，心里有数就好。

## n06_accept
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n06_story

这几把青菜水灵着呢，摆在货架上，晚点准有街坊顺手捎走。

## n06_decline
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n06_story

不打紧，做生意头一桩讲究手头活泛，你先留着本钱周转，这菜我顺道分给左右邻舍吃。

## n06_story
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n07

说起来，方才看你站在这儿算账的样子，我就想起你爷爷头一回开店时的光景。

## n07
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n08

那时候第一次来店里给他练手的也是我呢。

## n08
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n09

让您当了我们爷孙两代人的陪练，真是辛苦了。

## n09
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n10

没事没事，当时我刚和前一个店主告了别，还以为这家店就这么关门了呢。

## n10
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n11

结果第二天，你爷爷就坐到这个位置上了。

## n11
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n12

这间小铺能一直开下去，对老街上的街坊来说，真是个踏实去处。

## n12
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n13

那我先走了。

## n13
- speaker: 李霏
- portrait: t1_older
- expression: smile

纪爷爷您慢走。
