---
id: sq4_yy_day4
entry: n108
---

## n108
- speaker: 秦相守
- portrait: t4
- expression: nervous
- enter: SetFlag sq4_stage_4 1
- branch: sq2_stage_3 -> n109_du
- next: n109

今天你看起来比上回累一些？

## n109_du
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n110

前阵子有位常来买酒的街坊，说话间总像心里压着解不开的闷气，听久了让人心里跟着沉。

## n109
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n110

这几天店里人来人往的，偶尔遇上几个满怀心事、眉间一直拧着的客人，看久了心里也跟着沉。

## n110
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n111

还好你一直心情不错。

## n111
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n112

哪有的事。只不过我心情差的时候，根本不会上街来晃悠。

## n112
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n113

至少在我看来，你已经比绝大多数人要快活了。

## n113
- speaker: 秦相守
- portrait: t4
- expression: surprised
- next: n114

你是怎么看出来的？

## n114
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n115

很多人不知道自己喜欢什么、什么能让自个儿开心，但你知道，而且还把它做成了每天的正经营生。

## n115
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n116

我只是碰巧赶上了好时候而已。想想从前那些最喜欢刻活字印版的手艺人。

## n116
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n117

时代往前走的时候，可不会管这门手艺是不是你打心眼儿里喜欢的。

## n117
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n118

说不定往后哪天，也会冒出什么新玩意儿把我的画画变得不值一提，只不过眼下我还能过自个儿喜欢的日子罢了。

## n118
- speaker: 李霏
- portrait: t4
- expression: surprised
- branch: item:wooden_toy>=1 -> n119
- next: n119_none

这是我们认识以来你说过最沉得住气的话了，平日里你看着倒像个甩掉烦人劲儿的小孩。

## n119
- speaker: 秦相守
- portrait: t4
- expression: smile

我就当夸奖收下啦！还有，我正需要更多木头玩具作参考呢！

### Choices
- [拿出木头玩具卖给秦相守] -> n119_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [今天暂不出售木头玩具] -> n119_pass

## n119_none
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n119_none_reply

我就当夸奖收下啦！对了，今天店里还有新收到的木头玩具吗？

## n119_none_reply
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n119_none_ack

今天架上暂时空着，等收到了我再替你留心。

## n119_none_ack
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n120

没关系，反正过两天我还会过来转转的！

## n119_sold
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n120

太好了，又多了一件好参考！收好钱哦！

## n119_pass
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n120

没关系，反正我过两天还会再过来转转的！

## n120
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n121

你为什么这么执着于收集木头玩具呢？

## n121
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n122

因为我想照着这些玩具做参考，自己雕一件木头玩具。

## n122
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n123

我喜欢画画，可我发现好些人买了我的画回去，只是往墙上一挂，日久天长，画就变成了屋里头随处可见的一块摆设。

## n123
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n124

可我要的不是这样。我想让人真切去体会画里那份情感，不管是欢喜、畅快，还是难过、憋闷。

## n124
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n125

因为所有的情感都值得被记下来、守下去。

## n125
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n126

倒是另一样东西，大伙儿带回家以后还会常拿起来摩挲把玩。在很多人手里传着看，比挂在墙上的画更能让人摸到那份心意。

## n126
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n127

这种东西就是木头玩具。我明白了。

## n127
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n128

我得走啦，还得去见个订画的熟客。我手里那件木头玩具已经在收尾打磨了，等弄好了带过来给你瞧瞧！

## n128
- speaker: 李霏
- portrait: t4
- expression: smile

再见，那我等着看你的成品。
