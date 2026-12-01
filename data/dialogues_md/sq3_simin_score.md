---
id: sq3_simin_score
entry: start
---

## start
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: stock

大哥哥你看，我又考了90分！妈妈这次给了我买棒棒糖的零花钱！

## stock
- speaker: 李霏
- portrait: t3
- expression: neutral

不错。让我看看店里还有没有棒棒糖。

### Choices
- [把柜台上留着的棒棒糖卖给丰菜甲] -> sale
  - requireItem: lollipop
  - do: TakePlayerItem lollipop 1, AdjustCash +2
- [“真不巧，店里的棒棒糖刚好断货了。”] -> sold_out

## sold_out
- speaker: 李霏
- portrait: t3
- expression: surprised
- next: quiet

真不巧，店里这会儿刚好断了货，上次留的糖没能留住。

## quiet
- speaker: 丰菜甲
- portrait: t3
- expression: somber
- next: disappointed

……

## disappointed
- speaker: 丰菜甲
- portrait: t3
- expression: somber
- next: leave

……好吧……

## leave
- speaker: 丰菜甲
- portrait: t3
- expression: somber
- enter: SetFlag sq3_simin_ended 1

没关系……那我再去别处看看吧，大哥哥再见。

## sale
- speaker: 李霏
- portrait: t3
- expression: smile
- next: reading

这根棒棒糖给你。

## reading
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: goodbye

我要把这根棒棒糖留到晚上看书的时候吃！

## goodbye
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- enter: SetFlag sq3_candy_sale 1

再见啦！
