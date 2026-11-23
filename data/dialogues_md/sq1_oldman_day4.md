---
id: sq1_oldman_day4
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: warm
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_2 1
- next: story

小老板，第四天啦，瞧你把账本记得密密麻麻。我记得你六七岁那会儿，踮着脚扒柜台够铁盒奶糖，一转眼都替你爸掌柜了。

## story
- speaker: 周老伯
- portrait: oldman
- expression: neutral

我儿子在县城跑业务，十天半月才回一趟镇上。平时屋里静悄悄的，就盼着逢双数日慢慢溜达到老街，听听你们年轻人的动静。

### Choices
- [卖给老伯一盒铁盒奶糖] -> sold_candy
  - requireItem: milk_candy
  - do: TakePlayerItem milk_candy 1, AdjustCash +19, RecordNeighborHelp 1
- [按固定价收下老伯多余的印字搪瓷缸] -> bought_mug
  - requireMinCash: 12
  - do: AdjustCash -12, GivePlayerItem enamel_mug 1, RecordNeighborHelp 1
- [给老伯续上一杯热茶，陪他多聊几句老街旧事] -> tea_chat
  - do: RecordNeighborHelp 1

## sold_candy
- speaker: 周老伯
- portrait: oldman
- expression: smile

还是这个老牌子甜得正。你别嫌我絮叨，有空给你爸写封回信报个平安，老人家在外头治病最惦记家里。

## bought_mug
- speaker: 周老伯
- portrait: oldman
- expression: smile

这搪瓷缸是厂里发的新货，我用不着，放你铺子里给需要的街坊正好。下个双数日见！

## tea_chat
- speaker: 周老伯
- portrait: oldman
- expression: warm

（老人捧着青花小杯慢慢抿了一口，眼里笑意很暖。）茶水温得刚刚好。你呀，嘴上说着算账，心里其实跟老林一样宽厚。
