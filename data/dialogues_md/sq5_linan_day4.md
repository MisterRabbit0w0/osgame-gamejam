---
id: sq5_linan_day4
entry: start
---

## start
- speaker: 林望洋
- portrait: t5
- expression: smile
- branch: item:encyclopedia>=1 -> has_book
- next: no_busy

老板我来啦。找到我想看的书了吗？

## has_book
- speaker: 李霏
- portrait: t5
- expression: smile

正好替你寻着一本硬壳的百科全书，你看合不合心意。

### Choices
- [把找来的百科全书递给他] -> yes_book
  - requireItem: encyclopedia
  - do: TakePlayerItem encyclopedia 1, SetFlag sq5_city_3_done 1, SetFlag sq5_city_4 1, RecordNeighborHelp 1
- [告诉他今天先留着，暂不送出] -> decline_understand

## no_busy
- speaker: 李霏
- portrait: t5
- expression: nervous
- next: no_understand

抱歉，最近比较忙……

## no_understand
- speaker: 林望洋
- portrait: t5
- expression: neutral
- next: no_leave

啊，没事的。这个要求确实太为难人了

## no_leave
- speaker: 林望洋
- portrait: t5
- expression: smile

那我先走了

## decline_understand
- speaker: 林望洋
- portrait: t5
- expression: somber
- next: decline_leave

啊，没事的。这个要求确实太为难人了。

## decline_leave
- speaker: 林望洋
- portrait: t5
- expression: somber
- enter: SetFlag sq5_ended 1

那我先走了。

## yes_book
- speaker: 李霏
- portrait: t5
- expression: smile
- next: yes_encyclopedia

给你

## yes_encyclopedia
- speaker: 林望洋
- portrait: t5
- expression: surprised
- next: yes_hardcover

百科全书？这本书看起来很有意思！

## yes_hardcover
- speaker: 林望洋
- portrait: t5
- expression: nervous
- next: yes_gift

但是它的封面都是硬壳的，会不会很贵啊？

## yes_gift
- speaker: 李霏
- portrait: t5
- expression: smile
- next: yes_father

送给你都没问题。这本书在我这里积了太久了

## yes_father
- speaker: 林望洋
- portrait: t5
- expression: surprised
- next: yes_lived_in_city

你爷爷是不是也在城里待过？

## yes_lived_in_city
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_what_like

他和我不一样。他在城里旅游过，我在城里生活过

## yes_what_like
- speaker: 林望洋
- portrait: t5
- expression: surprised
- next: yes_neither

那城里的生活是什么样的呢？

## yes_neither
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_see_yourself

没有一些人说的那么好，也没有一些人说的那么糟

## yes_see_yourself
- speaker: 李霏
- portrait: t5
- expression: smile
- next: yes_getting_late

最好的方法是，你自己去看一看

## yes_getting_late
- speaker: 李霏
- portrait: t5
- expression: neutral
- next: yes_goodbye

时间不早了。你要回家了吧？

## yes_goodbye
- speaker: 林望洋
- portrait: t5
- expression: smile

是的！老板再见！
