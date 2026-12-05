---
id: sq5_linan_day5
entry: start
---

## start
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: read_fast

老板，那本书我看完了！

## read_fast
- speaker: 李霏
- portrait: t5
- expression: surprised
- next: how_to_go

你看的很快啊

## how_to_go
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: many_ways

老板，你知道我能怎么到城里吗？

## many_ways
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: can_i_do_it

有很多方法。你可以考上城里的大学，也可以去城里工作

## can_i_do_it
- speaker: 林望洋
- portrait: t5
- expression: nervous
- next: family_first

听起来好难！我真的能做到吗？

## family_first
- speaker: 林望洋
- portrait: t5
- expression: somber
- next: pause

我看完书去问我爸妈，我们家都没人在城里生活过。我不知道我能不能做第一个

## pause
- speaker: 李霏
- portrait: t5
- expression: somber
- next: found_something

……

## found_something
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: manual_sheet

你来买魔方的那天，我下班收拾时发现了一个东西

## manual_sheet
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: solved_already

是魔方的教程纸。不知道为什么它掉了出来

## solved_already
- speaker: 李霏
- portrait: t5
- expression: surprised
- next: believe_in_you

但还没来得及和你说，你就拿着一个还原的魔方过来了

## believe_in_you
- speaker: 李霏
- portrait: t5
- expression: smile
- next: go_to_college

你很聪明。我相信你一定能去到城市里，见你自己想看见的东西，过你自己想过的生活

## go_to_college
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: share_gifts

那我要去到城里读大学，带一堆东西回来

## share_gifts
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: wait_here

给每一个小朋友发魔方和百科全书！

## wait_here
- speaker: 李霏
- portrait: t5
- expression: smile
- enter: SetFlag sq5_city_4_done 1, SetFlag sq5_completed 1, RecordNeighborHelp 1

好，我会在这里等你的
