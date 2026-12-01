---
id: sq1_day6
entry: start
---

## start
- speaker: 李霏
- portrait: t1_son
- expression: neutral
- next: n02

欢迎光临，请问想买点什么？

## n02
- speaker: 中年男子
- portrait: t1_son
- expression: somber
- next: n03

请问你是李霖老爷子的孙子、在这里代班的李霏吗？

## n03
- speaker: 李霏
- portrait: t1_son
- expression: neutral
- next: n04

我是。您是……有什么急事吗？

## n04
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- branch: sq1_veg_bought >= 1 -> n04_bought
- next: n04_none

我叫纪秋兰，纪仪是我爸。……我爸这两天突发心肌梗塞，走得很突然。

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

（一只玻璃雪景球，方寸大小间大雪纷飞。）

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

节哀顺变，纪叔，谢谢您还特意跑这么一趟。

## n08
- speaker: 纪秋兰
- portrait: t1_son
- expression: somber
- next: n09

话送到、东西交到，我就不多打扰了。

## n09
- speaker: 李霏
- portrait: t1_son
- expression: somber

……纪叔慢走。
