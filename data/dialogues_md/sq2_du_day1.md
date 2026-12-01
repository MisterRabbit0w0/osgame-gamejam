---
id: sq2_du_day1
entry: start
---

## start
- speaker: 男子
- portrait: t2
- expression: neutral
- enter: SetFlag sq2_met 1

老板，一瓶白酒。

### Choices
- [拿出一瓶白酒卖给客人] -> staring
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_1 1, RecordNeighborHelp 1
- [如实告知店里暂时没有白酒] -> no_stock

## no_stock
- speaker: 李霏
- portrait: t2
- expression: nervous
- enter: SetFlag sq2_day1_revisit 1
- next: no_stock_leave

抱歉，店里今天暂时还没有白酒。

## no_stock_leave
- speaker: 男子
- portrait: t2
- expression: neutral

行，那我改天再来看看。

## staring
- speaker: 男子
- portrait: t2
- expression: curious
- branch: sq2_day1_revisit -> few_people_revisit
- next: few_people

你一直盯着我看，有事？

## few_people
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: what_happened

没什么，只是您是头几位跟我初次打照面，却没多问「原来的老店主哪儿去了」的人。

## few_people_revisit
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: what_happened

没什么，只是您前后进门这几回，倒从来没像街坊那样打听原来的老店主去哪儿了。

## what_happened
- speaker: 男子
- portrait: t2
- expression: curious
- next: father_travel

我只知道以前坐在这里的人不是个年轻人。怎么，人不在镇上了？

## father_travel
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: not_bad

以前看店的是我爷爷李霖。他出门给老朋友庆生去了，托我替他照看这十五天铺子。

## not_bad
- speaker: 男子
- portrait: t2
- expression: neutral
- next: silence

……是吗，行。

## silence
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: leaving

……

## leaving
- speaker: 男子
- portrait: t2
- expression: neutral
- next: welcome_again

没别的事，我先走了。

## welcome_again
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: inner_thought

您慢走，有需要再来。

## inner_thought
- portrait: t2
- expression: neutral

（他话没多说，转身推门出去了。以前在酒店前台见过不少拒人千里之外的客人，可在这个小镇上，这样的人倒真少见。）
