---
id: sq3_simin_shop
entry: start
---

## start
- speaker: 旁白
- portrait: npc_male_001
- expression: neutral
- next: supplier

（走进商店，你想起今天白天来的、想要棒棒糖的小妹妹。）

## supplier
- speaker: 供货员
- portrait: npc_male_001
- expression: curious
- next: hobby

棒棒糖？你为什么突然想要这个？

## hobby
- speaker: 李霏
- portrait: npc_male_001
- expression: smile
- enter: UnlockCommission comm_snack_order, SetFlag sq3_snacks_open 1

个人爱好。

### Choices
- [向供货员订两根棒棒糖]
  - do: StartCommission comm_snack_order
- [算了，这阵子不专门进棒棒糖了]
  - do: SetFlag sq3_snacks_declined 1
