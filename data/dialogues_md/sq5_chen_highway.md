---
id: sq5_chen_highway
entry: start
---

## start
- speaker: 老陈
- portrait: reader_chen
- expression: warm
- enter: AddFlagCounter sq5_chats 1, SetFlag sq5_chat_5 1, AdvanceQuest sq5 5, SetSonPerspective 2, RecordNeighborHelp 1
- next: epiphany

阿林，今天报纸上说省道改建的二级柏油路快修到青山镇南口了。刚才我在巷口都听见压路机的动静了。

## epiphany
- speaker: 老陈
- portrait: reader_chen
- expression: smile

以前我总眼馋那些搭长途车出门的人，觉着自己困在山沟小镇里。可这段日子天天来你柜台读报聊天，我算是想通了。人没出远门，外头的新鲜事却正顺着柏油路往镇口走，你这间小铺照旧替大伙留着盏亮灯。

### Choices
- [“老陈叔，不管外头路修得多宽，您读报歇脚的茶座我都一直留着。”] -> end_peace
- [“谢谢您这些日子跟我聊天下事，我也更懂守住这间小铺的意义了。”] -> end_peace

## end_peace
- speaker: 老陈
- portrait: reader_chen
- expression: warm

（老陈把报纸仔细卷好插进衣兜，笑得眉眼舒展。）好孩子，等你爸从县城回来，我一定当面夸你把老街这家铺子守得稳稳当当。
