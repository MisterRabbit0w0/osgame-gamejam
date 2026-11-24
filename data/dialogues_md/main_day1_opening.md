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

阿林，头一天独个儿拉卷闸门，还习惯不？清早我在车站送老林上县城班车，他临踩踏板还直回头念叨你呢。

## father_words
- speaker: 王婶
- portrait: town_aunt
- expression: smile

你爸让我捎句话，怕你嫌老街明码实价利太薄，私下抬价吓跑熟客。他说这二十天不图你挣大钱，只要水电不断档、把街坊照应稳当就算立功。

### Choices
- [“王婶放心，我照老价钱做买卖，先把账本和周转资金稳住。”] -> reply_pragmatic
  - do: SetStoryVar main_opening_stance pragmatic
- [“固定价利润实在太薄……不过既然答应了爸，我会守满这二十天。”] -> reply_skeptic
  - do: SetStoryVar main_opening_stance skeptic

## reply_pragmatic
- speaker: 王婶
- portrait: town_aunt
- expression: warm

好小子，有担当！记住每天先看眼报纸信箱，货架上的布料和旧零件也能托手艺人加工。我先回菜场啦，忙起来别忘了吃热饭。

## reply_skeptic
- speaker: 王婶
- portrait: town_aunt
- expression: warm

哈哈，你跟老林父子俩一样的拗脾气！话先别说满，等你真在柜台后头站满这二十天，兴许就明白你爸舍不得关铺子的道理喽。
