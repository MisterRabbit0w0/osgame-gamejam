---
id: sq4_yy_day2
entry: n30
---

## n30
- speaker: 杨易
- portrait: t4
- expression: smile
- enter: SetFlag sq4_stage_2 1, AdvanceQuest sq4 2
- next: n31

我又来啦

## n31
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n32

欢迎光临

## n32
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n33

你要不改一改这个习惯？我们都认识了你还像个陌生人一样‘欢迎光临’

## n33
- speaker: 阿林
- portrait: t4
- expression: serious
- next: n34

之前工作时习惯了，这么看来那份工作没留下什么美好的东西

## n34
- speaker: 杨易
- portrait: t4
- expression: neutral
- next: n35

我记得你是从城里来的。你之前是做什么工作的？

## n35
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n36

酒店前台。

## n36
- speaker: 杨易
- portrait: t4
- expression: surprised
- next: n37

这份工作感觉能认识到很多人！

## n37
- speaker: 阿林
- portrait: t4
- expression: serious
- next: n38

没有你想象的那么好。无论什么情况下，你都要面带微笑，对着一堆自己不认识的人展现最大的关心

## n38
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n39

啊，这个我懂，所以我是永远不会做这样的工作的

## n39
- speaker: 杨易
- portrait: t4
- expression: smile

我们换个话题吧：现在这里有木头玩具吗？

### Choices
- [拿出木头玩具卖给杨易] -> n40_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, RecordNeighborHelp 1
- [今天暂不出售木头玩具] -> n40_pass

## n40_sold
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n41

太棒了！这个木纹真好看，谢谢你帮我留着！

## n40_pass
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n41

好吧，那等你哪天方便出手再告诉我！

## n41
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n42

那你平常做什么？

## n42
- speaker: 杨易
- portrait: t4
- expression: neutral
- next: n43

我给人画画

## n43
- speaker: 阿林
- portrait: t4
- expression: surprised
- next: n44

画画？

## n44
- speaker: 杨易
- portrait: t4
- expression: neutral
- next: n45

怎么了？

## n45
- speaker: 阿林
- portrait: t4
- expression: surprised
- next: n46

这个小镇里有一个画家还真是让人意外

## n46
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n47

我喜欢这个小镇。每天画画，研究菜谱和木头玩具，然后在阳光下睡午觉。这简直是我小时候梦想的生活

## n47
- speaker: 阿林
- portrait: t4
- expression: serious
- next: n48

你有考虑过努力一点，赚大钱然后提早退休吗，就像城里的某些画家一样

## n48
- speaker: 杨易
- portrait: t4
- expression: nervous
- next: n49

提早退休之后呢？我的退休生活是什么样的？

## n49
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n50

你可以研究菜谱和木头玩具，然后在阳光下睡午觉……

## n50
- speaker: 阿林
- portrait: t4
- expression: surprised
- next: n51

哦

## n51
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n52

你似乎领悟了一些东西

## n52
- speaker: 阿林
- portrait: t4
- expression: neutral
- next: n53

你说服我了

## n53
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n54

不用谢。

## n54
- speaker: 杨易
- portrait: t4
- expression: smile
- next: n55

我得走了。我要看看怎么把鱼肉塞到辣椒里面

## n55
- speaker: 阿林
- portrait: t4
- expression: neutral

再见
