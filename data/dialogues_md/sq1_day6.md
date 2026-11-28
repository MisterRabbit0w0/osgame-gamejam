---
id: sq1_day6
entry: start
---

## start
- speaker: 阿林
- portrait: t1_son
- expression: neutral
- next: n02

欢迎光临，请问是想买什么东西？

## n02
- speaker: 青年
- portrait: t1_son
- expression: somber
- next: n03

请问你是这里的代理店主李先生吗？

## n03
- speaker: 阿林
- portrait: t1_son
- expression: neutral
- next: n04

我是。是有什么事情吗

## n04
- speaker: 纪叔之子
- portrait: t1_son
- expression: somber
- next: n05

家尊纪仪先生在近日仙逝，他让我将这个纪念品送给你

## n05
- speaker: 旁白
- portrait: t1_son
- expression: somber
- enter: GiveMemorial memorial_snow_globe, SetFlag sq1_stage_6 1, SetFlag sq1_completed 1, SetSonPerspective 2, RecordNeighborHelp 1
- next: n06

（一个雪景球，方寸大小间大雪纷飞）

## n06
- speaker: 阿林
- portrait: t1_son
- expression: somber
- next: n07

……

## n07
- speaker: 阿林
- portrait: t1_son
- expression: somber
- next: n08

节哀顺变，谢谢你跑这么一趟了

## n08
- speaker: 纪叔之子
- portrait: t1_son
- expression: somber
- next: n09

那我就不多打扰了

## n09
- speaker: 阿林
- portrait: t1_son
- expression: somber

……慢走
