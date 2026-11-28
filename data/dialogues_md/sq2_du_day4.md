---
id: sq2_du_day4
entry: start
---

## start
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- branch: sq2_day4_intro_seen -> retry_order
- next: rank_second

一瓶白酒

## rank_second
- speaker: 阿林
- portrait: t2
- expression: neutral
- next: who_is_first

你知道吗？在我这里的“求购相同物品次数排行榜”里，你能排名第二

## who_is_first
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: not_liquor

第一是谁？

## not_liquor
- speaker: 阿林
- portrait: t2
- expression: warm
- next: not_tavern

反正她买的不是酒

## not_tavern
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- enter: SetFlag sq2_day4_intro_seen 1

我当然知道，这里毕竟不是酒馆

### Choices
- [把白酒装袋卖给杜子隐，并顺手放进一本自己的书] -> bag_book
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_4 1, RecordNeighborHelp 1
- [抱歉店里的白酒今天还没补上] -> no_stock

## retry_order
- speaker: 杜子隐
- portrait: t2
- expression: neutral

今天店里有白酒了吗？还是老样子，一瓶白酒

### Choices
- [把白酒装袋卖给杜子隐，并顺手放进一本自己的书] -> bag_book
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_4 1, RecordNeighborHelp 1
- [抱歉店里的白酒今天还没补上] -> no_stock

## no_stock
- speaker: 阿林
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，杜先生，店里的白酒今天还没补上

## no_stock_leave
- speaker: 杜子隐
- portrait: t2
- expression: neutral

好吧，那我过两天再过来

## bag_book
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: city_book

你还往袋子里放了什么？书？

## city_book
- speaker: 阿林
- portrait: t2
- expression: warm
- next: dont_count_on_it

我从城市里带过来的，看了几遍了。你要是喝酒时无聊可以看看

## dont_count_on_it
- speaker: 杜子隐
- portrait: t2
- expression: ashamed
- enter: UnlockCommission comm_book_bundle

……别指望这个
