---
id: main_day20_inheritance
entry: start
---

## start
- speaker: 王婶
- portrait: town_aunt
- expression: smile
- enter: SetFlag main_day20_done 1, SetSonPerspective 3, RecordNeighborHelp 1
- next: reflection_narration

李霏，满十五天啦！一早拉开卷闸门，外头青石板路晒着晨光多亮堂。张叔他们听说你爷爷李霖给老友庆完生、今天忙完就该赶班车回镇了，托我头一个来道声辛苦。

## reflection_narration
- portrait: town_aunt
- expression: warm
- next: reflection

（王婶望了眼擦得锃亮的柜台和后面静静立着的陈列架，眼角满是笑意。）

## reflection
- speaker: 王婶
- portrait: town_aunt
- expression: warm

这十五天，老街的这扇门一天没落空，来往的街坊谁不是带着笑脸出门的？你爷爷回来瞧见，心里准比吃蜜还甜。

### Choices
- [“这间小铺守着整条街的冷暖，以后得闲了我也常回来帮爷爷搭把手。”] -> end_inherit
- [“等今天记完最后一笔账，我留着柜台灯等爷爷回来喝杯热茶。”] -> end_lamp

## end_inherit
- speaker: 王婶
- portrait: town_aunt
- expression: warm
- next: end_inherit_close

这话听着真舒坦！不耽误你迎早市第一拨客人了，我先上街买菜去，回头再来！

## end_inherit_close
- speaker: 李霏
- portrait: town_aunt
- expression: warm

您慢走。……上午的日光正好，该迎第十五天的街坊进门了。

## end_lamp
- speaker: 王婶
- portrait: town_aunt
- expression: warm
- next: end_lamp_close

是这个理儿，爷孙俩凑在一块喝杯热茶才像样！那我先去早市忙活啦，你照应着最后这一天！

## end_lamp_close
- speaker: 李霏
- portrait: town_aunt
- expression: warm

放心吧，王婶。这第十五天，我一定替爷爷守得周周全全的。
