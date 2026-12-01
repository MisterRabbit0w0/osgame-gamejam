---
id: sq5_linan_day1
entry: start
---

## start
- speaker: 学生
- portrait: t5
- expression: nervous
- next: welcome

你好……我还以为这家店的老板是一位老爷爷。

## welcome
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: intro

欢迎光临。他是我爷爷李霖，出门给老朋友庆生了，这十五天由我代班。怎么称呼你？

## intro
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: ask_detail

我叫林望洋，是镇上高中的学生。你这里有什么来自城里的东西吗？

## ask_detail
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: anything_new

城里的东西？你可以具体说说看吗？

## anything_new
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: mouthwash

只要是我没见过的都行。我想见识一下城里面有什么好玩的。

## mouthwash
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: bordeaux

眼下我只有一瓶从城里带来的漱口水。

## bordeaux
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: promise_find

那个看起来像加了水的波尔多液，我想要更好玩的东西！

## promise_find
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: too_much_trouble

这样吧，我替你找找，过两天兴许能捎来一些。

## too_much_trouble
- speaker: 林望洋
- portrait: t5
- expression: surprised
- next: business_reason

真的吗？会不会太麻烦你了？

## business_reason
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: thanks

你不是唯一跟我提进货主意的人，而且做买卖嘛，有钱赚我也没有拒绝的理由。

## thanks
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: goodbye

谢谢你！那我明后天再来！

## goodbye
- speaker: 李霏
- portrait: t5
- expression: smile
- enter: SetFlag sq5_city_1 1, UnlockCommission comm_city_cube

再见。
