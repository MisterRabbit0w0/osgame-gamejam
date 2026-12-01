---
id: sq1_day4
entry: start
---

## start
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_4 1
- next: n02

李霏，我又来了。

## n02
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n03

纪爷爷好！

## n03
- speaker: 纪仪
- portrait: t1_older
- expression: smile

我又收了点菜，你看看能收下吗？

### Choices
- [按固定价收下纪爷爷带来的新鲜蔬菜] -> n03_accept
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n03_decline

## n03_accept
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- branch: sq2_stage_2 -> n04
- branch: sq2_stage_1 -> n04_unnamed
- next: n04_unmet

好嘞，这些菜嫩着呢，我给你放柜台边上。

## n03_decline
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- branch: sq2_stage_2 -> n04
- branch: sq2_stage_1 -> n04_unnamed
- next: n04_unmet

没事，手头紧就先顾着周转，我捎回去送邻舍。

## n04
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n05

纪爷爷，您认识杜子隐吗？

## n05
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n06

认识，这人本性不坏，就是闲下来光顾着喝酒。

## n06
- speaker: 李霏
- portrait: t1_older
- expression: serious
- next: n07

他这阵子来买了两回白酒，隔一天就买一瓶，瞧着不像只是图个消遣。

## n07
- speaker: 李霏
- portrait: t1_older
- expression: serious
- next: n08

我总觉得他心里头憋着什么事。

## n08
- speaker: 纪仪
- portrait: t1_older
- expression: somber
- next: n09

我和他也不太熟，贸然劝他反倒讨嫌。

## n09
- speaker: 纪仪
- portrait: t1_older
- expression: serious
- next: n10

你要是看他下回再闷头来买酒，平时多搭一两句话。人在心里发闷的时候，有人肯应一声，总强过一个人干熬。

## n10
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n11

嗯，我知道分寸。

## n11
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n12

我就喜欢你这稳重性子。

## n12
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n13

我先走了，园子里还有事等着我打理。

## n13
- speaker: 李霏
- portrait: t1_older
- expression: smile

纪爷爷您慢走。

## n04_unnamed
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n05_unnamed

纪爷爷，前几天有个面生、神情冷冰冰的中年人来买过一回白酒，话也不多，您知道是谁吗？

## n05_unnamed
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n06_unnamed

单凭这几句话，我也认不准是谁。镇上有几个独来独往、自己买酒喝的中年人，多半是心里憋着一股无处使劲的闷气，对生人总带着点刺。

## n06_unnamed
- speaker: 李霏
- portrait: t1_older
- expression: serious
- next: n08

难怪那时候多看他两眼，他倒像防备谁似的。

## n04_unmet
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n05_unmet

纪爷爷，以前在城里做酒店前台，住客办完手续就走，谁也不欠谁。这镇上倒不一样，隔两天您就拎着菜来转一圈。

## n05_unmet
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n06_unmet

小地方人少，抬头不见低头见嘛。久了你就知道，街坊们上门不光是为了买东西，也是来看看熟人还在不在。

## n06_unmet
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n12

……也许吧，我现在还不太习惯跟人套近乎。
