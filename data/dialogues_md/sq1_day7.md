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

欢迎光临，你是……

## n02
- speaker: 纪秋兰
- portrait: t1_son
- expression: neutral

老板，这是田里新采的蔬菜，你看看品相好不好？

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

现在纪爷爷的菜田是由你打理的吗？

## n04
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n05

是由我打理的。我还有自己的工作要做，难免会有些力不从心……

## n05
- speaker: 纪秋兰
- portrait: t1_son
- expression: serious
- branch: sq1_day7_bought -> n06_bought
- next: n06_none

但我不想让这些菜田荒废下去，所以尽力而为吧

## n06_bought
- speaker: 李霏
- portrait: t1_son
- expression: warm
- next: n07

如果有我能帮上忙的地方，尽管和我说就是了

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

谢谢你

## n08
- speaker: 李霏
- portrait: t1_son
- expression: smile
- next: n09

不用谢，我也想为纪爷爷做些事情

## n09
- speaker: 纪秋兰
- portrait: t1_son
- expression: neutral
- next: n10

我要走了，今天还有工作要忙

## n10
- speaker: 李霏
- portrait: t1_son
- expression: smile

欢迎下次再来
