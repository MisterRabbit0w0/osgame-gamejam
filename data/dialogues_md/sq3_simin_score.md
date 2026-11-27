---
id: sq3_simin_score
entry: start
---

## start
- speaker: 余思敏
- portrait: t3
- expression: smile
- next: stock

老板你看，我考了 90 分！妈妈这次给了我买棒棒糖的钱！

## stock
- speaker: 阿林
- portrait: t3
- expression: neutral

不错。让我看看店里有没有棒棒糖

### Choices
- [把一根棒棒糖卖给余思敏] -> sale
  - requireItem: lollipop
  - do: TakePlayerItem lollipop 1, AdjustCash +2
- [告诉余思敏店里的棒棒糖已经卖完了] -> sold_out

## sold_out
- speaker: 阿林
- portrait: t3
- expression: surprised
- next: quiet

不过，店里的棒棒糖卖完了。我下次再卖给你好吗？

## quiet
- speaker: 余思敏
- portrait: t3
- expression: somber
- next: disappointed

……

## disappointed
- speaker: 余思敏
- portrait: t3
- expression: somber
- next: leave

……好吧……

## leave
- speaker: 余思敏
- portrait: t3
- expression: somber
- enter: SetFlag sq3_simin_ended 1

那我先走了……

## sale
- speaker: 阿林
- portrait: t3
- expression: smile
- next: reading

这根棒棒糖给你。

## reading
- speaker: 余思敏
- portrait: t3
- expression: smile
- next: goodbye

我要把这根棒棒糖留到晚上看书的时候吃！

## goodbye
- speaker: 余思敏
- portrait: t3
- expression: smile
- enter: SetFlag sq3_candy_sale 1, AdvanceQuest sq3 3

再见啦！
