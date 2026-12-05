---
id: sq4_yy_day5
entry: n131
---

## n131
- speaker: 秦相守
- portrait: t4
- expression: smile
- enter: SetFlag sq4_stage_5 1
- next: n132

嗯哼哼~

## n132
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n133

看起来你今天心情不错

## n133
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n134

你问到点上了！虽然你不问我也打算说的

## n134
- speaker: 秦相守
- portrait: t4
- expression: smile
- branch: item:wooden_toy>=1 -> n135
- next: n135_none

昨天我把所有订单处理完了，今天我和我的一位从小玩到大的朋友在田里钓了一上午黄鳝！

## n135
- speaker: 秦相守
- portrait: t4
- expression: smile

现在如果你有木头玩具的话，我会更加开心的！

### Choices
- [拿出木头玩具卖给秦相守] -> n136_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [今天暂不出售木头玩具] -> n136_pass

## n135_none
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n135_none_reply

对了，今天店里有没有收到木头玩具呀？

## n135_none_reply
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n135_none_ack

今儿货架上还没碰到木头玩具。

## n135_none_ack
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n137

没关系，今天光钓黄鳝就已经够开心啦！

## n136_sold
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n137

太赞啦！这下我手头攒的木头玩具越来越像样了！

## n136_pass
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n137

没关系，今天光钓黄鳝就已经够开心啦！

## n137
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n138

告诉我，你上一次和朋友出去玩是什么时候了？

## n138
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n139

我不记得了。大部分时候我都一个人独来独往

## n139
- speaker: 秦相守
- portrait: t4
- expression: surprised
- next: n140

你不会期待和一帮朋友一起吗，他们能接上你说的笑话，把你心里想的事情准确无误地告诉你，让天真不再变成一种过错？

## n140
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n141

当你脑海中几乎没有这种体验时，很难说清你对它是什么感觉

## n141
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n142

要不这样，下次你休息时我们带上你去钓黄鳝

## n142
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n143

活的黄鳝是什么样的？

## n143
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n144

滑滑的，很难抓住，你要学会捏住它的头。更多的细节就留到下次揭晓吧！

## n144
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n145

我要走了，我要把上午钓到的鳝鱼料理一下然后狠狠吃一顿

## n145
- speaker: 李霏
- portrait: t4
- expression: neutral

一路平安
