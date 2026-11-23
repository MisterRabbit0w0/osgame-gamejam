---
id: main_day20_inheritance
entry: start
---

## start
- speaker: 王婶
- portrait: town_aunt
- expression: smile
- enter: SetFlag main_day20_done 1, SetSonPerspective 3, RecordNeighborHelp 1
- next: reflection

阿林，满二十天啦！你瞧门外新铺好的青石板路，晒着秋阳多亮堂。李大娘、张叔他们听说老林今晚搭班车回镇，托我头一个来道声辛苦。

## reflection
- speaker: 王婶
- portrait: town_aunt
- expression: warm

（王婶望了眼擦得锃亮的柜台和后面静静立着的陈列架，眼角满是笑意。）这二十天，老街的灯一晚没灭，来往的街坊谁不是带着笑脸出门的？你爸今晚回来瞧见，比吃多少服药都舒坦。

### Choices
- [“这间小铺守着整条街的冷暖，以后也由我接着守下去。”] -> end_inherit
- [“等今晚算完最后一笔账，我留着柜台灯等爸回家吃顿热饭。”] -> end_lamp

## end_inherit
- speaker: 阿林
- portrait: town_aunt
- expression: warm

（王婶笑着点了点头。站在父亲守过二十年的木柜台后，你顺手拨正算盘珠，把账本摊在暖灯底下。每件经手的旧物后面，都连着街坊家的日子。）

## end_lamp
- speaker: 阿林
- portrait: town_aunt
- expression: warm

（王婶满脸欣慰地出门去忙活晚市了。暮色将近，老街飘起饭菜香，你把柜台灯拨得更亮了些，迎接着第二十日余下的街坊。）
