---
id: sq5_chen_paper_chat
entry: start
---

## start
- speaker: 老陈
- portrait: reader_chen
- expression: excited
- enter: AddFlagCounter sq5_chats 1, SetFlag sq5_chat_1 1, AdvanceQuest sq5 1

小老板，今天的《青山镇报》你翻了没？省城南站扩建动工，连长途班车都早晚加开两班啦！听车站的人说，省城如今马路宽得能并排跑四辆大解放。

### Choices
- [顺着报纸聊外面的大城市，请老陈喝杯热茶] -> chat
  - do: RecordNeighborHelp 1
- [笑问老陈，镇上街坊最近最念叨添置点啥] -> market_tip

## chat
- speaker: 老陈
- portrait: reader_chen
- expression: warm

我这辈子大概走不出青山镇喽，守着两亩菜地和一份镇报。可读着报纸跟你这年轻人念叨两句，心里也像坐了一趟去省城的早班车，畅快！

## market_tip
- speaker: 老陈
- portrait: reader_chen
- expression: smile

天渐凉了，布鞋、暖水瓶和手电最俏；还有阿明，每天雷打不动来淘旧连环画、铁皮青蛙和旧邮票，你收上来可记得给他留着。
