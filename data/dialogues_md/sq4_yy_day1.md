---
id: sq4_yy_day1
entry: n02
---

## n02
- speaker: 杨易
- portrait: t4
- expression: smile
- enter: SetFlag sq4_stage_1 1, AdvanceQuest sq4 1
- next: n03

上午好

## n03
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n04

欢迎光临

## n04
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n05

……

## n05
- speaker: 阿林
- portrait: t4
- expression: nervous
- next: n06

……

## n06
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n07

你刚刚已经看过三次店名了

## n07
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n08

我再确认一下，这里是守望小铺吧？售货员是一个老爷爷的那个？

## n08
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n09

这里是守望小铺

## n09
- speaker: 杨易
- portrait: t4
- expression: surprised
- next: n10

但你看起来不像年龄很大的样子

## n10
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n11

我是他儿子阿林，老人家让我来代班

## n11
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n12

那就好！最近订单很多，忙到现在我才有时间出来逛逛。还以为这家店已经易主了呢

## n12
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n13

所以你是来买什么的呢？这位小姐……怎么称呼？

## n13
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n14

杨易。我们差不多大，叫我全名就好

## n14
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n15

看来老人家没和你提起过我

## n15
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n16

他连这家店是干什么的都没说明白。还好之前有位爷爷向我介绍了一下

## n16
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n17

那还真是符合他的风格

## n17
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n18

从小到大我也习惯了

## n18
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n19

不过你也不用太紧张，这个小镇上是没有那种人的，没有那种咄咄逼人，盯着你做错的事情骂个狗血淋头的人

## n19
- speaker: 阿林
- portrait: t4
- expression: smile
- next: n20

这么说还真是让我感觉有点放松

## n20
- speaker: 杨易
- portrait: t4
- expression: smile
- branch: item:wooden_toy>=1 -> n21_has
- next: n21_none

不管怎样，我正在收集各种木头玩具，如果店铺里有的话我会很开心的！

## n21_has
- speaker: 阿林
- portrait: t4
- expression: smile

其实现在就有

### Choices
- [把架上的木头玩具卖给杨易] -> n22
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [先留着店里的存货，今天暂不出售] -> n21_keep

## n21_keep
- speaker: 杨易
- portrait: t4
- expression: neutral
- next: n25

没关系，那等你哪天方便卖了再告诉我！

## n21_none
- speaker: 阿林
- portrait: t4
- expression: nervous
- next: n25

今天店里暂时还没有木头玩具，不过我会帮你留意的

## n22
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n23

太感谢了！这个就是我想要的

## n23
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n24

没什么，我也拿到钱了

## n24
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n25

但是如果没有你，我有钱也买不到这些

## n25
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n26

好了，我得赶快回去了，下午我要把做好的东西送给预订的人

## n26
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n27

记得留意一下木头玩具！

## n27
- speaker: 阿林
- portrait: t4
- expression: neutral

……她的阳光有点刺到我了。
