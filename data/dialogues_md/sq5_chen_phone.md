---
id: sq5_chen_phone
entry: start
---

## start
- speaker: 老陈
- portrait: reader_chen
- expression: excited
- enter: AddFlagCounter sq5_chats 1, SetFlag sq5_chat_3 1, AdvanceQuest sq5 3
- next: marvel

不得了咯小老板！你读今天镇报了吗？邮电所把老摇把电话换成了程控直拨，手指头按几个数，两秒钟就能跟千里外的广州、北京搭上话！

## marvel
- speaker: 老陈
- portrait: reader_chen
- expression: warm

早年寄封平信到省城得晃悠七八天，如今一根电话线能把千里外的咳嗽声都传得清清楚楚。你说这外头的世界，怎么一眨眼就缩到耳朵边上了？

### Choices
- [“以后外头再远，也不过一通电话的距离了。”] -> reply_phone
  - do: RecordNeighborHelp 1, SetSonPerspective 1
- [“电话快是快，可像我爸寄来的纸信，捧在手里倒更有分量。”] -> reply_letter
  - do: RecordNeighborHelp 1, SetSonPerspective 1

## reply_phone
- speaker: 老陈
- portrait: reader_chen
- expression: smile

是啊，世界越变越小，可人心能贴得越近才好。回头省报要是登了新奇事，我第一时间拿来念给你听！

## reply_letter
- speaker: 老陈
- portrait: reader_chen
- expression: warm

哈哈，没想到你这年轻人反倒念旧。可不是嘛，字落在纸上，话留在心里，就跟你家柜台上的老交情一样耐放。
