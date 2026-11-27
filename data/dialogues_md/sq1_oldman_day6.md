---
id: sq1_oldman_day6
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: warm
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_3 1
- next: frog

哎哟，今早风口有点凉，我走了两歇才拐过巷口。腿脚不中用喽，还好你们铺子门前没有高门槛。

## frog
- speaker: 周老伯
- portrait: oldman
- expression: smile

今儿收拾五斗橱，翻出个漆色还亮堂的发条铁皮青蛙。小孙子在城里上学早不玩这个了，我拿来放你铺子里，听说镇上画画的杨易姑娘最爱收这些老玩意儿和木头玩具。

### Choices
- [按固定价收下发条铁皮青蛙] -> bought_frog
  - requireMinCash: 16
  - do: AdjustCash -16, GivePlayerItem tin_frog 1, RecordNeighborHelp 1
- [赶紧搬出靠背椅让老伯坐着暖暖手，东西不急着收] -> rest_chair
  - do: RecordNeighborHelp 1

## bought_frog
- speaker: 周老伯
- portrait: oldman
- expression: warm

老东西进了爱惜它的人手里，才算接着活下去。小老板，你爸明儿寄信来，替我问一声他腿好些没有。

## rest_chair
- speaker: 周老伯
- portrait: oldman
- expression: warm

坐这儿听着街上叫卖声、看着柜台里暖黄的灯光，身子骨都觉得暖和些。过两天我再慢慢挪过来。
