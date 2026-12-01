---
id: sq4_yy_day3
entry: n59
---

## n59
- speaker: 秦相守
- portrait: t4
- expression: nervous
- enter: SetFlag sq4_stage_3 1, ClearFlag sq4_day3_traded
- next: n60

……

## n60
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n61

看来你有问题想问。

## n61
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n62

既然你是李爷爷的孙子，你知道他年轻时写过的小说是什么样的吗？

## n62
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n63

他居然还写过小说？！

## n63
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n64

他也只和我提过一次。那时我正跟他抱怨好些人不再买我的画了，他就邀请我为他年轻时写的小说配图。

## n64
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n65

当时我答应下来得空了一定拜读，结果到现在还没找到机会。

## n65
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n66

我知道他折腾过不少新鲜事，可真没想到他连小说都写过。

## n66
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n67

你和他性子好像不太一样。

## n67
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n68

来这里之前，我一直都在城里待着。我住的那片楼房，年头怕是还没他年纪大。

## n68
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n69

倒不是说这个。他好像更愿意跟人闲聊搭话。

## n69
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n70

在酒店大堂里，天天能看见失意的老板、拌嘴的情侣，还有整天脚不沾地、一刻不停忙活的服务员。

## n70
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n71

人人都有自己的事要赶，旁人往往是最靠不住的那一环。

## n71
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n72

在那样的地方待久了，难免会觉得唯一靠得住的东西只有钱。

## n72
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n73

我明白……这也不是什么奇怪的想法。

## n73
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n74

虽然听着不太像好话，不过你守这间小铺赚的钱，显然算不上多。

## n74
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n75

我知道。这也是我最开始对看店有点抗拒的原因。

## n75
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n76

那最开始和现在比，有什么不一样吗？

## n76
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n77

说不好。我还没有把这些事全都理顺的本事。

## n77
- speaker: 秦相守
- portrait: t4
- expression: neutral
- branch: item:wooden_toy>=1 -> n79
- next: n78_none

那至少你能先帮我理清这一件事：现在店里有木头玩具吗？

## n78_none
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n78_none_reply

今天货架上暂时还没收到木头玩具。

## n78_none_reply
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n92

这样啊，没关系，下回再来碰碰运气。对了，顺便问你个问题——

## n79
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n89

货架上刚好摆着一件木头玩具。

## n89
- speaker: 秦相守
- portrait: t4
- expression: smile

真的？那这件能转手卖给我吗？

### Choices
- [把这件木头玩具卖给秦相守] -> n90_sold
  - requireItem: wooden_toy
  - do: TakePlayerItem wooden_toy 1, AdjustCash +28, AddFlagCounter sq4_toy_sales 1, SetFlag sq4_day3_traded 1, RecordNeighborHelp 1
- [今天先留着木头玩具，暂不出售] -> n90_pass

## n90_sold
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n81

太好了！那我就心怀感激地收下啦！

## n81
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n82

说起来，你并没有看上去那么冷冰冰的嘛。

## n82
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n83

怎么突然这么说？

## n83
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n84

这件木头玩具，是你特意替我留着的吧？

## n84
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n85

你先前托我留意过……

## n85
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n86

嘴上应承是一回事，真放在心上替人留着又是另一回事。

## n86
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n87

或许吧，我也没想那么多。

## n87
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n88

我在想，要是我不画画了，兴许也能去当个侦探！

## n88
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n88_reply

那这个小镇怕是要平静得让你失望。

## n88_reply
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n100

帮人找猫和查清一桩案子，在我这儿可是同样有趣的！

## n90_pass
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n100

好吧，那就先寄存在你这儿，等你哪天愿意转手我再来拿！

## n92
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n93

城里有什么值得你怀恋的东西吗？

## n93
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n94

没有太多。城里看着什么都能做，可多数事其实跟你没多大关系。

## n94
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n95

那为什么不干脆留在镇上生活呢？这里挣得是少些，可花销也少。

## n95
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n96

说不上来……大概只是习惯了原先那套过法而已。

## n96
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n97

我在想，很多人总想去城里，好像城里能装下他们所有的盼头。

## n97
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n98

可城里很少有人愿意反过来看看这种小镇。哪怕这里也有那么多故事在发生，哪怕这里的日子同样值得人认真去过。

## n98
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n100

兴许只有大地方，才装得下那么多人的心气吧。

## n100
- speaker: 秦相守
- portrait: t4
- expression: smile
- branch: sq4_day3_traded -> n102_traded
- next: n104_not_traded

我要走啦，今天想试试糖醋排骨要是不放生抽全用老抽会是什么味儿。

## n102_traded
- speaker: 李霏
- portrait: t4
- expression: smile

下次再见，侦探小姐。

## n104_not_traded
- speaker: 李霏
- portrait: t4
- expression: neutral

下次再见。
