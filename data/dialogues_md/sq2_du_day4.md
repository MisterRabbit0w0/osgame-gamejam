---
id: sq2_du_day4
entry: entry_router
---

## entry_router
- branch: sq2_day4_intro_seen -> retry_order
- next: start

## start
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: rank_second

一瓶白酒。

## rank_second
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: who_is_first

杜先生，算上今天，您已经隔两天就来提一瓶白酒了。

## who_is_first
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: not_liquor

怎么，嫌我来得勤，还是店里酒不够卖了？

## not_liquor
- speaker: 李霏
- portrait: t2
- expression: warm
- next: not_tavern

不是嫌您来得勤，只是这里毕竟不是酒馆，老看着您一个人这么喝，总觉得不是滋味。

## not_tavern
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- enter: SetFlag sq2_day4_intro_seen 1

我当然知道这里不是酒馆。可除了往这儿跑一趟，我实在不知道下班后还能干点什么。

### Choices
- [拿出一瓶白酒卖给杜子隐] -> sneak_book
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_4 1, RecordNeighborHelp 1
- [告知杜子隐白酒还没补货] -> no_stock

## retry_order
- speaker: 杜子隐
- portrait: t2
- expression: neutral

今天店里有白酒了吗？还是老样子，一瓶白酒。

### Choices
- [拿出一瓶白酒卖给杜子隐] -> sneak_book
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_4 1, RecordNeighborHelp 1
- [告知杜子隐白酒还没补货] -> no_stock

## sneak_book
- portrait: t2
- expression: neutral
- next: bag_book

（接过酒钱、把白酒装进纸袋时，你犹豫了一瞬，顺手把柜台底下那本自己从城里带来的旧小说也塞了进去。）

## no_stock
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，杜先生，店里的白酒今天还没补上。

## no_stock_leave
- speaker: 杜子隐
- portrait: t2
- expression: neutral

好吧，那我过两天再过来。

## bag_book
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: city_book

你往袋子里还塞了什么？……书？

## city_book
- speaker: 李霏
- portrait: t2
- expression: warm
- next: dont_count_on_it

我从城里带过来的旧小说，自己翻过几遍了。您晚上要是闷得慌，顺手翻两页解解闷——要是合胃口，回头我再托人多捎两本留着。

## dont_count_on_it
- speaker: 杜子隐
- portrait: t2
- expression: ashamed
- enter: UnlockCommission comm_book_bundle

……别指望靠这个就能顶什么用。
