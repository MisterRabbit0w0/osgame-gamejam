---
id: sq1_day7
entry: start
---

## start
- speaker: 阿林
- portrait: t1_son
- expression: surprised
- enter: SetFlag sq1_stage_7 1
- next: n02

欢迎光临，你是……

## n02
- speaker: 纪叔之子
- portrait: t1_son
- expression: neutral

老板，这是田里新采的蔬菜，你看看品相好不好？

### Choices
- [按固定价收下田里新采的蔬菜] -> n03
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n03

## n03
- speaker: 阿林
- portrait: t1_son
- expression: neutral
- next: n04

现在纪叔的菜田是由你打理的吗？

## n04
- speaker: 纪叔之子
- portrait: t1_son
- expression: somber
- next: n05

是由我打理的。我还有自己的工作要做，难免会有些力不从心……

## n05
- speaker: 纪叔之子
- portrait: t1_son
- expression: serious
- next: n06

但我不想让这些菜田荒废下去，所以尽力而为吧

## n06
- speaker: 阿林
- portrait: t1_son
- expression: warm
- next: n07

如果有我能帮上忙的地方，尽管和我说就是了

## n07
- speaker: 纪叔之子
- portrait: t1_son
- expression: warm
- next: n08

谢谢你

## n08
- speaker: 阿林
- portrait: t1_son
- expression: smile
- next: n09

不用谢，我也想为纪叔做些事情

## n09
- speaker: 纪叔之子
- portrait: t1_son
- expression: neutral
- next: n10

我要走了，今天还有工作要忙

## n10
- speaker: 阿林
- portrait: t1_son
- expression: smile

欢迎下次再来
