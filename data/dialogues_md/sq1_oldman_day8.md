---
id: sq1_oldman_day8
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: tired
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_4 1, SetSonPerspective 1
- next: reflect

（周老伯今天脸色比前几天清瘦了些，扶着门框喘匀了气才笑起来。）小老板，双数日没迟到吧？我掏怀表对着点儿出来的。

## reflect
- speaker: 周老伯
- portrait: oldman
- expression: warm

我瞧你这几天眉眼松快多了。刚接手那两天，你见着街坊光顾着愁水电账；如今倒学会先递热茶再谈买卖了。老林要是看见，不知得多高兴。

### Choices
- [卖给老伯一罐营养麦乳精补补身子] -> sold_milk
  - requireItem: malted_milk
  - do: TakePlayerItem malted_milk 1, AdjustCash +38, RecordNeighborHelp 1
- [跟老伯讲起父亲信里的话，并扶他多坐一会儿] -> talk_father
  - do: RecordNeighborHelp 1

## sold_milk
- speaker: 周老伯
- portrait: oldman
- expression: smile

正巧夜里冲一杯暖胃。小老板，记着给自己也留口热饭，守店是长久事，别累坏身子。

## talk_father
- speaker: 周老伯
- portrait: oldman
- expression: warm

你爸信里还记着我那只青花小杯哪……二十年的老交情喽。阿林，能把一间小铺守成街坊心里惦记的地方，这本事可比赚大钱难得多。
