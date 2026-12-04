---
id: main_day9_midgame
entry: start
---

## start
- speaker: 张叔
- portrait: town_uncle
- expression: smile
- enter: SetFlag main_midgame_done 1, SetSonPerspective 1
- branch: cash >= 120 -> start_steady
- next: start_tight

李霏，我刚从县城拉完农机配件回来，顺道碰见去给你爷爷庆生的熟人啦！

## start_steady
- speaker: 张叔
- portrait: town_uncle
- expression: smile
- next: memory_snow

听说李霖老爷子精神头好着呢，正跟老伙计们下棋叙旧！我也瞧见你这铺子货架齐整、手头宽裕，路过的街坊都夸你把店理得挺稳当。

## start_tight
- speaker: 张叔
- portrait: town_uncle
- expression: warm
- next: memory_snow

听说李霖老爷子精神头好着呢，正跟老伙计们下棋叙旧！不过瞧你今儿柜台边紧了些，头回独自看店遇上资金周转不便也正常，稳着劲儿慢慢来，别硬撑。

## memory_snow
- speaker: 张叔
- portrait: town_uncle
- expression: warm
- next: memory

说起来，十年前一个大雪夜我货车半路抛锚，多亏你爷爷大冷天翻出两只手电筒和暖水瓶借我应急，一分押金都没要。

## memory
- speaker: 张叔
- portrait: town_uncle
- expression: warm

那时候我就觉着，青山镇离了大百货能过，离了这间老铺子可真不方便。

### Choices
- [“张叔，这几天看着大伙来来往往，我好像有点明白爷爷为什么总按老价钱做买卖了。”] -> reply_growth
  - do: RecordNeighborHelp 1
- [“劳您记挂，铺子还照常开着门，请跟大伙说声让爷爷安心给老友庆生。”] -> reply_steady
  - do: RecordNeighborHelp 1

## reply_growth
- speaker: 张叔
- portrait: town_uncle
- expression: smile

哟，你爷爷听见这话，比喝两盅老酒还高兴！十五天已经过半啦，街坊们都认你这个小老板！

## reply_steady
- speaker: 张叔
- portrait: town_uncle
- expression: warm
- branch: cash >= 120 -> reply_steady_well
- next: reply_steady_tight

中！准保把话带到。

## reply_steady_well
- speaker: 张叔
- portrait: town_uncle
- expression: smile

这几天东家闲置的物件经你手又解了西家的急，铺子账目稳稳当当，你爷爷选你照看小铺没看走眼。

## reply_steady_tight
- speaker: 张叔
- portrait: town_uncle
- expression: warm

这几天东家闲置的物件经你手也帮了不少街坊，手头一时紧点不怕，路子走顺了就活泛了，你爷爷选你照看小铺没看走眼。
