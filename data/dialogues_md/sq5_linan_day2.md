---
id: sq5_linan_day2
entry: start
---

## start
- speaker: 林望洋
- portrait: t5
- expression: smile
- branch: item:rubiks_cube>=1 -> yes_cube
- next: no_busy

老板我来啦。你找到好玩的东西了吗？

## no_busy
- speaker: 李霏
- portrait: t5
- expression: nervous
- next: no_understand

抱歉，最近比较忙……

## no_understand
- speaker: 林望洋
- portrait: t5
- expression: neutral
- next: no_leave

啊，没事的。这个要求确实太为难人了。

## no_leave
- speaker: 林望洋
- portrait: t5
- expression: smile

那我先走了。

## yes_cube
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_how

这个叫魔方

## yes_how
- speaker: 林望洋
- portrait: t5
- expression: surprised
- next: yes_explain

魔方？它是怎么玩的？

## yes_explain
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_excited

你把它的颜色打乱，然后试着把它恢复到现在整齐的样子

## yes_excited
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: yes_ask_city

听起来好好玩！这就是城里的玩具吗？

## yes_ask_city
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_never_left

对。你之前去过城里吗？

## yes_never_left
- speaker: 林望洋
- portrait: t5
- expression: somber
- next: yes_price

没有。我之前从来没有出过这个镇

## yes_price
- speaker: 林望洋
- portrait: t5
- expression: nervous
- next: yes_discount

这个要多少钱？我身上没带太多。。。

## yes_discount
- speaker: 李霏
- portrait: t5
- expression: smile

便宜点卖给你。觉得好玩和我说一声，我再去进点来卖

### Choices
- [把魔方卖给林望洋] -> yes_tip
  - requireItem: rubiks_cube
  - do: TakePlayerItem rubiks_cube 1, AdjustCash +12, SetFlag sq5_city_1_done 1, SetFlag sq5_city_2 1, RecordNeighborHelp 1
- [今天先收起来，暂不出售] -> yes_decline

## yes_decline
- speaker: 林望洋
- portrait: t5
- expression: somber
- next: decline_understand

这样啊……是不是太稀罕不好转手？

## decline_understand
- speaker: 林望洋
- portrait: t5
- expression: somber
- next: decline_leave

啊，没事的。这个要求确实太为难人了。

## decline_leave
- speaker: 林望洋
- portrait: t5
- expression: somber
- enter: SetFlag sq5_ended 1

那我先走了。

## yes_tip
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_thanks

哦对了，提醒你一句，别拧魔方的八个角，否则你会很难把它拼起来

## yes_thanks
- speaker: 林望洋
- portrait: t5
- expression: smile

我会记住的。谢谢老板！
