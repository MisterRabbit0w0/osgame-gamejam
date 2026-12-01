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

嗯哼哼，今天天气真好！

## n132
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n133

看起来你今天心情不错。

## n133
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n134

你问到点上了！虽然你不问我也打算说的。

## n134
- speaker: 秦相守
- portrait: t4
- expression: smile
- branch: item:wooden_toy>=1 -> n135
- next: n135_none

昨天我把手上积压的画全收尾交差了，今天跟从小玩到大的发小在田埂边钓了一上午黄鳝！

## n135
- speaker: 秦相守
- portrait: t4
- expression: smile

现在要是店里还有木头玩具，我可就更开心了！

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

告诉我，你上回跟朋友出门去玩是什么时候的事了？

## n138
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n139

记不太清了。大多数时候我都是一个人独来独往。

## n139
- speaker: 秦相守
- portrait: t4
- expression: surprised
- next: n140

你就没盼过身边有几个说得上话的朋友吗？能接住你顺口抛出的玩笑，能一口道破你藏在心底的想法，让犯傻也变得不那么难堪。

## n140
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n141

脑子里几乎没怎么体验过的事，实在说不清对它是什么感受。

## n141
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n142

要不这样，下回你得闲了，我们叫上你一块儿去田里钓黄鳝！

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

滑溜溜的，可不好攥住，得学会稳稳捏住它的脑门后面。剩下的门道，就留到下回真去了再揭晓吧！

## n144
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n145

我得先回去了，趁着新鲜把上午钓到的黄鳝收拾出来下锅，美美吃上一顿！

## n145
- speaker: 李霏
- portrait: t4
- expression: neutral

路上当心。
