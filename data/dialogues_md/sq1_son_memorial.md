---
id: sq1_son_memorial
entry: start
---

## start
- speaker: 周大哥
- portrait: oldman_son
- expression: somber
- next: memory

小老板，今天是双数日，见我父亲没来，你心里大概也有点惦记吧。我特来跟你说一声……老爷子前夜在睡梦里安详地走了，走得没受罪。

## memory
- speaker: 周大哥
- portrait: oldman_son
- expression: grateful
- next: gift

走前那天下午，他精神还好，拉着我念叨了一下午你家小铺。他说隔一天能来这儿喝口烫好杯子的热茶、说几句闲话，比吃什么补药都踏实。他还夸你，说你嘴上惦记算账，心底却接过了你爸那份热乎劲。

## gift
- speaker: 周大哥
- portrait: oldman_son
- expression: warm
- enter: GiveMemorial memorial_pocket_watch, GiveMemorial memorial_teacup, SetFlag sq1_completed 1, AdvanceQuest sq1 2, SetSonPerspective 2

这是父亲临走前特意交代我送来的，一只随身戴了一辈子的黄铜怀表，还有常在你店里用的青花小杯。他说不想锁进冷柜子里，摆在你们柜台后头，就像他还隔日坐着陪街坊喝茶一样。

### Choices
- [郑重接过，仔细擦净后摆在柜台后的陈列架上] -> end

## end
- speaker: 阿林
- portrait: oldman_son
- expression: warm

（黄铜怀表的表盖在暖灯下泛着柔光，青花小杯静静立在茶壶旁。以后再有熟客进门讨水喝，一眼就能瞧见老伯留下的这两件旧物。）
