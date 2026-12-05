---
id: sq2_du_day2
entry: entry_router
---

## entry_router
- branch: sq2_day2_intro_seen -> retry_order
- next: start

## start
- speaker: 男子
- portrait: t2
- expression: curious
- next: covering_shift

你居然还在这里。

## covering_shift
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: city_person

我上次说过，得替我爷爷看满十五天。

## city_person
- speaker: 男子
- portrait: t2
- expression: neutral
- next: good_relationship

像你这种在城里生活的人，不该巴不得早点回城里去吗？

## good_relationship
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: surname_li

我和我爷爷关系不错，答应了他这十五天就得守完，不能半途甩手。至于城里……以前在酒店前台天天应付来来去去的住客，歇一阵换换手也好，在哪儿都是讨生活。

## surname_li
- speaker: 男子
- portrait: t2
- expression: curious
- next: confirm_li

说到老爷子，你是不是也姓李？

## confirm_li
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: father_rumors

对，我叫李霏。

## father_rumors
- speaker: 男子
- portrait: t2
- expression: curious
- next: never_told

你听过镇上那些关于你爷爷的传闻吗？比方说他跟人打赌，大冬天在河里游了五个来回？

## never_told
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: bizarre_rumors

他倒从没跟我说过这些。

## bizarre_rumors
- speaker: 男子
- portrait: t2
- expression: neutral
- next: spread_stories

还有一些听着挺离奇的，不太像现实里能发生的事情。

## spread_stories
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: pause_before_order

说不定是他老人家自己传出去图个乐子……

## pause_before_order
- speaker: 男子
- portrait: t2
- expression: neutral
- next: order_baijiu

……

## order_baijiu
- speaker: 男子
- portrait: t2
- expression: neutral
- enter: SetFlag sq2_day2_intro_seen 1

来一瓶白酒吧。

### Choices
- [拿出一瓶白酒卖给客人] -> ask_name
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_2 1, RecordNeighborHelp 1
- [告诉客人白酒暂时还没补货] -> no_stock

## retry_order
- speaker: 男子
- portrait: t2
- expression: neutral

老板，今天店里有白酒了吗？来一瓶吧。

### Choices
- [拿出一瓶白酒卖给客人] -> ask_name
  - requireItem: baijiu
  - do: TakePlayerItem baijiu 1, AdjustCash +22, SetFlag sq2_stage_2 1, RecordNeighborHelp 1
- [告诉客人白酒暂时还没补货] -> no_stock

## no_stock
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，店里的白酒还没补上。

## no_stock_leave
- speaker: 男子
- portrait: t2
- expression: neutral

没关系，我过两天再来。

## ask_name
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: why_ask

那个……请问您怎么称呼？

## why_ask
- speaker: 男子
- portrait: t2
- expression: curious
- next: for_ledger

买瓶酒还要问名字？

## for_ledger
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: reveal_name

看您常来，知道个称呼好打招呼。回头我爷爷回来问起店里来了哪些熟客，我也好答得上来。

## reveal_name
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: like_drinking

杜子隐。

## like_drinking
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: no_other_pastime

好的，杜先生，我记下了。您平时很喜欢喝酒吗？

## no_other_pastime
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: after_busy_day

谈不上喜欢，只不过收工以后，实在没有别的消遣了。

## after_busy_day
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: just_that

忙活完一天回到屋里，想好好松口气的时候……

## just_that
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: two_days_one_bottle

能抓在手里的也就这杯酒了。怎么突然问这个？

## two_days_one_bottle
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: know_my_body

没什么，只是觉得两天喝完一瓶白酒，挺伤身子的。

## know_my_body
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: leaving

我自己的身子骨自己有数，用不着外人操心。

## leaving
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: welcome_again

如果没别的事，我就先走了。

## welcome_again
- speaker: 李霏
- portrait: t2
- expression: neutral

您慢走。
