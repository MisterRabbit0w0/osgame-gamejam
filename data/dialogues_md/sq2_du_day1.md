---
id: sq2_du_day1
entry: start
---

## start
- speaker: 男子
- portrait: t2
- expression: neutral
- enter: SetFlag sq2_met 1

老板，一瓶白酒

### Choices
- [拿出一瓶白酒卖给客人] -> staring
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_1 1, RecordNeighborHelp 1
- [抱歉店里今天暂时没有白酒] -> no_stock

## no_stock
- speaker: 阿林
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，店里今天暂时还没有白酒

## no_stock_leave
- speaker: 男子
- portrait: t2
- expression: neutral

是吗。那我改天再来看看

## staring
- speaker: 男子
- portrait: t2
- expression: curious
- next: few_people

你一直在打量我，怎么了？

## few_people
- speaker: 阿林
- portrait: t2
- expression: neutral
- next: what_happened

你是少数几个和我第一次见面，却没有问“原来的老板到哪里去了”的人

## what_happened
- speaker: 男子
- portrait: t2
- expression: curious
- next: father_travel

我只知道之前坐在这里的人不是一个年轻人。发生了什么？

## father_travel
- speaker: 阿林
- portrait: t2
- expression: neutral
- next: not_bad

之前这里是我爸，他出去旅游了，把这里交给我管理

## not_bad
- speaker: 男子
- portrait: t2
- expression: neutral
- next: silence

是吗，不错。

## silence
- speaker: 阿林
- portrait: t2
- expression: neutral
- next: leaving

……

## leaving
- speaker: 男子
- portrait: t2
- expression: neutral
- next: welcome_again

没有其他事情了吗，那我走了

## welcome_again
- speaker: 阿林
- portrait: t2
- expression: neutral
- next: inner_thought

欢迎下次再来

## inner_thought
- speaker: 阿林
- portrait: t2
- expression: neutral

……（我看过很多这样的人，但在这个镇上这种人还真少见）
