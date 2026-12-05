<!-- 原稿称“纪叔”，按当前人物辈分沿用“纪爷爷”。 -->
---
id: sq1_day5
entry: start
---

## start
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- enter: AddFlagCounter sq1_ji_visits 1, SetFlag sq1_stage_5 1, SetSonPerspective 1
- next: n02

看到你和镇上的人越来越熟，真让人开心

## n02
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n03

纪爷爷好！今天也是来送菜的吗

## n03
- speaker: 纪仪
- portrait: t1_older
- expression: smile

猜对喽，刚刚从田里拿的，你看看要不要？

### Choices
- [按固定价收下纪爷爷带来的新鲜蔬菜] -> n03_accept
  - requireMinCash: 8
  - do: AdjustCash -8, GivePlayerItem vegetables 1, AddFlagCounter sq1_veg_bought 1, RecordNeighborHelp 1
- [手头周转不便，今天先不收菜了] -> n03_decline

## n03_accept
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n04

这把菜水灵，留着晚点街坊顺手就能带走。

## n03_decline
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- next: n04

没事，手头紧就先顾着周转，这菜我拎去送邻舍。

## n04
- speaker: 李霏
- portrait: t1_older
- expression: neutral
- next: n05

纪爷爷，你去过别的地方吗？

## n05
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n06

去过，年轻时走南闯北的，到了不少地方

## n06
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n07

到头来，还是这个小镇最适合我

## n07
- speaker: 李霏
- portrait: t1_older
- expression: smile
- next: n08

这是个很让人舒服的小镇

## n08
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n09

听到从外边来的年轻人也这么说，我就知道自己没选错

## n09
- speaker: 纪仪
- portrait: t1_older
- expression: neutral
- branch: sq1_veg_bought >= 1 -> n10
- next: n10_no_veg

我要回去种菜了，剩下的等闲一点时再聊吧

## n10
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n11

下次来我送你些纪念品，是我年轻时到各种地方去拿到的，摆在店里也作个装饰

## n10_no_veg
- speaker: 纪仪
- portrait: t1_older
- expression: smile
- next: n11

这几回菜虽没收成，但你乐意和我聊两句，我心里也高兴。下次来我送你些纪念品，是我年轻时到各种地方去拿到的，摆在店里也作个装饰

## n11
- speaker: 李霏
- portrait: t1_older
- expression: smile

请慢走，欢迎下次再来！
