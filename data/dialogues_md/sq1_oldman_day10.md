---
id: sq1_oldman_day10
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: warm
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_5 1, RecordNeighborHelp 1
- next: quiet

重阳过了，秋风一阵比一阵凉。今儿我不想买东西，也没带旧货，就是想照旧坐在柜台边，用那只青花小杯喝口热茶。

## quiet
- speaker: 周老伯
- portrait: oldman
- expression: smile
- next: parting

（老人摩挲着黄铜怀表盖，望向门外青石板路。）人老了，最怕的不是腿脚慢，是走上街没人记得你爱喝浓茶还是淡茶。你爸守了二十年，如今你也把这壶茶续上了。

## parting
- speaker: 周老伯
- portrait: oldman
- expression: warm

天快霜降了，过两天要是冷得厉害，双数日我没准就起不来早、来不了啦。小老板，别惦记，把铺子好好照看下去。

### Choices
- [“周老伯，您的凳子和热茶我一直留着，天暖和随时过来。”] -> farewell_warm
- [“外头起风了，我送您拐过巷口再回来。”] -> farewell_walk

## farewell_warm
- speaker: 阿林
- portrait: oldman
- expression: warm

（周老伯笑着摆了摆手，慢慢走出门帘。秋阳把他的背影拉得很长，脚步比前些天轻了许多。）

## farewell_walk
- speaker: 阿林
- portrait: oldman
- expression: warm

（你扶着老伯走过青石板巷口。他在拐角回头冲你笑了笑，又习惯性地摸了摸兜里的黄铜怀表，才缓步回家。）
