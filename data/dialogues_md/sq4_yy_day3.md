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

看来你有问题想问

## n61
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n62

既然你是店主的孙子，你知道他写过的小说是什么样的吗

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

他也只和我提过一次，当时我在向他抱怨有些人不再要我的画了，他邀请我为他年轻时的小说配图

## n64
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n65

当时我答应下来空闲时一定拜读一下，但到现在都没找到机会

## n65
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n66

我知道他干过很多事情，但没想到他连小说都写过

## n66
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n67

你和他似乎不太一样

## n67
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n68

在来这里之前，我的人生都是在城里度过的。而我住的房子年龄很可能没有他大

## n68
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n69

不是这种问题。他似乎更加乐意与他人聊天一些

## n69
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n70

在酒店大堂里，你可以看见失意的老板，争吵的情侣，以及无时无刻都在跑步的保洁

## n70
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n71

每个人都有自己的事情要忙，而他人通常是一件不太稳定的工具

## n71
- speaker: 李霏
- portrait: t4
- expression: serious
- next: n72

在这种环境下呆久了，你很可能会认为稳定的东西只有钱

## n72
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n73

我知道了。。。这不是什么很奇怪的想法

## n73
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n74

虽然这可能算不上什么好消息，但你在这里赚的钱显然是不多的

## n74
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n75

我知道。这也是为什么我之前对这份工作有点抗拒的原因

## n75
- speaker: 秦相守
- portrait: t4
- expression: neutral
- next: n76

之前和现在有什么区别吗？

## n76
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n77

我不知道。我没有这种把所有事情理清的能力

## n77
- speaker: 秦相守
- portrait: t4
- expression: neutral
- branch: item:wooden_toy>=1 -> n79
- next: n78_none

那至少你能帮我理清这件事情：现在店里有木头玩具吗？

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

你并没有看上去那么冷冰冰

## n82
- speaker: 李霏
- portrait: t4
- expression: surprised
- next: n83

怎么说？

## n83
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n84

这些玩具是你刻意留下来的对吗

## n84
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n85

你之前说过。。。

## n85
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n86

我知道我说过。但说过和你记下来了是两码事

## n86
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n87

或许吧。我之前没考虑过这点

## n87
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n88

我在想如果我不是画家，我也可以去当个侦探

## n88
- speaker: 李霏
- portrait: t4
- expression: neutral
- next: n88_reply

那这个小镇可能会平静到让你失望

## n88_reply
- speaker: 秦相守
- portrait: t4
- expression: smile
- next: n88_understand

帮人找猫和查清一桩谋杀案是同样有趣的！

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

没有太多，你能做很多事情，但你又不会做其中的大多数

## n94
- speaker: 秦相守
- portrait: t4
- expression: nervous
- next: n95

所以为什么你不搬到这个小镇上生活呢？这里赚的是少些，但花的也少

## n95
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n96

我不知道。。。很大程度上我只是习惯了一种生活模式而已

## n96
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n97

我在想，很多人想到城里去，似乎城市能满足他们的所有愿望

## n97
- speaker: 秦相守
- portrait: t4
- expression: serious
- next: n98

但城市里很少有人会想到这个小镇上来。即使这个小镇也发生了很多的故事，即使这个小镇也值得人认真生活而不是得过且过

## n98
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n100

可能只有城市才能容纳这么多人的愿望吧

## n100
- speaker: 秦相守
- portrait: t4
- expression: smile
- branch: sq4_day3_traded -> n102_traded
- next: n104_not_traded

我要走了，今天我想看看糖醋排骨如果全用老抽会怎么样

## n102_traded
- speaker: 李霏
- portrait: t4
- expression: smile

下次再见，侦探小姐

## n104_not_traded
- speaker: 李霏
- portrait: t4
- expression: neutral

下次再见

## n88_understand
- speaker: 李霏
- portrait: t4
- expression: nervous
- next: n100

呃。。。也许只是我无法理解
