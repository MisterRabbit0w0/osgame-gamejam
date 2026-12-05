---
id: sq1_day6
entry: start
---

## start
- speaker: 李霏
- portrait: t1_son
- expression: neutral
- next: n02

欢迎光临，请问是想买什么东西？

## n02
- speaker: 中年男子
- portrait: t1_son
- expression: somber
- next: n03

请问你是这里的代理店主李先生吗？

## n03
- speaker: 李霏
- portrait: t1_son
- expression: neutral
- next: n04

我是。是有什么事情吗

## n04
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- branch: sq1_veg_bought >= 1 -> n04_bought
- next: n04_none

家尊纪仪先生在近日仙逝，他让我将这个纪念品送给你

## n04_bought
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n05

他前几天还在家里念叨，说多亏你愿意隔三岔五收他的菜，让他心里踏实。这件纪念品是他早就备好、本来打算亲自给你送过来的。

## n04_none
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n05

他跟李霖叔是老街坊，看你头一回一个人帮着守店不容易，生前早就挑好了这件纪念品，本来打算这几天亲自送过来给你摆在店里。

## n05
- portrait: t1_son
- expression: somber
- enter: GiveMemorial memorial_snow_globe, SetFlag sq1_stage_6 1, SetFlag sq1_completed 1, SetSonPerspective 2, RecordNeighborHelp 1
- next: n06

（一个雪景球，方寸大小间大雪纷飞）

## n06
- speaker: 李霏
- portrait: t1_son
- expression: somber
- next: n07

……

## n07
- speaker: 李霏
- portrait: t1_son
- expression: somber
- next: n08

节哀顺变，谢谢你跑这么一趟了

## n08
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n09

那我就不多打扰了

## n09
- speaker: 李霏
- portrait: t1_son
- expression: somber

……慢走
