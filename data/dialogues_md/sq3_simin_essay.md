---
id: sq3_simin_essay
entry: start
---

## start
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: greeting

我又来了！

## greeting
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: news

小甲，好久不见。你又考到90分了吗？

## news
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: ask

哎呀，先不管那个。我有一个更大的好消息要告诉你。

## ask
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: look

更大的好消息？是什么？

## look
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: notebook

你看这个！

## notebook
- speaker: 旁白
- portrait: t3
- expression: neutral
- next: contest

（女孩递过来一个作文本）

## contest
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: praise

我把你写到作文里了。老师说我写的特别好，很有情感，还有机会去参加作文比赛！

## praise
- speaker: 李霏
- portrait: t3
- expression: smile
- next: mother

是吗，真厉害！

## mother
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: banknote

嘿嘿。而且啊，我妈妈看到了这篇作文，知道了我之前拿了她的钱。但她没有骂我，反而表扬了我的作文，还给了我钱让我来买棒棒糖。你看！

## banknote
- speaker: 旁白
- portrait: t3
- expression: neutral
- next: buying

（女孩又拿出了一张纸钞）

## buying
- speaker: 李霏
- portrait: t3
- expression: neutral
- next: gift

所以今天你是来买棒棒糖的吗？

## gift
- speaker: 丰菜甲
- portrait: t3
- expression: serious
- next: gift_thanks

不，我今天来不是为了棒棒糖，而是想把这篇作文送给你。

## gift_thanks
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: modest

谢谢你的棒棒糖，你对我说的话，还有，还有你做的一切！因为你，我才会被老师和妈妈表扬。

## modest
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: handover

我没做什么，只是进了一批棒棒糖而已

## handover
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- enter: GiveMemorial simin_essay
- next: home

给你！

## home
- speaker: 丰菜甲
- portrait: t3
- expression: neutral
- next: next_time

我该回去吃饭了，大哥哥再见！

## next_time
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- enter: SetFlag sq3_essay_received 1, RecordNeighborHelp 1

下一次我还会写出更好的作文的！
