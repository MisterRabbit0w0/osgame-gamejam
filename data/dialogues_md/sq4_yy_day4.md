---
id: sq4_yy_day4
entry: n108
---

## n108
- speaker: 杨易
- portrait: t4
- expression: nervous
- enter: SetFlag sq4_stage_4 1, AdvanceQuest sq4 4
- next: n109

今天你看起来比上次累一些？

## n109
- speaker: 阿林
- portrait: t4
- expression: nervous
- next: n110

上一位和我说话的顾客有点……悲伤

## n110
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n111

还好你一直心情不错

## n111
- speaker: 杨易
- portrait: t4
- expression: neutral
- next: n112

没有这回事。只不过我心情差的时候根本不会到街上来

## n112
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n113

至少从我的视角看，你已经比绝大多数人要开心了

## n113
- speaker: 杨易
- portrait: t4
- expression: surprised
- next: n114

你是怎么看出来的？

## n114
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n115

很多人不知道自己喜欢什么，不知道什么能让自己开心，但是你知道。而且这件事情成为了你的工作

## n115
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n116

我只是幸运而已。想一想一个认为刻活字印刷版很好玩的人

## n116
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n117

时代不会管这个东西是不是你喜欢的

## n117
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n118

或许将来也有一个东西把我的工作变成毫无价值的，只是现在我还能过我喜欢的生活而已

## n118
- speaker: 阿林
- portrait: t4
- expression: surprised
- next: n119

这是我们认识之后你说过最严肃的话了，其他时候你简直像一个抛去讨人厌的那部分的小孩子

## n119
- speaker: 杨易
- portrait: t4
- expression: smile

我就当作夸奖收下这句话了。还有，我需要更多的木头玩具！

### Choices
- [拿出木头玩具卖给杨易] -> n119_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [今天暂不出售木头玩具] -> n119_pass

## n119_sold
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n120

太好了，又多了一件好参考！收好钱哦！

## n119_pass
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n120

没关系，反正我过两天还会再过来转转的！

## n120
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n121

你为什么喜欢收集木头玩具呢？

## n121
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n122

因为我想做一套玩具

## n122
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n123

我喜欢画画，但我发现很多人买到我的画之后，只是把它挂在家里的某个地方，让它逐渐成为环境的一部分

## n123
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n124

但我想要的不是这样子的。我想要人们去体会画中事物的情感。无论这种情感是开心、喜悦还是难过、痛苦

## n124
- speaker: 杨易
- portrait: t4
- expression: serious
- next: n125

因为所有情感都值得记录与守望

## n125
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n126

但有一样东西，是人们买回家之后依然会拿起来把玩的。是只要看到了就会有想要上手探索一番的动力的

## n126
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n127

这种东西就是玩具。我明白了

## n127
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n128

我要走了。我还要去见一个客户。我已经做好了两个木头玩具了，等收尾打磨好就带过来给你看一下！

## n128
- speaker: 阿林
- portrait: t4
- expression: smile

再见。我会期待这件事的！
