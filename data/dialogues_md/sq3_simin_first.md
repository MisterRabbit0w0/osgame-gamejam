---
id: sq3_simin_first
entry: start
---

## start
- speaker: 小女孩
- portrait: t3
- expression: neutral
- next: welcome

你好！请问你知道之前那个老爷爷去哪里了吗？

## welcome
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: blue_bottle

他是我爷爷李霖，出门给老朋友庆生去了，这十五天店里暂时由我照看。你想买什么？

## blue_bottle
- speaker: 小女孩
- portrait: t3
- expression: surprised
- next: mouthwash

那瓶蓝色的东西是什么啊？

## mouthwash
- speaker: 李霏
- portrait: t3
- expression: surprised
- next: ask_candy

是漱口水，不是什么好喝的东西。

## ask_candy
- speaker: 小女孩
- portrait: t3
- expression: smile

那我要买棒棒糖！

### Choices
- [“真不巧，货架上还没进棒棒糖。”] -> sold_out

## sold_out
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: disappointed

店里这会儿确实还没进棒棒糖。

## disappointed
- speaker: 小女孩
- portrait: t3
- expression: somber
- next: grandpa

啊……好吧……

## grandpa
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: saved_for_kids

我爷爷以前也会给你卖棒棒糖吗？

## saved_for_kids
- speaker: 小女孩
- portrait: t3
- expression: smile
- next: promise

会！他和我说过，会专门给小朋友留几根棒棒糖。

## promise
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: goodbye

那我回头找找他是从哪儿进的货，下回你来没准就能见到了。

## goodbye
- speaker: 小女孩
- portrait: t3
- expression: smile
- enter: SetFlag sq3_simin_met 1

谢谢大哥哥！我之后会再来的。
