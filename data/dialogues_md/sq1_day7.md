---
id: sq1_day7
entry: start
---

## start
- speaker: 李霏
- portrait: t1_son
- expression: surprised
- enter: SetFlag sq1_stage_7 1
- next: n02

纪叔？您今天怎么拎着菜过来了？

## n02
- speaker: 纪秋兰
- portrait: t1_son
- expression: neutral

李霏，这是园子里新采的蔬菜，你看看品相怎么样？

### Choices
- [按固定价收下园子里新采的蔬菜] -> n02_accept
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1, SetFlag sq1_day7_bought 1
- [手头周转不便，今天先不收菜了] -> n02_decline

## n02_accept
- speaker: 纪秋兰
- portrait: t1_son
- expression: warm
- next: n03

行，你收着就好，价钱还照我爸以前定下的老规矩算。

## n02_decline
- speaker: 纪秋兰
- portrait: t1_son
- expression: neutral
- next: n03

没关系，铺子周转紧就先紧着店里，我拿回去给街坊们分分。

## n03
- speaker: 李霏
- portrait: t1_son
- expression: neutral
- next: n04

现在纪爷爷那片菜园，是您接手打理了吗？

## n04
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n05

是我接过来了。我平常还有自己的工作要跑，难免会有些力不从心……

## n05
- speaker: 纪秋兰
- portrait: t1_son
- expression: serious
- branch: sq1_day7_bought -> n06_bought
- branch: sq1_veg_bought >= 1 -> n06_bought
- next: n06_none

不过我不想让父亲一直在的菜园荒废下去，能打理多少是多少吧。

## n06_bought
- speaker: 李霏
- portrait: t1_son
- expression: warm
- next: n07

往后只要铺子周转得开，您就把菜捎过来。园子里要是有需要搭把手的杂活，也尽管跟我说就是了。

## n06_none
- speaker: 李霏
- portrait: t1_son
- expression: warm
- next: n07

今儿手头紧没能收下菜，但以后铺子宽裕了照样收。园子里要是有搬东西、照看的事需要搭把手，纪叔您尽管开口。

## n07
- speaker: 纪秋兰
- portrait: t1_son
- expression: warm
- next: n08

谢谢你，李霏。

## n08
- speaker: 李霏
- portrait: t1_son
- expression: smile
- next: n09

不用谢，我也想替纪爷爷守着这份念想。

## n09
- speaker: 纪秋兰
- portrait: t1_son
- expression: neutral
- next: n10

我先走了，今天还有工作要忙。

## n10
- speaker: 李霏
- portrait: t1_son
- expression: smile

纪叔您慢走，有空常来。
