---
id: sq1_oldman_regular
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: warm
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_1 1, AdvanceQuest sq1 1

小老板，双数日我照例来转一圈。听王婶说你爸去县城治老寒腿了，换你站柜台倒也像模像样。（老人摸出磨得发亮的黄铜怀表对了对时辰，把一本包着牛皮纸的旧连环画放上柜台。）家里翻出本品相不错的旧小人书想换点零钱，顺道也想买盒甜嘴奶糖。

### Choices
- [按固定价收下老伯带来的旧连环画] -> bought
  - requireMinCash: 14
  - do: AdjustCash -14, GivePlayerItem comic_book 1, RecordNeighborHelp 1
- [卖给老伯一盒铁盒奶糖] -> sold
  - requireItem: milk_candy
  - do: TakePlayerItem milk_candy 1, AdjustCash +19, RecordNeighborHelp 1
- [先请老伯拉条凳子歇脚喝茶，下次再换] -> chat_only
  - do: RecordNeighborHelp 1

## bought
- speaker: 周老伯
- portrait: oldman
- expression: smile

好孩子，你爸从前收东西也是这么爽快。你柜台后那只青花小杯我可还认得，下个双数日我再来讨口热茶喝。

## sold
- speaker: 周老伯
- portrait: oldman
- expression: smile

哈哈，这铁盒奶糖最解馋，留着午后泡茶配着吃正好。过两天双数日我再来找你拉家常。

## chat_only
- speaker: 周老伯
- portrait: oldman
- expression: warm

不急不急，能在这柜台边坐着说两句话，比一个人在屋里对着墙强多了。后天我再来。
