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

你居然还在这里

## covering_shift
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: city_person

我应该说过我是来代班的

## city_person
- speaker: 男子
- portrait: t2
- expression: neutral
- next: good_relationship

像你这种在城市里生活的人不应该想尽方法回到城里吗？

## good_relationship
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: surname_li

我和我爷爷的关系很好，而且城里的生活没有太多吸引我的地方

## surname_li
- speaker: 男子
- portrait: t2
- expression: curious
- next: confirm_li

说到你爷爷，你是不是姓李

## confirm_li
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: father_rumors

对

## father_rumors
- speaker: 男子
- portrait: t2
- expression: curious
- next: never_told

你知道这里有一些关于他的传闻吗？例如他有一次和别人打赌在河里游了五个来回？

## never_told
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: bizarre_rumors

他从没和我说过这些

## bizarre_rumors
- speaker: 男子
- portrait: t2
- expression: neutral
- next: spread_stories

还有一些我都觉得比较离奇的，不太像现实里能发生的事情

## spread_stories
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: pause_before_order

他或许自己散播了一些事迹，只是觉得这样很有意思……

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

来一瓶白酒吧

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

能告诉我你的名字吗

## why_ask
- speaker: 男子
- portrait: t2
- expression: curious
- next: for_ledger

为什么要问这个？

## for_ledger
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: reveal_name

没什么，作为回头客，让我知道你的名字会对记账有帮助

## reveal_name
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: like_drinking

杜子隐

## like_drinking
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: no_other_pastime

好的，杜先生，我记下了。你喜欢喝酒吗？

## no_other_pastime
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: after_busy_day

谈不上喜欢，只不过我没有其他消遣方式了

## after_busy_day
- speaker: 杜子隐
- portrait: t2
- expression: somber
- next: just_that

在我忙碌完一天之后，想要好好放松一下时

## just_that
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: two_days_one_bottle

我选择的方式是喝酒。仅此而已。为什么突然提起这个？

## two_days_one_bottle
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: know_my_body

没什么。我只是觉得不是所有人都能两天喝下一瓶白酒

## know_my_body
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: leaving

我知道自己的身体是什么样的。你不用担心

## leaving
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: welcome_again

如果没其他事，我就先走了

## welcome_again
- speaker: 李霏
- portrait: t2
- expression: neutral

欢迎下次再来
