---
id: sq3_zhou_return
entry: start
---

## start
- speaker: 小周
- portrait: poor_zhou
- expression: grateful
- enter: SetFlag sq3_followup_done 1, AdvanceQuest sq3 2, SetSonPerspective 2
- branch: sq3_helped_cash -> repay
- next: repay_subtle

阿林老板！我从县城工地回来了，这回是堂堂正正走正门进来的！

## repay
- speaker: 小周
- portrait: poor_zhou
- expression: smile
- enter: AdjustCash +20, GivePlayerItem cloth_bundle 1

我在工地搬砖结了第一笔工钱，妹妹吃药退了烧，前天已经背书包上学去了！当初那十块钱我说过双倍还你，这是二十块钱，还有工地旁乡亲织的一捆结实粗布，请你一定收下。

### Choices
- [“工钱和粗布按理收下，以后常来做正经买卖。”] -> end_warm
- [“妹妹平安比什么都强，往后在工地千万注意安全。”] -> end_warm

## repay_subtle
- speaker: 小周
- portrait: poor_zhou
- expression: smile
- enter: GivePlayerItem cloth_bundle 1

我在工地搬砖结了第一笔工钱，妹妹吃药退了烧，前天已经背书包上学去了！上回多亏你没当街点破、留我一条活路。这是工地旁乡亲织的一捆结实粗布，不成敬意，请你一定收下。

### Choices
- [“粗布我收下了，以后常来做正经买卖。”] -> end_warm
- [“妹妹平安比什么都强，往后在工地千万注意安全。”] -> end_warm

## end_warm
- speaker: 小周
- portrait: poor_zhou
- expression: warm

嗯！老板，上次多亏你护住了我那点尊严。往后不管走到哪儿，我都记得青山镇老街这间亮灯的小铺。
