---
id: sq2_li_deliver_radio
entry: start
---

## start
- speaker: 老李
- portrait: neighbor_li
- expression: tired

小老板，我下班特意绕过小酒馆直接奔你这儿来了。店里那台「修好的红灯收音机」有眉目了吗？

### Choices
- [按定价把「修好的红灯收音机」推过柜台] -> delivered
  - requireItem: working_radio
  - do: TakePlayerItem working_radio 1, AdjustCash +95, SetFlag sq2_got_radio 1, AdvanceQuest sq2 2, RecordNeighborHelp 2
- [还差零件或赵师傅的工期，修好了第一时间给你留着] -> wait

## delivered
- speaker: 老李
- portrait: neighbor_li
- expression: smile
- next: delivered_vow

（老李小心翼翼接过红灯收音机，轻轻一拨旋钮，清亮的播音员声音和轻柔的伴奏立刻在柜台间漾开，他粗糙的手指微微一颤。）真清楚啊……一点杂音都没有！

## delivered_vow
- speaker: 老李
- portrait: neighbor_li
- expression: warm

这是攒下的九十五块，一分不少。今晚回屋我就把床底那半瓶散白倒进下水道，泡壶浓茶，听段评书睡个踏实觉！小老板，多谢你替我操这份心。

## wait
- speaker: 老李
- portrait: neighbor_li
- expression: neutral

不着急不着急，好物件耐得住等。只要你店里收着坏收音机，配齐铜丝电容托赵师傅修两天就行，我隔两天再来看看。
