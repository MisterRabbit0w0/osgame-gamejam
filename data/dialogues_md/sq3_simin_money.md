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
- speaker: 阿林
- portrait: t3
- expression: smile
- next: found_it

你好，小妹妹

## found_it
- speaker: 小女孩
- portrait: t3
- expression: neutral

你找到棒棒糖了吗？

### Choices
- [告诉小女孩已经找到棒棒糖] -> found
  - requireItem: lollipop
  - do: TakePlayerItem lollipop 1
- [告诉小女孩还没找到棒棒糖] -> no_candy

## no_candy
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: leave

对不起，我没有找到。

## leave
- speaker: 小女孩
- portrait: t3
- expression: somber
- enter: SetFlag sq3_simin_ended 1

好吧……那我去别的地方看看吧。再见了，大哥哥。

## found
- speaker: 阿林
- portrait: t3
- expression: smile
- next: praise

找到了

## praise
- speaker: 小女孩
- portrait: t3
- expression: smile
- next: buy_one

好厉害！和老爷爷一样厉害！

## buy_one
- speaker: 阿林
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
- speaker: 阿林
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

（女孩掏出一张皱巴巴的百元大钞）

## silence
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: name

……

## name
- speaker: 阿林
- portrait: t3
- expression: neutral
- next: introduce

对了，我好像还没问过你的名字？

## introduce
- speaker: 余思敏
- portrait: t3
- expression: smile
- next: pause

我叫余思敏

## pause
- speaker: 阿林
- portrait: t3
- expression: neutral
- next: new_year

我没想过我会说这种话，但是……

## new_year
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: question

想要得到这种钞票，你要么得找份工作，要么得等到新年

## question
- speaker: 阿林
- portrait: t3
- expression: nervous
- next: silent

所以现在告诉我，这钱是从哪里来的？

## silent
- speaker: 余思敏
- portrait: t3
- expression: nervous
- next: confession

……

## confession
- speaker: 余思敏
- portrait: t3
- expression: somber
- next: protest

是我从妈妈的钱盒子里拿的……

## protest
- speaker: 余思敏
- portrait: t3
- expression: serious
- next: why

可是，可是这钱本来就该给我买棒棒糖的！

## why
- speaker: 阿林
- portrait: t3
- expression: serious
- next: score

为什么呢？

## score
- speaker: 余思敏
- portrait: t3
- expression: somber
- next: hurt

之前妈妈说，我考到90分就给我买棒棒糖。但是上次考试我考了92分，妈妈也没有给我买……

## hurt
- speaker: 阿林
- portrait: t3
- expression: somber
- next: mother

你看，你妈妈也许只是忘了给你买棒棒糖，但你因为这件事很难过，甚至想到要悄悄拿妈妈的钱

## mother
- speaker: 阿林
- portrait: t3
- expression: somber
- next: thinking

那么即使你只是想拿钱买本来就属于你的棒棒糖，但你妈妈会怎么想？

## thinking
- speaker: 余思敏
- portrait: t3
- expression: nervous
- next: reward

嗯……

## reward
- speaker: 阿林
- portrait: t3
- expression: surprised
- next: thanks

所以说，今天我不会让你用这个钱买棒棒糖。但我可以送你一根，给你你妈妈忘记给的奖励。

## thanks
- speaker: 余思敏
- portrait: t3
- expression: smile
- next: put_it_back

谢谢你！

## put_it_back
- speaker: 阿林
- portrait: t3
- expression: neutral
- next: goodbye

好了，把这笔钱放回去吧。这里还有很多棒棒糖，不着急来买。

## goodbye
- speaker: 余思敏
- portrait: t3
- expression: smile
- enter: SetFlag sq3_candy_gift 1, AdvanceQuest sq3 2

知道了……再见啦！
