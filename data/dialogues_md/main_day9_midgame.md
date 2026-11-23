---
id: main_day9_midgame
entry: start
---

## start
- speaker: 张叔
- portrait: town_uncle
- expression: smile
- enter: SetFlag main_midgame_done 1, SetSonPerspective 1
- next: memory

阿林，我刚从县城拉完农机配件回来，顺道拐去县医院瞧了眼你爸！老爷子气色挺红润，正跟同病房老头吹你把铺子管得井井有条呢。

## memory
- speaker: 张叔
- portrait: town_uncle
- expression: warm

说起来，十年前一个大雪夜我货车半路抛锚，多亏你爸大冷天翻出两只手电筒和暖水瓶借我应急，分文没多收。那时候我就觉着，青山镇离了大百货能过，离了这间老铺子可真不方便。

### Choices
- [“张叔，下次进城替我带话给爸，就说我开始懂他为什么不肯乱涨价了。”] -> reply_growth
  - do: RecordNeighborHelp 1
- [“替我跟爸报个平安，现金流稳得很，让他安心敷药治腿。”] -> reply_steady
  - do: RecordNeighborHelp 1

## reply_growth
- speaker: 张叔
- portrait: town_uncle
- expression: smile

哟，你爸听见这话，腿都能提前好三天！加油守着，过半啦，街坊们都认你这个小老板！

## reply_steady
- speaker: 张叔
- portrait: town_uncle
- expression: warm

中！准保把话带到。这十来天东家闲置的物件经你手又解了西家的急，你爸选你接班没看走眼。
