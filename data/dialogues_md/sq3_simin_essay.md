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

丰菜甲，好久不见。这回又考到90分了吗？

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

（丰菜甲递过来一个作文本。）

## contest
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: praise

我把你写到作文里了。老师说我写得特别好，很有真情实感，这篇作文还拿了奖，有机会去参加更大的作文比赛呢！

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

嘿嘿。而且啊，我妈妈看了这篇作文，知道了我之前偷偷拿她钱的事。她不但没骂我，还表扬我知错能改，特意给了我买棒棒糖的钱！你看！

## banknote
- speaker: 旁白
- portrait: t3
- expression: neutral
- next: buying

（丰菜甲笑嘻嘻地举起手里的纸钞晃了晃，接着又仔细折好塞回兜里。）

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

不是啦，拿给你看是想让你放心——这回真是妈妈亲手给我的！

## gift_thanks
- speaker: 丰菜甲
- portrait: t3
- expression: smile
- next: modest

我今天专门过来，是想把这篇作文送给你。谢谢你上次送我棒棒糖，还有你跟我讲的那些道理，要不是你，老师和妈妈也不会这么夸我。

## modest
- speaker: 李霏
- portrait: t3
- expression: nervous
- next: handover

我哪有那么厉害，只是顺手多进了几根棒棒糖而已。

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

下一次我还要写出更好的作文来！
