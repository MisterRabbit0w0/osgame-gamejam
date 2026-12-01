---
id: sq5_linan_day3
entry: start
---

## start
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: solved_cube

老板好！

## solved_cube
- speaker: 李霏
- portrait: t5
- expression: surprised
- next: like_toy

看你手里，你已经把魔方拼好了？

## like_toy
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: ask_book

对！我喜欢这个玩具！

## ask_book
- speaker: 林望洋
- portrait: t5
- expression: neutral
- next: why_book

老板，你这里有城里的书吗？

## why_book
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: not_only_cube

为什么突然想看书了？

## not_only_cube
- speaker: 林望洋
- portrait: t5
- expression: serious
- next: know_city_life

魔方确实很好玩，但城里人也不是一直在玩魔方吧？

## know_city_life
- speaker: 林望洋
- portrait: t5
- expression: smile
- next: wait_days

我想多了解一下城里的生活！

## wait_days
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: promise_wait

懂了，但我现在这里没有。你能等几天吗？

## promise_wait
- speaker: 林望洋
- portrait: t5
- expression: smile
- enter: SetFlag sq5_city_2_done 1, SetFlag sq5_city_3 1, UnlockCommission comm_city_book

好！麻烦你了！
