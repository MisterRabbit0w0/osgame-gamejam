---
id: sq5_chen_colortv
entry: start
---

## start
- speaker: 老陈
- portrait: reader_chen
- expression: excited
- enter: AddFlagCounter sq5_chats 1, SetFlag sq5_chat_4 1, AdvanceQuest sq5 4
- next: sigh

小老板，今日头条看见没？县百货大楼运来第一批二十一寸大彩电，橱窗外头围了三层人！我托张叔捎口信问了，说里头放的高楼大厦和足球赛，颜色鲜亮得像真的一样。

## sigh
- speaker: 老陈
- portrait: reader_chen
- expression: somber

（老陈摩挲着黑白油墨的报纸边角，轻叹了口气。）人家玻璃匣子里已经装进全世界的彩色风景了，咱们青山镇还是青石板、煤油灯、慢悠悠的日子。有时候真怕自己老在这儿，跟外头断了线。

### Choices
- [“外头再热闹，咱镇上街坊互通有无的烟火气也是别人羡慕不来的。”] -> comfort
  - do: RecordNeighborHelp 1
- [“等哪天镇上也有了彩电，头一台咱搬铺子门口，全街一起看！”] -> promise
  - do: RecordNeighborHelp 1

## comfort
- speaker: 老陈
- portrait: reader_chen
- expression: warm

听你这么一说，心里敞亮多了。彩电再鲜亮，屏幕里的人也不会替我倒热茶、问我添没添衣裳。

## promise
- speaker: 老陈
- portrait: reader_chen
- expression: smile

哈哈，一言为定！到时候我搬着小马扎坐第一排，顺手给大伙儿念晚报！
