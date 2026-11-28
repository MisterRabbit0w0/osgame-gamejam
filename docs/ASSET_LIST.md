# 美术与音乐资产清单

本清单依据 [IDEA.md](IDEA.md)、`data/` 全部策划与 Markdown 对话剧本以及 `src/Godot/` 表现层代码盘点而成。

当前仓库内已有 **50 个美术 PNG 文件**（背景 2 张、美术字 2 个、角色立绘与差分 27 张、物品平涂图标 19 个），其中 **22 张角色立绘为人工绘制（5 张普通顾客 + 6 张余思敏 `t3` 表情差分 + 5 张杨易 `t4` 表情差分 + 6 张李南 `t5` 表情差分），其余 5 张剧情角色立绘现为简单人物剪影占位，其余 23 张（背景/美术字/物品图标）为 AI 生成（全部 19 个物品图标均为 256×256 RGBA 透明底）**；音频目录 [assets/audio/](../assets/audio/.gitkeep) 为空，尚未编写音频播放逻辑。

项目约定前提：
- **游戏正式名称仍保持不定稿**：现用暂定名"守望小铺" / ShopKeeper，店名招牌字与宣传封面待正式定名后再出人工终稿。
- **角色立绘画风口径交由画师统一**：5 张普通顾客、6 张余思敏（`t3`）、5 张杨易（`t4`）与 6 张李南（`t5`）表情差分已采用赛璐璐平涂手绘，其余 5 位剧情角色现统一使用 600×800 RGBA 简单人物剪影占位，待画师按统一画风出图替换。
- **立绘差分已对接剧本字段**：代码已按 Markdown 对话中的 `- portrait:` 与 `- expression:` 字段自动加载差分图并安全回退（规则见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)），画师只需按约定文件名放入 `assets/sprites/characters/` 即可即时生效。

表格列说明：
- **需要**：正式完整版的需求数量与优先级。分四档：`必需`（主流程完整闭环）、`推荐`（显著提升情绪与质感）、`可选`（余力增强）、`暂缓`（对应 [IDEA.md](IDEA.md) 中暂缓的旧仓库与支线六）。
- **人工产出**：标明仓库中已由人工绘制的数量，并附注缺口项是否建议人工重绘、精修或编曲。
- **AI产出**：标明仓库中已由 AI 生成的数量，以及缺口项是否适合用 AI 辅助出初版。

---

## 一、总览汇总

| 资产大类 | 需要（总计） | 必需 | 推荐 / 可选 | 暂缓 | 人工产出（现状） | AI产出（现状） | 缺口 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 场景与结局插画 | 9 张 | 4 张 | 4 张 | 1 张 | 0 张 | 2 张 | 7 张 |
| 角色立绘与表情差分 | 43 张 | 33 张 | 10 张 | 0 | 22 张（普通顾客 5 + 余思敏 6 + 杨易 5 + 李南 6） | 0（5 张剪影占位） | 21 张 |
| 物品平涂图标 | 22 个 | 19 个 | 0 | 3 个 | 0 个 | 19 个 | 3 个（暂缓） |
| UI、美术字、道具、字体与包装 | 13 项 | 5 项 | 8 项 | 0 | 0 项 | 2 项 | 11 项 |
| 背景音乐 BGM | 9 首 | 6 首 | 2 首 | 1 首 | 0 首 | 0 首 | 9 首 |
| 环境音 Ambience | 3 条 | 0 | 3 条 | 0 | 0 条 | 0 条 | 3 条 |
| 交互与剧情音效 SFX | 22 个 | 14 个 | 8 个 | 0 | 0 个 | 0 个 | 22 个 |
| **合计** | **121 项** | **81 项** | **35 项** | **5 项** | **22（普通顾客 + t3/t4/t5）** | **23（背景/字/物品）** | **76 项** |

---

## 二、美术资产清单

### 2.1 场景背景与剧情插画

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 标题外景 `title_bg` | 1280×720 PNG，黄昏街角小铺外景，用于标题界面 | 1 张，必需 | 0，可保留或由画师细修街景细节 | 已产出 1 张 | [title_bg.png](../assets/sprites/backgrounds/title_bg.png)，目前也被结局页复用 |
| 店内主场景午后 `shop_bg` | 1280×720 PNG，柜台后视角，日常营业主背景 | 1 张，必需 | 0，可保留或由画师细修 | 已产出 1 张 | [shop_bg.png](../assets/sprites/backgrounds/shop_bg.png)，已替换为站在柜台后朝店门外望出的视角，晨间与打烊仍靠代码叠遮罩 |
| 店内场景晨间版 `shop_bg_morning` | 1280×720 PNG，清亮晨光，晨间备货阶段 | 1 张，推荐 | 0，可基于主场景人工重绘晨间光影 | 0，可AI图生图初版 | 替代 `ShopView.cs` 的 `MorningVeil` 纯色遮罩 |
| 店内场景夜灯打烊版 `shop_bg_dusk` | 1280×720 PNG，窗外暮色、暖黄钨丝灯点亮，打烊结算用 | 1 张，推荐 | 0，可基于主场景人工绘制暖灯受光 | 0，可AI图生图初版 | 呼应第20日"留盏柜台灯"意象，替代 `DuskVeil` |
| 圆满结局 CG `ending_good_cg` | 1280×720 PNG，第20日期满父子在暖灯柜台后泡茶对账 | 1 张，必需 | 0，强烈建议人工绘制 | 0，不建议纯AI，双人同框易崩 | `EndingView.cs` 现复用 `title_bg.png`，对应 [endings.json](../data/endings.json) |
| 破产结局 CG `ending_bankruptcy_cg` | 1280×720 PNG，卷闸门落下、街角冷清暂停营业 | 1 张，必需 | 0，建议人工绘制或基于外景改画关门状态 | 0，可AI辅助草图 | `EndingView.cs` 现复用 `title_bg.png` |
| 支线一留念物特写 CG | 1280×720 PNG，暖灯下黄铜怀表与青花小杯陈列在柜台后 | 1 张，可选 | 0，建议人工绘制 | 0，可AI辅助构图 | 对应 [sq1_son_memorial.md](../data/dialogues_md/sq1_son_memorial.md) |
| 支线二收音机亮灯特写 CG | 1280×720 PNG，老李拧开红灯收音机、暖光与评书声漾开 | 1 张，可选 | 0，建议人工绘制 | 0，可AI辅助构图 | 对应 [sq2_li_deliver_radio.md](../data/dialogues_md/sq2_li_deliver_radio.md) |
| 旧仓库场景 `warehouse_bg` | 1280×720 PNG，落灰老木架、旧纸箱与手电光斑 | 1 张，暂缓 | 0，暂缓 | 0，可AI初版 | 支线六及 `IAfterHoursActivity` 实装时补齐 |

### 2.2 角色基础立绘（现有 27 张 PNG：剧情角色 5 张剪影占位 + 余思敏 `t3` 6 张手绘 + 杨易 `t4` 5 张手绘 + 李南 `t5` 6 张手绘 + 普通顾客 5 张手绘）

现有立绘现状：
1. 普通顾客与剧情立绘现状：5 张普通顾客立绘（`npc_child_001`、`npc_female_001`、`npc_female_002`、`npc_male_001`、`npc_male_002`）、支线三角色余思敏 6 张表情差分（`t3_*`）、支线四角色杨易 5 张表情差分（`t4_*`）与支线五角色李南 6 张表情差分（`t5_*`）已统一采用赛璐璐平涂手绘风；其余 5 张剧情角色立绘现为 600×800 RGBA 简单人物剪影占位，待画师按统一画风绘制正式立绘。
2. 局部微调备注：`npc_male_002.png` 已修复顶部发尖裁边并补足上边距，偏年轻热血的背心与创可贴造型若需更贴近 90 年代乡镇质感可后续微调。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 周老伯 `oldman` | 600×800 RGBA，支线一核心角色，双数日老人 | 1 张，必需 | 0，待画师绘制正式立绘 | 0 | [oldman.png](../assets/sprites/characters/oldman.png)，简单人物剪影占位 |
| 周大哥 `oldman_son` | 600×800 RGBA，支线一，周老伯之子 | 1 张，必需 | 0，待画师绘制正式立绘，默认神态偏克制 | 0 | [oldman_son.png](../assets/sprites/characters/oldman_son.png)，简单人物剪影占位 |
| 老李 `neighbor_li` | 600×800 RGBA，支线二，机械厂酗酒邻居 | 1 张，必需 | 0，待画师绘制正式立绘，初见显露倦容与胡茬 | 0 | [neighbor_li.png](../assets/sprites/characters/neighbor_li.png)，简单人物剪影占位 |
| 余思敏 `t3` | 600×800 RGBA，支线三，来买棒棒糖的小学生（基础态 `t3_neutral.png`，另配 5 张表情差分见 2.3） | 1 张，必需 | 已产出 1 张 | 0 | [t3_neutral.png](../assets/sprites/characters/t3_neutral.png)，全套 6 张手绘差分均在 `assets/sprites/characters/` 根目录 |
| 杨易 `t4` | 600×800 RGBA，支线四，小镇画师与木头玩具爱好者 | 5 张差分，必需 | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录（`smile` / `nervous` / `neutral` / `serious` / `surprised`） |
| 李南 `t5` | 600×800 RGBA，支线五核心角色，镇上学生（`customer_linan`，6 张手绘差分） | 6 张差分，必需 | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录（`neutral` / `smile` / `nervous` / `somber` / `serious` / `surprised`） |
| 王婶 `town_aunt` | 600×800 RGBA，邻街主妇，主线第1日与第20日剧情角色 | 1 张，必需 | 0，待画师绘制正式立绘 | 0 | [town_aunt.png](../assets/sprites/characters/town_aunt.png)，简单人物剪影占位 |
| 张叔 `town_uncle` | 600×800 RGBA，运输队司机，主线第9日中盘剧情角色 | 1 张，必需 | 0，待画师绘制正式立绘 | 0 | [town_uncle.png](../assets/sprites/characters/town_uncle.png)，简单人物剪影占位 |
| 小梅 `npc_child_001` | 600×800 RGBA，普通顾客，邻街小学生 | 1 张，必需 | 已产出 1 张 | 0 | [npc_child_001.png](../assets/sprites/characters/npc_child_001.png)，已规范为小写键名 |
| 林老师 `npc_female_001` | 600×800 RGBA，普通顾客，镇小学教师 | 1 张，必需 | 已产出 1 张 | 0 | [npc_female_001.png](../assets/sprites/characters/npc_female_001.png)，已规范为小写键名 |
| 刘嫂 `npc_female_002` | 600×800 RGBA，普通顾客，巷口主妇 | 1 张，必需 | 已产出 1 张 | 0 | [npc_female_002.png](../assets/sprites/characters/npc_female_002.png)，已规范为小写键名 |
| 周师傅 `npc_male_001` | 600×800 RGBA，普通顾客，厂里技术员 | 1 张，必需 | 已产出 1 张 | 0 | [npc_male_001.png](../assets/sprites/characters/npc_male_001.png)，已规范为小写键名 |
| 阿强 `npc_male_002` | 600×800 RGBA，普通顾客，码头搬运工 | 1 张，必需 | 已产出 1 张 | 0 | [npc_male_002.png](../assets/sprites/characters/npc_male_002.png)，已修复顶部裁边并规范键名 |

### 2.3 角色表情差分与缺失新角色

立绘加载已按 `<portrait>_<expression>.png` -> `<portrait>.png` -> `<基础portrait>_<expression>.png` -> `<基础portrait>.png` 顺序自动查找并回退。若基础立绘已涵盖该角色的常用默认情绪，未单独出图的表情会自动回退至基础立绘。表情差分高度依赖五官与线稿一致，全部建议人工在底图上改画五官层。

| 资产项 | 规格与用途（含已核查的剧本文件名） | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 周老伯 表情差分 | 600×800 RGBA，`oldman_warm.png`、`oldman_smile.png`、`oldman_tired.png` | 3 张，推荐 | 0，建议人工改画五官层 | 0，不建议纯AI | 剧本共 22 节点，第8日腿脚吃力用 `tired` |
| 周大哥 表情差分 | 600×800 RGBA，`oldman_son_somber.png`、`oldman_son_grateful.png`（另 `warm` 可复用基础图或补 `oldman_son_warm.png`） | 2 张，必需 | 0，建议人工改画，优先级最高 | 0，不建议纯AI | [sq1_son_memorial.md](../data/dialogues_md/sq1_son_memorial.md) 报丧首句用 `somber` |
| 老李 表情差分与戒酒形态 | 600×800 RGBA，前期补 `neighbor_li_somber.png`、`neighbor_li_hopeful.png`、`neighbor_li_warm.png`（另有 `tired`/`smile` 可按需细分）；戒酒清爽形态必补 `neighbor_li_recovered.png` | 4 张，必需 | 0，建议人工改画 | 0，不建议纯AI | [sq2_li_recovered.md](../data/dialogues_md/sq2_li_recovered.md) 已改用 `portrait: neighbor_li_recovered`，画好该图即可覆盖 3 节点 |
| 余思敏 表情差分 | 600×800 RGBA，`t3_smile.png`、`t3_nervous.png`、`t3_somber.png`、`t3_serious.png`、`t3_surprised.png`（配合基础态 `t3_neutral.png` 共 6 张） | 5 张，必需 | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录，4 次来访已逐句选配 |
| 王婶 表情差分 | 600×800 RGBA，`town_aunt_smile.png`（`warm` 可复用基础图） | 1 张，推荐 | 0，建议人工改画 | 0，不建议纯AI | 主线第1日与第20日共 8 节点 |
| 张叔 表情差分 | 600×800 RGBA，`town_uncle_smile.png`（`warm` 可复用基础图） | 1 张，推荐 | 0，建议人工改画 | 0，不建议纯AI | 主线第9日中盘 4 节点 |
| 杨易 差分 | 600×800 RGBA，`t4_smile.png`、`t4_nervous.png`、`t4_neutral.png`、`t4_serious.png`、`t4_surprised.png` | 5 张，必需（已计入 2.2） | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录，7 阶段支线已逐句选配 |
| 李南 差分 | 600×800 RGBA，`t5_neutral.png`、`t5_smile.png`、`t5_nervous.png`、`t5_somber.png`、`t5_serious.png`、`t5_surprised.png` | 6 张，必需（已计入 2.2） | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录，5 阶段支线已逐句选配 |
| 主角阿林 人设/头像 | 600×800 或 256×256 RGBA，店主之子，用于结局 CG 设定参考、手记页或对话头像 | 1 张，推荐 | 0，建议人工设计 | 0，可AI辅助前期造型参考 | 柜台为第一人称视角，但结局 CG 必须有固定形象 |
| 父亲老林 人设/头像 | 600×800 或 256×256 RGBA，老店主，用于结局 CG 与来信落款头像 | 1 张，推荐 | 0，建议人工设计 | 0，可AI辅助前期造型参考 | 贯穿 5 封家书与第20日回归，目前无形象素材 |
| 委托手艺人小头像 | 128×128 RGBA，镇西林婆婆、修车铺赵师傅、巷口老吴各 1 张 | 3 张，可选 | 0，建议人工绘制 | 0，可AI生成初版 | 用于委托列表与赵师傅来信 |

### 2.4 物品平涂图标

现有 19 个物品图标均已为 256×256 RGBA 透明底 PNG，覆盖 [items.json](../data/items.json) 全部 21 件物品（其中 `wooden_toy`、`rubiks_cube`、`encyclopedia` 均具备独立图标，`lollipop` 复用 `milk_candy.png`，`simin_essay` 复用 `comic_book.png`）。后续如需提升陈列质感，可按需由画师为复用道具补充独立图标并统一描边粗细。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 日用类商品（4件） | 256×256 RGBA PNG，印字搪瓷缸、铁皮暖水瓶、玻璃罩煤油灯、千层底手工布鞋 | 4 个，必需 | 0，可暂沿用AI | 已产出 4 个 | [enamel_mug.png](../assets/sprites/items/enamel_mug.png)、[thermos.png](../assets/sprites/items/thermos.png)、[kerosene_lamp.png](../assets/sprites/items/kerosene_lamp.png)、[cloth_shoes.png](../assets/sprites/items/cloth_shoes.png) |
| 食品类商品（3件） | 256×256 RGBA PNG，铁盒奶糖、罐装麦乳精、棒棒糖 | 2 个，必需 | 0，可暂沿用AI | 已产出 2 个 | [milk_candy.png](../assets/sprites/items/milk_candy.png)、[malted_milk.png](../assets/sprites/items/malted_milk.png)，棒棒糖复用 `milk_candy.png` |
| 电器类商品（2件） | 256×256 RGBA PNG，虎头牌手电筒、修好的红灯收音机 | 2 个，必需 | 0，红灯收音机为支线二关键道具，可按需精修 | 已产出 2 个 | [flashlight.png](../assets/sprites/items/flashlight.png)、[working_radio.png](../assets/sprites/items/working_radio.png) |
| 收藏类商品（6件） | 256×256 RGBA PNG，旧版连环画、发条铁皮青蛙、旧邮票簿、木头玩具、魔方、百科全书 | 6 个，必需 | 0，可暂沿用AI | 已产出 6 个 | [comic_book.png](../assets/sprites/items/comic_book.png)、[tin_frog.png](../assets/sprites/items/tin_frog.png)、[stamp_album.png](../assets/sprites/items/stamp_album.png)、[wooden_toy.png](../assets/sprites/items/wooden_toy.png)、[rubiks_cube.png](../assets/sprites/items/rubiks_cube.png)、[encyclopedia.png](../assets/sprites/items/encyclopedia.png) |
| 原材料类（3件） | 256×256 RGBA PNG，坏掉的半导体收音机、铜丝与电容包、粗布与麻线卷 | 3 个，必需 | 0，可暂沿用AI | 已产出 3 个 | [broken_radio.png](../assets/sprites/items/broken_radio.png)、[radio_parts.png](../assets/sprites/items/radio_parts.png)、[cloth_bundle.png](../assets/sprites/items/cloth_bundle.png) |
| 店墙留念物（3件） | 256×256 RGBA PNG，周老伯的黄铜怀表、周老伯的青花小杯、余思敏的作文 | 2 个，必需 | 0，重要情感道具，建议人工精修 | 已产出 2 个 | [memorial_pocket_watch.png](../assets/sprites/items/memorial_pocket_watch.png)、[memorial_teacup.png](../assets/sprites/items/memorial_teacup.png)，余思敏的作文复用 [comic_book.png](../assets/sprites/items/comic_book.png) |
| 暂缓扩展物品（支线六） | 256×256 RGBA，遗落旧信件、铁皮时间胶囊、旧相片等 | 3 个，暂缓 | 0，暂缓 | 0，可AI先出初版 | 随旧仓库与支线六实装时补充 |

### 2.5 UI、美术字、前景道具、字体与发布包装

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 店名招牌字 `shop_sign` | 768×206 RGBA，标题界面主标志 | 1 个，必需 | 0，游戏正式定名后由人工矢量设计终稿 | 已产出 1 个 | [shop_sign.png](../assets/sprites/wordmarks/shop_sign.png)，现用暂定名"守望小铺" |
| 报头美术字 `newspaper_masthead` | 512×120 RGBA，《青山镇报》报头，用于晨间报纸与报箱 | 1 个，必需 | 0，建议人工微调笔画粗细与铅印质感 | 已产出 1 个 | [newspaper_masthead.png](../assets/sprites/wordmarks/newspaper_masthead.png) |
| 晨间前景木柜台贴图 | 1280×315 RGBA，晨间备货前景木桌面 | 1 张，推荐 | 0，建议人工绘制与 `shop_bg` 统一木纹 | 0，可AI辅助纹理 | 现由 `MorningCounterView.cs` 截取背景拉伸绘制 |
| 桌面折叠报纸道具图 | 约 320×220 RGBA，常态 + 悬停高亮态 | 1 套，推荐 | 0，建议人工绘制纸折与油墨细节 | 0，可AI初版再修 | 现由 `MorningCounterView.cs` 用色块线段绘制 |
| 桌面牛皮纸信封道具图 | 约 280×180 RGBA，单封 / 多封堆叠 + 朱红封贴状态 | 1 套，推荐 | 0，建议人工绘制 | 0，可AI初版再修 | 现由 `MorningCounterView.cs` 用多边形绘制 |
| 桌面可交互小物点缀 | RGBA 贴图，老账本、算盘、搪瓷茶杯或红印泥盒 | 1 套，可选 | 0，建议人工绘制，需保持画面克制 | 0，可AI初版 | 可作为晨间柜台的实体视觉锚点 |
| 纸张与暗木漆 UI 九宫格材质 | 9-Slice PNG，泛黄纸纹、暗漆木边框、黄铜角线 | 1 套，推荐 | 0，必须人工规范切图与留白 | 0，仅可AI生成平铺底纹 | 现由 `ShopTheme.cs` 用纯色 `StyleBoxFlat` 绘制 |
| 红泥印章图形 | 128×128 RGBA，"已收"、"售出"、"已阅"、"打烊" 印章 | 1 套（4枚），推荐 | 0，建议人工排版设计中文字章 | 0，不建议AI，中文印章易错字 | 强化交易成交、委托派发与打烊结算的视觉反馈 |
| HUD 与功能线性图标 | 24×24 RGBA 单色图标，约 12 个（货架/委托/报箱/账本/留念/音频/存档等） | 1 套，可选 | 0，建议人工统一像素网格或选用开源线性图标库 | 0，不建议AI | 保持界面高信息密度，不堆砌纯装饰图标 |
| 内置商用中文字体 | TTF/OTF，Regular 与 Semibold 两个字重 | 1 套，必需 | 0，人工选型并打包开源可商用字体（如思源黑体/霞鹜文楷） | 不适用 | `ShopTheme.cs` 现依赖系统字体，跨平台易缺字 |
| 应用与可执行文件图标 | 256×256 PNG + `.ico`/`.icns` | 1 套，必需 | 0，建议人工设计 | 0，可AI辅助概念图 | `project.godot` 尚未配置 `config/icon` |
| 宣传封面与平台缩略图 | 16:9 封面、商店横幅、Game Jam 展示图 | 1 套，必需 | 0，游戏定名后由人工构图排版与合字 | 0，底图可复用背景或CG | 发布提交必需，待正式游戏名定稿 |
| 鼠标指针定制贴图 | 32×32 RGBA，默认指针与点击手势 | 1 套，可选 | 0，建议人工绘制 | 0，不建议AI | 提升复古桌面交互一体感 |

---

## 三、音乐与音效资产清单

仓库目前音频资产为 **0**，且 `src/Godot/` 中尚未实现音频管理器。接入素材时需同步新增 `AudioManager` 负责 BGM 淡入淡出、环境音叠加、SFX 播放池与音量控制。

### 3.1 背景音乐（BGM）

建议规格：OGG Vorbis，44.1 kHz 立体声，-14 LUFS 统一响度，首尾无缝循环。风格基调为 1990 年代小镇温情日常，以原声木吉他、温暖钢琴、口琴、柔和弦乐或轻手风琴为主，避开现代电音音色。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 标题主旋律 `bgm_title` | 60~90 秒循环，黄昏老街温暖怀旧，建立全作核心动机 | 1 首，必需 | 0，强烈建议人工编曲定调 | 0，可AI先出风格小样 | 用于标题界面 `TitleView` |
| 晨间备货曲 `bgm_morning` | 60~90 秒循环，清晨宁静、轻快克制，适合读报拆信 | 1 首，必需 | 0，建议人工编曲或对AI底稿做循环剪辑 | 0，可AI生成初版 | 用于 `GamePhase.MorningBriefing` |
| 日常营业曲 `bgm_shop_daily` | 90~120 秒循环，耐听平稳、市井烟火气，主游玩循环曲 | 1 首，必需 | 0，建议人工编曲与无缝循环母带处理 | 0，可AI生成初版 | 全程播放时间最长，忌旋律抢戏或循环断点生硬 |
| 温情剧情曲 `bgm_story_warm` | 60~90 秒循环，温暖舒缓，用于喝茶叙旧、重拾生活、传承对话 | 1 首，必需 | 0，建议人工编曲 | 0，可AI生成初版 | 用于周老伯日常、老李康复、余思敏赠送作文、杨易与李南支线、第20日主线 |
| 感伤剧情曲 `bgm_story_somber` | 60~90 秒循环，低沉克制，不过度煽情 | 1 首，必需 | 0，建议人工编曲 | 0，可AI生成初版 | 用于周老伯离世报丧、老李酗酒倾诉 |
| 打烊结算曲 `bgm_evening` | 45~60 秒循环，夜灯下对账与写手记，安静收心 | 1 首，推荐 | 0，可人工做日常曲的慢速钢琴变奏 | 0，可AI生成初版 | 用于 `GamePhase.ClosingSettlement` |
| 圆满结局曲 `bgm_ending_good` | 60~90 秒，标题主旋律的完整变奏升华，父子灯火照常 | 1 首，必需 | 0，强烈建议人工编曲，与标题曲动机呼应 | 0，AI难以稳定复用同一主旋律动机 | 用于 `GamePhase.GoodEnding` |
| 破产结局曲 `bgm_ending_bankruptcy` | 30~45 秒短曲，落寞停歇，拉下卷闸门的遗憾感 | 1 首，推荐 | 0，建议人工编曲 | 0，可AI生成初版 | 用于 `GamePhase.Bankruptcy` |
| 旧仓库搜寻曲 `bgm_warehouse` | 60 秒循环，尘封安静、怀旧探索感 | 1 首，暂缓 | 0，暂缓 | 0，可AI生成初版 | 随旧仓库与支线六实装 |

### 3.2 环境底噪（Ambience）

建议规格：OGG Vorbis，30~60 秒无缝循环，低音量叠加在 BGM 之下。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 清晨老街底噪 `amb_morning_town` | 30~60 秒循环，零星鸟鸣、远处自行车铃与街坊早市余音 | 1 条，推荐 | 0，人工采录或整理 CC0 实录音效库拼接 | 0，可AI生成或用实录库 | 叠在 `MorningBriefing` |
| 午后店内底噪 `amb_shop_afternoon` | 30~60 秒循环，老屋木静谧底噪、挂钟缓慢滴答、偶有街声 | 1 条，推荐 | 0，人工实录/音效库混音 | 0，可AI生成或用实录库 | 叠在 `CustomerServe` |
| 秋夜风声与虫鸣 `amb_night_autumn` | 30~60 秒循环，轻风与弱秋虫声 | 1 条，推荐 | 0，人工实录/音效库混音 | 0，可AI生成或用实录库 | 叠在 `ClosingSettlement` 与第16日寒潮后 |

### 3.3 交互与剧情音效（SFX）

建议规格：WAV 或低延迟 OGG，44.1 kHz 单声道为主。音效优先从实录拟音或正版/开源音效库精选后人工剪辑统一质感。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 卷闸门拉起 `sfx_shutter_open` | 1.0~1.5 秒，点"开门迎客"时拉起铁卷闸门 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 呼应 [main_day1_opening.md](../data/dialogues_md/main_day1_opening.md) |
| 卷闸门落下 `sfx_shutter_close` | 1.0~1.5 秒，打烊结算或破产关店 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 呼应 [endings.json](../data/endings.json) |
| 顾客进门 `sfx_door_enter` | 0.5~0.8 秒，掀门帘脚步与轻脆门铃 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 每次切换新顾客登场播放 |
| 顾客离开 `sfx_door_leave` | 0.5 秒，轻柔脚步远去 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 接待完成时播放 |
| 售出成交 `sfx_trade_sell` | 0.4~0.6 秒，硬币叮当或拨动算盘珠清脆声 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 卖给顾客成功时的正向反馈 |
| 收购付款 `sfx_trade_buy` | 0.4~0.6 秒，物品轻放木柜台与抽屉钱声 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 收购顾客旧货成功时播放 |
| 婉拒交易 `sfx_trade_decline` | 0.3 秒，温和木质轻放声，不刺耳 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 拒绝收购或无货婉拒 |
| 派发委托盖章 `sfx_commission_dispatch` | 0.4 秒，木柄红章盖在纸单上的笃实声 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 在委托页点击派发时播放 |
| 委托到货提示 `sfx_commission_arrive` | 0.6 秒，轻快木敲门或货盒落地声 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 晨间有委托成品到货时播放 |
| 留念物入柜 `sfx_memorial_gain` | 1.2~1.8 秒，温润钢琴泛音或轻风铃 | 1 个，必需 | 0，建议人工设计合成 | 0，可AI音效尝试 | 支线一获得怀表与青花小杯时播放 |
| 打烊结算核账 `sfx_settlement_tally` | 0.6~0.8 秒，算盘连拨与账本合拢 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 进入打烊结算弹窗时播放 |
| 不可用轻提示 `sfx_ui_disabled` | 0.15 秒，低沉短木叩声 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 资金不足或缺原料无法操作 |
| 翻动报纸 `sfx_paper_flip` | 0.4~0.6 秒，干脆的旧新闻纸抖开声 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 点击晨间《青山镇报》与报箱 |
| 拆信封 / 展信纸 `sfx_letter_open` | 0.4~0.6 秒，撕开牛皮纸信封与展纸声 | 1 个，必需 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 打开来信与领取随信附物 |
| 翻账本 / 切页 `sfx_ledger_page` | 0.25~0.35 秒，厚账本翻页声 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 打开货架、账本、记录及切标签 |
| 按钮悬停 `sfx_ui_hover` | 0.08 秒，极轻纸木擦音 | 1 个，必需 | 0，建议人工精选剪辑 | 0，不建议AI | 音量须极低，避免烦躁 |
| 按钮点击 `sfx_ui_click` | 0.12 秒，温润木质轻敲，勿用电子滴声 | 1 个，必需 | 0，建议人工精选剪辑 | 0，不建议AI | 通用按钮与推进对话点击 |
| 分支选项确认 `sfx_choice_select` | 0.25 秒，略厚重的木质/钢笔确认声 | 1 个，必需 | 0，建议人工精选剪辑 | 0，不建议AI | 选中 AVG 剧情选项条时播放 |
| 对话打字微音 `sfx_text_blip` | 0.04 秒，极柔钢笔落纸或闷木键声 | 1 个，推荐 | 0，建议人工调音并允许静音 | 0，不建议AI | 配合 52字/秒逐字显示，切忌尖锐 |
| 存档反馈 `sfx_save` | 0.3 秒，钢笔在账本划勾或轻盖小章 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 点击"存档"按钮时播放 |
| 倒热茶声 `sfx_tea_pour` | 1.0~1.5 秒，热水注入瓷杯 | 1 个，推荐 | 0，建议实录或音效库剪辑 | 0，可AI音效尝试 | 周老伯与第20日喝茶剧情 |
| 收音机调频出声 `sfx_radio_tune` | 2.0~2.5 秒，短暂沙沙电流声后切入温暖清晰的电台乐音 | 1 个，必需 | 0，强烈建议人工剪辑制作 | 0，底乐可AI但调频衔接需人工 | [sq2_li_deliver_radio.md](../data/dialogues_md/sq2_li_deliver_radio.md) 情感高潮点 |

---

## 四、推进优先级

1. **第一批（补齐核心缺口与情绪穿帮）**
   - 接入音频管理器并补齐 **6 首必需 BGM + 14 个必需 SFX**。
   - 打包 **1 套开源可商用中文字体**与**应用图标**。
   - 由画师统一立绘规范后，优先补齐其余 5 位剧情角色的正式立绘及关键表情差分：`oldman_son_somber.png`、`neighbor_li_recovered.png`、老李的核心负面/释怀表情。
   - 人工绘制 **2 张结局 CG**（圆满结局父子泡茶、破产结局落卷闸门）。

2. **第二批（完善演出与交互实体感）**
   - 补齐周老伯、王婶、张叔等其余剧情差分，统一 19 个物品图标描边与细节精修，并按需为棒棒糖与余思敏的作文补充独立物品图标。
   - 替换 `MorningCounterView.cs` 中代码绘制的前景木台面、折叠报纸与来信信封，补上 2 张店内晨间/夜灯背景及 3 条环境底噪。
   - 待游戏正式定名后，人工重做 `shop_sign` 招牌字与宣传封面。

3. **第三批（余力增强与暂缓项）**
   - 主角/父亲独立头像、三位委托手艺人头像、支线特写 CG、UI 纸木九宫格与红泥印章、剧情细节音效。
   - 旧仓库背景、支线六旧物图标与仓库 BGM 待 `IAfterHoursActivity` 正式立项后补充。
