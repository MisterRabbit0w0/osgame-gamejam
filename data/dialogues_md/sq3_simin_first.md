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
- speaker: 阿林
- portrait: t3
- expression: neutral
- next: blue_bottle

他去县医院治老寒腿去了，这里暂时归我管。你想要买什么？

## blue_bottle
- speaker: 小女孩
- portrait: t3
- expression: surprised
- next: mouthwash

那瓶蓝色的东西是什么啊？

## mouthwash
- speaker: 阿林
- portrait: t3
- expression: surprised
- next: ask_candy

是漱口水，不是什么好喝的东西

## ask_candy
- speaker: 小女孩
- portrait: t3
- expression: smile

那我要买棒棒糖！

### Choices
- [告诉小女孩店里还没进棒棒糖] -> sold_out

## sold_out
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: disappointed

棒棒糖……现在店里没有棒棒糖

## disappointed
- speaker: 小女孩
- portrait: t3
- expression: somber
- next: grandpa

啊……好吧……

## grandpa
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: saved_for_kids

之前坐在这里的那个老爷爷会给你卖棒棒糖吗？

## saved_for_kids
- speaker: 小女孩
- portrait: t3
- expression: smile
- next: promise

会！他和我说会为小朋友专门存一些棒棒糖卖

## promise
- speaker: 阿林
- portrait: t3
- expression: neutral
- next: goodbye

那我去找找他从哪里弄到这些的，下次你来应该就能见到了

## goodbye
- speaker: 小女孩
- portrait: t3
- expression: smile
- enter: SetFlag sq3_simin_met 1, AdvanceQuest sq3 1

谢谢大哥哥！我之后会再来的。
