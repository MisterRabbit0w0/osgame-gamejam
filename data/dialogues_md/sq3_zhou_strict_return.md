---
id: sq3_zhou_strict_return
entry: start
---

## start
- speaker: 小周
- portrait: poor_zhou
- expression: nervous
- enter: SetFlag sq3_followup_done 1, AdvanceQuest sq3 2, SetSonPerspective 2
- branch: mail_read:mail_sq3_zhou_strict_day12 -> apology_after_mail
- next: apology

（小周在门口犹豫了片刻，还是挺直腰杆掀帘走了进来。他身上沾着工地灰尘，手里干干净净攥着几张皱巴巴的零钞。）老板，我……我是来正式道个歉的。

## apology_after_mail
- speaker: 小周
- portrait: poor_zhou
- expression: warm

前儿托人捎去的道歉信您大概瞧见了。那天你当场喝住我，我走在街上觉得无地自容，可冷静下来才知道你骂得对。真要迈出那一步，我往后就再也抬不起头了。我去了县城工地干重活，挣了干净钱给妹妹治好了病。

### Choices
- [“信我看了。知错肯改、靠力气吃饭最体面，铺子门随时向你敞开。”] -> reconcile
  - do: SetFlag sq3_reconciled 1, SetStoryVar sq3_strict_outcome reconciled, RecordNeighborHelp 1
- [“规矩立住了，腰杆才能挺直。以后堂堂正正来买东西吧。”] -> respectful
  - do: SetStoryVar sq3_strict_outcome respectful

## apology
- speaker: 小周
- portrait: poor_zhou
- expression: warm

那天你当场喝住我，我走在街上觉得无地自容，可冷静下来才知道你骂得对。真要迈出那一步，我往后就再也抬不起头了。我去了县城工地干重活，挣了干净钱给妹妹治好了病。

### Choices
- [“知错肯改、靠力气吃饭最体面，铺子门随时向你敞开。”] -> reconcile
  - do: SetFlag sq3_reconciled 1, SetStoryVar sq3_strict_outcome reconciled, RecordNeighborHelp 1
- [“规矩立住了，腰杆才能挺直。以后堂堂正正来买东西吧。”] -> respectful
  - do: SetStoryVar sq3_strict_outcome respectful

## reconcile
- speaker: 小周
- portrait: poor_zhou
- expression: smile

（小周长长松了口气，眼角终于露出一丝轻松的笑意。）谢谢老板不计前嫌！发了下月工钱，我再来给妹妹买盒正经付钱的铁盒奶糖。

## respectful
- speaker: 小周
- portrait: poor_zhou
- expression: neutral

（小周郑重地点了点头。）这句话我记一辈子。对不住打扰你做生意了，老板保重。
