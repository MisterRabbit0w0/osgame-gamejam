---
id: sq5_chen_coastal
entry: start
---

## start
- speaker: 老陈
- portrait: reader_chen
- expression: excited
- enter: AddFlagCounter sq5_chats 1, SetFlag sq5_chat_2 1, AdvanceQuest sq5 2
- next: yearning

阿林，你瞧车站墙上贴的招工简章了吗？今儿报纸也登了！南方沿海的电子厂包住楼房、晚上厂区亮着霓虹灯，据说走几步就能看见大海呢。

## yearning
- speaker: 老陈
- portrait: reader_chen
- expression: warm

（老陈把报纸折得四四方方，眼里闪着孩子般的好奇。）活了五十多岁，我连海盐以外的大海是什么样都没见过。要是我再年轻二十岁，准背个帆布包坐绿皮车南下闯一遭！

### Choices
- [“老陈叔，以后交通方便了，说不定真能亲眼去看看海。”] -> hope
  - do: RecordNeighborHelp 1
- [“年轻人都往外头跑，可老街上也得有人守着烟火气。”] -> stay
  - do: RecordNeighborHelp 1

## hope
- speaker: 老陈
- portrait: reader_chen
- expression: smile

借你吉言！真要是有那么一天，我从海边给你带一兜花花绿绿的大贝壳，摆你这柜台上准好看！

## stay
- speaker: 老陈
- portrait: reader_chen
- expression: warm

这话实在。飞出去的鸟总得有个能落脚的檐角，咱们青山镇有你家这间老铺子亮着灯，出门在外的孩子回来才找得着家门。
