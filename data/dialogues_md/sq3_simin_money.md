---
id: sq3_simin_money
entry: start
---

## start
- speaker: 小女孩
- portrait: t3
- expression: smile
- next: welcome

我来啦！

## welcome
- speaker: 李霏
- portrait: t3
- expression: smile
- next: found_it

你好，小妹妹。

## found_it
- speaker: 小女孩
- portrait: t3
- expression: neutral

你找到棒棒糖了吗？

### Choices
- [“找到了，今天刚进到。”] -> found
  - requireItem: lollipop
- [“抱歉，还是没找着。”] -> no_candy

## no_candy
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: leave

真对不住，我问过供货员了，还是没进到货。

## leave
- speaker: 小女孩
- portrait: t3
- expression: somber
- enter: SetFlag sq3_simin_ended 1

好吧……那我去别的地方看看吧。再见了，大哥哥。

## found
- speaker: 李霏
- portrait: t3
- expression: smile
- next: praise

喏，刚给你留着的。

## praise
- speaker: 小女孩
- portrait: t3
- expression: smile
- next: buy_one

好厉害！跟李爷爷一样厉害！

## buy_one
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: buy_all

你想买一根吗？

## buy_all
- speaker: 小女孩
- portrait: t3
- expression: serious
- next: all

我要把全部棒棒糖都买下来！

## all
- speaker: 李霏
- portrait: t3
- expression: surprised
- next: has_money

全部？

## has_money
- speaker: 小女孩
- portrait: t3
- expression: serious
- next: banknote

没错，我全部都要。我有钱！

## banknote
- speaker: 旁白
- portrait: t3
- expression: neutral
- next: silence

（女孩掏出一张皱巴巴的百元大钞。）

## silence
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: name

……

## name
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: introduce

对了，我好像还没问过你的名字？

## introduce
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: pause

我叫丰菜甲。

## pause
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: new_year

我平时不太爱管别人的闲事，不过……

## new_year
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: question

这么大一张票子，小孩子平时哪来得了——要么得等人发工钱，要么得等过年收压岁钱。

## question
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: silent

所以现在告诉我，这钱是从哪里来的？

## silent
- speaker: 丰菜甲
- portrait: t3
- expression: nervous
- next: confession

……

## confession
- speaker: 丰菜甲
- portrait: t3
- expression: somber
- next: protest

是我从妈妈的钱盒子里拿的……

## protest
- speaker: 丰菜甲
- portrait: t3
- expression: serious
- next: why

可是，可是这钱本来就该给我买棒棒糖的！

## why
- speaker: 李霏
- portrait: t3
- expression: serious
- next: score

为什么呢？

## score
- speaker: 丰菜甲
- portrait: t3
- expression: somber
- next: hurt

之前妈妈明明答应过，我考到90分就给我买棒棒糖。可上次我考了92分，她忙忘了，一直没给我买……

## hurt
- speaker: 李霏
- portrait: t3
- expression: somber
- next: mother

你看，你妈妈也许只是忙忘了给你买棒棒糖，可你因为这事难过，甚至想到悄悄拿妈妈的钱。

## mother
- speaker: 李霏
- portrait: t3
- expression: somber
- next: thinking

就算这糖本来是她答应给你的，可你就这么一声不响拿了家里的钱，你妈妈知道了会怎么想？

## thinking
- speaker: 丰菜甲
- portrait: t3
- expression: nervous
- next: reward

嗯……

## reward
- speaker: 李霏
- portrait: t3
- expression: surprised
- enter: TakePlayerItem lollipop 1
- next: thanks

所以今天这钱我不能收。不过我可以先送你一根棒棒糖，算替你妈妈补上那份奖励。

## thanks
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: put_it_back

谢谢你！

## put_it_back
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: goodbye

好了，快把钱放回盒子里吧。店里还给你留着棒棒糖呢，往后随时都能来买。

## goodbye
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- enter: SetFlag sq3_candy_gift 1

知道了……再见啦！
