---
id: main_day1_opening
entry: start
---

## start
- speaker: 王婶
- portrait: town_aunt
- expression: warm
- enter: SetFlag main_opening_done 1
- next: father_words

李霏，头一天独个儿拉卷闸门，还习惯不？清早我在车站送你爷爷李霖上县城班车，说去给老友庆生出门十五天，他临踩踏板还直回头念叨你呢。

## father_words
- speaker: 王婶
- portrait: town_aunt
- expression: smile

老爷子捎话，你在城里前台习惯照章办事，在这老街也照他定下的明码实价来就行。这十五天不图挣大钱，水电不断档、照应稳当就算立功。

### Choices
- [“王婶放心，我按爷爷定下的老规矩照章收售，先把账本和周转稳住。”] -> reply_pragmatic
- [“我以前做酒店前台讲究银货两讫，不大信街坊间那套人情……不过答应了爷爷，这十五天我会守完。”] -> reply_skeptic

## reply_pragmatic
- speaker: 王婶
- portrait: town_aunt
- expression: warm

好小子，有担当！货架上的粗布和旧零件也能托镇上的手艺人加工，街坊们有缺的物件自然会来打听。我先回菜场啦，忙起来别忘了吃热饭。

## reply_skeptic
- speaker: 王婶
- portrait: town_aunt
- expression: warm

哈哈，你跟你爷爷李霖爷孙俩一个脾气，嘴上硬着呢！话先别说满，等你真在柜台后头站满这十五天，兴许就明白你爷爷守着这间铺子的道理喽。
