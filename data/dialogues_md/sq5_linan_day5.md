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

你看得挺快啊。

## how_to_go
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: many_ways

老板，你知道我能怎么到城里去吗？

## many_ways
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: can_i_do_it

有很多法子。你可以考去城里的大学，也可以先去城里找份活干。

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

我看完书去问我爸妈，我们家都没人在城里生活过。我不知道我能不能做第一个。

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

你来买魔方的那天，我打烊收拾时在柜台底下发现了一张纸。

## manual_sheet
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: solved_already

是魔方的教程纸。不知道什么时候从盒子里掉了出来。

## solved_already
- speaker: 李霏
- portrait: t5
- expression: surprised
- next: believe_in_you

可我还没来得及跟你说，你就捧着一只拼好的魔方找过来了。

## believe_in_you
- speaker: 李霏
- portrait: t5
- expression: smile
- next: go_to_college

你脑子很灵光。我相信你一定能走出镇子去，亲眼见见你想看的世界，过你自己想过的日子。

## go_to_college
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: share_gifts

那我要考去城里读大学，将来带好多新鲜东西回来！

## share_gifts
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: wait_here

让镇上其他人也能见识见识城里的东西，不光是魔方和百科全书！

## wait_here
- speaker: 李霏
- portrait: t5
- expression: smile
- enter: SetFlag sq5_city_4_done 1, SetFlag sq5_completed 1, RecordNeighborHelp 1

行啊，那你可得加油，到时候别忘了把在外头见识到的好东西，带回镇上讲给大家听。
