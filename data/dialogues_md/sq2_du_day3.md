---
id: sq2_du_day3
entry: entry_router
---

## entry_router
- branch: sq2_day3_intro_seen -> retry_order
- next: start

## start
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: curious_question

一瓶白酒。

## curious_question
- speaker: 李霏
- portrait: t2
- expression: curious
- next: go_ahead

杜先生，我有个问题比较好奇。

## go_ahead
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: ask_father_shop

你说。

## ask_father_shop
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: liked_other_shop

我爷爷在店里的时候，您也常来买酒吗？

## liked_other_shop
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: other_shop_closed

之前我没在这里买过酒，我喜欢去另一家。

## other_shop_closed
- speaker: 杜子隐
- portrait: t2
- expression: somber
- enter: SetFlag sq2_day3_intro_seen 1

不过另一家现在关门了，所以我只能到这里来买酒。

### Choices
- [拿出一瓶白酒卖给杜子隐] -> empty_feeling
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_3 1, RecordNeighborHelp 1
- [告知杜子隐白酒暂时缺货] -> no_stock

## retry_order
- speaker: 杜子隐
- portrait: t2
- expression: neutral

今天有白酒了吗？来一瓶吧。

### Choices
- [拿出一瓶白酒卖给杜子隐] -> retry_bridge
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_3 1, RecordNeighborHelp 1
- [告知杜子隐白酒暂时缺货] -> no_stock

## retry_bridge
- portrait: t2
- expression: somber
- next: empty_feeling

（接过酒瓶，他没有立刻离开，垂眼看着手里的瓶子，像是又想起上次提过的那家关门的老店。）

## no_stock
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，杜先生，店里的白酒还没补上。

## no_stock_leave
- speaker: 杜子隐
- portrait: t2
- expression: somber

……这样啊。那我过两天再来。

## empty_feeling
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: describe_more

你不觉得心里有种空落落的感觉吗？

## describe_more
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: fading_ties

这话怎么说？

## fading_ties
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: red_fruit_trees

之前的朋友关系会变淡，过去喜欢的店会关门。

## red_fruit_trees
- speaker: 杜子隐
- portrait: t2
- expression: warm
- next: yellow_spots

以前这里种过一片红果子树，那个果子是我吃过最好吃的。

## yellow_spots
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: hard_to_erase

但在一个春天，它们的叶子上都起了黄斑，到了立夏它们就全不见了。

## hard_to_erase
- speaker: 李霏
- portrait: t2
- expression: somber
- next: tried_anything

我懂你说的是什么感觉了。有些东西空了以后，确实很难补上。

## tried_anything
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: start_drinking

您尝试过做些别的事情，让自己不再去想这些吗？

## start_drinking
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: silence

试过了，没什么用。每到心里泛起这种念头的时候，最后还是会端起酒杯。

## silence
- speaker: 李霏
- portrait: t2
- expression: somber
- next: is_it_habit

……

## is_it_habit
- speaker: 李霏
- portrait: t2
- expression: somber
- next: what_else

到头来，还是靠喝酒撑着吧。

## what_else
- speaker: 杜子隐
- portrait: t2
- expression: somber

不这么做，我还能做什么呢？
