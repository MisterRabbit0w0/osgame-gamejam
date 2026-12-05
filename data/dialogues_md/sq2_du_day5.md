---
id: sq2_du_day5
entry: entry_router
---

## entry_router
- branch: sq2_day5_intro_seen -> retry_order
- next: start

## start
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: confirm_identity

我要两本书

## confirm_identity
- speaker: 李霏
- portrait: t2
- expression: curious
- next: appearance_changed

我确认一下，你是杜子隐先生吗？

## appearance_changed
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: just_surprised

我的长相发生了什么很大的变化吗？

## just_surprised
- speaker: 李霏
- portrait: t2
- expression: warm
- enter: SetFlag sq2_day5_intro_seen 1

别在意，只是很惊奇

### Choices
- [拿出两本小说书卖给杜子隐] -> recent_life
  - requireItem: novel_book
  - do: TakePlayerItem novel_book 2, AdjustCash +44, SetFlag sq2_completed 1, RecordNeighborHelp 2
- [告知两本小说书还没凑齐] -> no_stock

## retry_order
- speaker: 杜子隐
- portrait: t2
- expression: neutral

上次说的那两本书，今天凑齐了吗？

### Choices
- [拿出两本小说书卖给杜子隐] -> recent_life
  - requireItem: novel_book
  - do: TakePlayerItem novel_book 2, AdjustCash +44, SetFlag sq2_completed 1, RecordNeighborHelp 2
- [告知两本小说书还没凑齐] -> no_stock

## no_stock
- speaker: 李霏
- portrait: t2
- expression: nervous
- next: no_stock_leave

抱歉，杜先生，店里的书还没凑齐两本，请再稍等两天。

## no_stock_leave
- speaker: 杜子隐
- portrait: t2
- expression: neutral

不急，等书到了我再来拿。

## recent_life
- speaker: 杜子隐
- portrait: t2
- expression: ashamed
- next: first_day_half

如果你真的想知道我的近况的话

## first_day_half
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: less_and_less

第一天我只是喝酒时把书拿起来随手看看，但结束时我发现自己喝的酒只有平时的一半

## less_and_less
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: switched_to_tea

接着我喝酒的量继续不断减少

## switched_to_tea
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: half_bottle_left

直到最后我改喝茶了，因为喝酒阻止我记忆人物的关系网

## half_bottle_left
- speaker: 杜子隐
- portrait: t2
- expression: warm
- next: goal_achieved

剩下的小半瓶酒还在我的桌子上，但我已经习惯不喝酒的生活了

## goal_achieved
- speaker: 杜子隐
- portrait: t2
- expression: ashamed
- next: leaving_today

所以是的，如果你送我书是抱着某种目的，那现在你已经达到了

## leaving_today
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: oh_right

今天就这样，我要走了

## oh_right
- speaker: 李霏
- portrait: t2
- expression: neutral
- next: what_is_it

哦对了，杜先生

## what_is_it
- speaker: 杜子隐
- portrait: t2
- expression: curious
- next: look_spirited

怎么了？

## look_spirited
- speaker: 李霏
- portrait: t2
- expression: warm
- next: maybe_so

你看起来比第一天见到你时有精神多了

## maybe_so
- speaker: 杜子隐
- portrait: t2
- expression: warm
- next: remembered_father

也许是吧

## remembered_father
- speaker: 杜子隐
- portrait: t2
- expression: neutral
- next: found_what

我也稍微记起来点事情，之前你爷爷坐在这里时我来过几次。然后我发现了一件事

## found_what
- speaker: 李霏
- portrait: t2
- expression: curious
- next: just_like_him

你发现了什么？

## just_like_him
- speaker: 杜子隐
- portrait: t2
- expression: warm
- next: outlive_me

现在你简直和他一模一样

## outlive_me
- speaker: 杜子隐
- portrait: t2
- expression: warm
- enter: SetSonPerspective 2

把这家店经营好点吧，我希望它比我长寿一些
