---
id: sq4_yy_day1
entry: n02
---

## n02
- speaker: 年轻姑娘
- portrait: t4
- expression: smile
- enter: SetFlag sq4_stage_1 1
- next: n03

下午好！

## n03
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n04

欢迎光临。

## n04
- speaker: 年轻姑娘
- portrait: t4
- expression: nervous
- next: n05

……

## n05
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n06

……

## n06
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n07

你刚刚已经看过三次店名了。

## n07
- speaker: 年轻姑娘
- portrait: t4
- expression: nervous
- next: n08

我再确认一下，这里是守望小铺吧？平时守在柜台后面的是位老爷爷的那个？

## n08
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n09

这里是守望小铺。

## n09
- speaker: 年轻姑娘
- portrait: t4
- expression: surprised
- next: n10

可你看起来年纪跟我差不多大呀。

## n10
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n11

我是他孙子李霏。爷爷出门给老朋友庆生去了，这十五天让我替他照看铺子。

## n11
- speaker: 年轻姑娘
- portrait: t4
- expression: smile
- next: n12

那就好！最近手头画儿赶得紧，忙到现在才得空出来逛逛，还以为这家店已经易主了呢。

## n12
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n13

所以你是来买什么的呢？这位姑娘……怎么称呼？

## n13
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n14

我叫秦相守。咱俩年纪相仿，叫我名字就好。

## n14
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n15

看来李爷爷没和你提起过我。

## n15
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n16

他连这家店平日怎么张罗都没细说。还好早上有位纪爷爷过来，帮我理了一遍门道。

## n16
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n17

那还真是符合他的风格。

## n17
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n18

从小到大我也习惯了。

## n18
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n19

不过你也不用太拘谨，这个小镇上没有那种人——没有那种咄咄逼人、专门盯着你做错的事不放的人。

## n19
- speaker: 李霏
- portrait: t4
- expression: smile
- next: n20

听你这么说，倒是真让人放松了点。

## n20
- speaker: 秦相守
- portrait: t4
- expression: smile
- branch: item:wooden_toy>=1 -> n21_has
- next: n21_none

说回正事，我正在收集各种木头玩具作参考，要是店里有的话我会很开心的！

## n21_has
- speaker: 李霏
- portrait: t4
- expression: smile

其实现在架上就有一件。

### Choices
- [把架上的木头玩具卖给秦相守] -> n22
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [先留着店里的存货，今天暂不出售] -> n21_keep

## n21_keep
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n25

没关系，那等你哪天方便卖了再告诉我！

## n21_none
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n25

今天店里暂时还没有木头玩具，不过我会帮你留意的。

## n22
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n23

太感谢了！这个正是我想要的。

## n23
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n24

没什么，我也照价收了钱。

## n24
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n25

可要是没有你留着门、替我看顾货架，我有钱也买不到这些呀。

## n25
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n26

好了，我得赶快回去了，还得趁天黑前把约好的东西交到人家手里。

## n26
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n27

记得帮我留意一下木头玩具！

## n27
- portrait: t4
- expression: neutral

（她那股亮堂的朝气，差点照得我有些发晃。）
