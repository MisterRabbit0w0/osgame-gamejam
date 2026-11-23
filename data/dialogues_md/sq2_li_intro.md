---
id: sq2_li_intro
entry: start
---

## start
- speaker: 老李
- portrait: neighbor_li
- expression: tired
- enter: SetFlag sq2_met 1, AdvanceQuest sq2 1
- next: confess

唉……小老板，刚下晚班路过，浑身一股机油和酒气，进来坐会儿不碍你做生意吧？

## confess
- speaker: 老李
- portrait: neighbor_li
- expression: somber
- next: hint

厂里班组改制，三班倒熬得人发懵。媳妇又去外县照看老丈人，我一个人回屋听不见半点人声，不灌二两散白根本合不上眼……可第二天头疼得连车床刻度都看花，我也嫌自己没出息。

## hint
- speaker: 老李
- portrait: neighbor_li
- expression: hopeful

其实我真心想把这酒瘾戒了。听说省台夜里八点开了长篇评书和点歌台，要是床头能有台音质清亮的「修好的红灯收音机」听个响，屋里有了人气，兴许就不用靠喝酒熬夜了。

### Choices
- [“老李叔，我记在心上！收到坏收音机就托赵师傅给您修好。”] -> reply
  - do: RecordNeighborHelp 1
- [“酒伤身，您先少喝点。修出好收音机我一定给您留着。”] -> reply
  - do: RecordNeighborHelp 1

## reply
- speaker: 老李
- portrait: neighbor_li
- expression: warm

谢啦小老板，你别便宜我，我把酒钱省下来攒着，等你修好了我照店里固定价买！
