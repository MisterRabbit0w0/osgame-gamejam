---
id: sq4_yy_day2
entry: n30
---

## n30
- speaker: 秦相守
- portrait: t4
- expression: smile
- enter: SetFlag sq4_stage_2 1
- next: n31

我又来啦。

## n31
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n32

欢迎光临。

## n32
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n33

你要不改一改这个习惯？我们都认识了你还像对陌生人一样说「欢迎光临」。

## n33
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n34

之前干活时养成的习惯。这么看来那份差事没留下什么让人留恋的东西。

## n34
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n35

听王婶她们提过，你是从城里回来替李爷爷看店的。你原先在城里是做什么的？

## n35
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n36

酒店前台。

## n36
- speaker: 秦相守
- portrait: t4
- expression: surprised
- next: n37

这份工作听着能认识好多人！

## n37
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n38

没有你想的那么好。无论什么情况下，你都得挂着笑脸，对着一堆压根不认识的人摆出最热络的关心。

## n38
- speaker: 秦相守
- portrait: t4
- expression: nervous
- branch: item:wooden_toy>=1 -> n39
- next: n39_none

啊，这个我懂，所以我是绝对干不来这种差事的。

## n39
- speaker: 秦相守
- portrait: t4
- expression: smile

换个话题吧：现在店里有木头玩具吗？

### Choices
- [拿出木头玩具卖给秦相守] -> n40_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [今天暂不出售木头玩具] -> n40_pass

## n39_none
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n39_none_reply

换个话题吧：今天店里有没有收到木头玩具？

## n39_none_reply
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n39_none_ack

这会儿货架上还没收到，等有消息了我替你留着。

## n39_none_ack
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n41

没事没事，我也就是顺口一问！

## n40_sold
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n41

太棒了！这个木纹真好看，谢谢你帮我留着！

## n40_pass
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n41

好吧，那等你哪天方便出手再告诉我！

## n41
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n42

那你平常做什么？

## n42
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n43

我给人画画。

## n43
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n44

画画？

## n44
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n45

怎么了？

## n45
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n46

这个小镇里住着一位画家，还挺让人意外的。

## n46
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n47

我就是特意搬来这镇上定居的。每天画画，琢磨菜谱和木头玩具，累了就在院子里晒着太阳打盹，这简直是我打小梦想过的日子。

## n47
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n48

你没想过再拼一拼，多挣些钱、往后不用再操劳吗，就像城里有些出名的画师那样？

## n48
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n49

攒够钱清闲下来之后呢？我往后想过的日子是什么样的？

## n49
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n50

你可以琢磨菜谱和木头玩具，在院子的太阳底下打盹……

## n50
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n51

哦。

## n51
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n52

你好像自己先想明白了一点。

## n52
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n53

算你说服我了。

## n53
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n54

不用谢。

## n54
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n55

我得回去啦，得瞧瞧怎么把鱼肉酿到青椒里头去。

## n55
- speaker: 李霏
- portrait: t4
- expression: neutral

再见。
