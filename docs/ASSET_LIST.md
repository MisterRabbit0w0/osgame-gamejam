# 美术与音乐资产清单

本清单依据 [IDEA.md](IDEA.md)、`data/` 全部策划与 Markdown 对话剧本以及 `src/Godot/` 表现层代码盘点而成。

当前仓库内已有 **58 个美术 PNG 文件**（背景 2 张、美术字 2 个、角色立绘与差分 35 张、物品平涂图标 19 个；另含主菜单书本组件 8 张），其中 **33 张角色立绘为人工绘制（5 张普通顾客 + 4 张纪仪（纪叔） `t1_older` 差分 + 1 张纪秋兰 `t1_son` + 6 张杜子隐 `t2` 差分 + 6 张丰菜甲 `t3` 差分 + 5 张秦相守 `t4` 差分 + 6 张林望洋 `t5` 差分），其余 2 张剧情角色立绘（王婶、张叔）现为简单人物剪影占位，23 张背景/美术字/物品图标为 AI 生成（全部 19 个物品图标均为 256×256 RGBA 透明底，`lollipop`、`simin_essay`、`vegetables`、`memorial_snow_globe`、`baijiu`、`novel_book` 暂复用现有图标占位）**；音效目录 [assets/audio/sfx/](../assets/audio/sfx/) 已内置 **24 个 44.1 kHz / 16-bit PCM WAV 音效资产**（21 个采用 Kenney / Wikimedia / `code4fukui/sound-cc0` 开源 CC0/Public Domain 实录拟音母带整理 + 3 个纯净原声和弦提示，来源详见 [LICENSE.txt](../assets/audio/sfx/LICENSE.txt)，经 [verify_sfx.py](../tools/verify_sfx.py) 声学质检）并由 [Sfx.cs](../src/Godot/Sfx.cs) 的 12 路优先级音频池统一驱动，BGM 与环境底噪仍待接入。

项目约定前提：
- **游戏正式名称仍保持不定稿**：现用暂定名"守望小铺" / ShopKeeper，店名招牌字与宣传封面待正式定名后再出人工终稿。
- **角色立绘画风口径交由画师统一**：5 张普通顾客、6 张丰菜甲（`t3`）、5 张秦相守（`t4`）与 6 张林望洋（`t5`）表情差分已采用赛璐璐平涂手绘，其余 5 位剧情角色现统一使用 600×800 RGBA 简单人物剪影占位，待画师按统一画风出图替换。
- **立绘差分已对接剧本字段**：代码已按 Markdown 对话中的 `- portrait:` 与 `- expression:` 字段自动加载差分图并安全回退（规则见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)），画师只需按约定文件名放入 `assets/sprites/characters/` 即可即时生效。

表格列说明：
- **需要**：正式完整版的需求数量与优先级。分四档：`必需`（主流程完整闭环）、`推荐`（显著提升情绪与质感）、`可选`（余力增强）、`暂缓`（后续扩展预留项）。
- **人工产出**：标明仓库中已由人工绘制的数量，并附注缺口项是否建议人工重绘、精修或编曲。
- **AI产出**：标明仓库中已由 AI 生成的数量，以及缺口项是否适合用 AI 辅助出初版。

---

## 一、总览汇总

| 资产大类 | 需要（总计） | 必需 | 推荐 / 可选 | 暂缓 | 人工产出（现状） | AI产出（现状） | 缺口 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 场景与结局插画 | 9 张 | 4 张 | 4 张 | 1 张 | 0 张 | 2 张 | 7 张 |
| 角色立绘与表情差分 | 43 张 | 33 张 | 10 张 | 0 | 22 张（普通顾客 5 + 丰菜甲 6 + 秦相守 5 + 林望洋 6） | 0（5 张剪影占位） | 21 张 |
| 物品平涂图标 | 22 个 | 19 个 | 0 | 3 个 | 0 个 | 19 个 | 3 个（暂缓） |
| UI、美术字、道具、字体与包装 | 13 项 | 5 项 | 8 项 | 0 | 0 项 | 2 项 | 11 项 |
| 背景音乐 BGM | 9 首 | 6 首 | 2 首 | 1 首 | 0 首 | 0 首 | 9 首 |
| 环境音 Ambience | 3 条 | 0 | 3 条 | 0 | 0 条 | 0 条 | 3 条 |
| 交互与剧情音效 SFX | 24 个 | 20 个 | 4 个 | 0 | 21 个（CC0/PD 实录拟音）+ 3 个原声和弦 | 0 | 0（核心与交互全覆盖，仅余可选剧情细节音） |
| **合计** | **121 项** | **81 项** | **35 项** | **5 项** | **22（普通顾客 + t3/t4/t5）** | **23（背景/字/物品）** | **76 项** |

---

## 二、美术资产清单

### 2.1 场景背景与剧情插画

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 标题外景 `title_bg` | 1280×720 PNG，黄昏街角小铺外景，用于标题界面 | 1 张，必需 | 0，可保留或由画师细修街景细节 | 已产出 1 张 | [title_bg.png](../assets/sprites/backgrounds/title_bg.png)，目前也被结局页复用 |
| 店内主场景午后 `shop_bg` | 1280×720 PNG，柜台后视角，日常营业主背景 | 1 张，必需 | 0，可保留或由画师细修 | 已产出 1 张 | [shop_bg.png](../assets/sprites/backgrounds/shop_bg.png)，已替换为站在柜台后朝店门外望出的视角，晨间与打烊仍靠代码叠遮罩 |
| 店内场景晨间版 `shop_bg_morning` | 1280×720 PNG，清亮晨光，晨间备货阶段 | 1 张，推荐 | 0，可基于主场景人工重绘晨间光影 | 0，可AI图生图初版 | 替代 `ShopView.cs` 的 `MorningVeil` 纯色遮罩 |
| 店内场景夜灯打烊版 `shop_bg_dusk` | 1280×720 PNG，窗外暮色、暖黄钨丝灯点亮，打烊结算用 | 1 张，推荐 | 0，可基于主场景人工绘制暖灯受光 | 0，可AI图生图初版 | 呼应第15日"留盏柜台灯"意象，替代 `DuskVeil` |
| 圆满结局 CG `ending_good_cg` | 1280×720 PNG，第15日期满爷孙在暖灯柜台后泡茶对账 | 1 张，必需 | 0，强烈建议人工绘制 | 0，不建议纯AI，双人同框易崩 | `EndingView.cs` 现复用 `title_bg.png`，对应 [endings.json](../data/endings.json) |
| 破产结局 CG `ending_bankruptcy_cg` | 1280×720 PNG，卷闸门落下、街角冷清暂停营业 | 1 张，必需 | 0，建议人工绘制或基于外景改画关门状态 | 0，可AI辅助草图 | `EndingView.cs` 现复用 `title_bg.png` |
| 支线一雪景球特写 CG | 1280×720 PNG，暖灯下雪景球在柜架间大雪纷飞 | 1 张，可选 | 0，建议人工绘制 | 0，可AI辅助构图 | 对应 [sq1_day6.md](../data/dialogues_md/sq1_day6.md) |
| 支线二茶与书特写 CG | 1280×720 PNG，杜子隐桌头剩着小半瓶酒、清茶旁摊开长篇小说 | 1 张，可选 | 0，建议人工绘制 | 0，可AI辅助构图 | 对应 [sq2_du_day5.md](../data/dialogues_md/sq2_du_day5.md) |
| 旧仓库场景 `warehouse_bg` | 1280×720 PNG，落灰老木架、旧纸箱与手电光斑 | 1 张，暂缓 | 0，暂缓 | 0，可AI初版 | 旧仓库扩展及 `IAfterHoursActivity` 实装时补齐 |

### 2.2 角色基础立绘（现有 35 张 PNG：剧情角色 2 张剪影占位 + 纪仪（纪叔） `t1_older` 4 张手绘 + 纪秋兰 `t1_son` 1 张手绘 + 杜子隐 `t2` 6 张手绘 + 丰菜甲 `t3` 6 张手绘 + 秦相守 `t4` 5 张手绘 + 林望洋 `t5` 6 张手绘 + 普通顾客 5 张手绘）

现有立绘现状：
1. 普通顾客与剧情立绘现状：5 张普通顾客立绘、支线一纪仪（纪叔，`t1_older_*` 4 张）与纪秋兰（`t1_son` 1 张）、支线二杜子隐（`t2_*` 6 张）、支线三丰菜甲（`t3_*` 6 张）、支线四秦相守（`t4_*` 5 张）及支线五林望洋（`t5_*` 6 张）均已采用赛璐璐平涂手绘风；其余 2 张主线角色立绘（王婶、张叔）现为 600×800 RGBA 简单人物剪影占位，待画师按统一画风绘制正式立绘。
2. 局部微调备注：`npc_male_002.png` 已修复顶部发尖裁边并补足上边距，偏年轻热血的背心与创可贴造型若需更贴近 90 年代乡镇质感可后续微调。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 纪仪（纪叔） `t1_older` | 600×800 RGBA，支线一核心角色，种菜的老人 | 4 张差分，必需 | 已产出 4 张 | 0 | `assets/sprites/characters/` 根目录（`neutral` / `serious` / `smile` / `somber`） |
| 纪秋兰 `t1_son` | 600×800 RGBA，支线一，纪仪之子 | 1 张，必需 | 已产出 1 张 | 0 | [t1_son.png](../assets/sprites/characters/t1_son.png) |
| 杜子隐 `t2` | 600×800 RGBA，支线二核心角色，买酒与戒酒的常客 | 6 张差分，必需 | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录（`ashamed` / `curious` / `nervous` / `neutral` / `somber` / `warm`） |
| 丰菜甲 `t3` | 600×800 RGBA，支线三，来买棒棒糖的小朋友（基础态 `t3_neutral.png`，另配 5 张表情差分见 2.3） | 1 张，必需 | 已产出 1 张 | 0 | [t3_neutral.png](../assets/sprites/characters/t3_neutral.png)，全套 6 张手绘差分均在 `assets/sprites/characters/` 根目录 |
| 秦相守 `t4` | 600×800 RGBA，支线四，小镇画师与木头玩具爱好者 | 5 张差分，必需 | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录（`smile` / `nervous` / `neutral` / `serious` / `surprised`） |
| 林望洋 `t5` | 600×800 RGBA，支线五核心角色，镇上高中生（`customer_linan`，6 张手绘差分） | 6 张差分，必需 | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录（`neutral` / `smile` / `nervous` / `somber` / `serious` / `surprised`） |
| 王婶 `town_aunt` | 600×800 RGBA，邻街主妇，主线第1日与第15日剧情角色 | 1 张，必需 | 0，待画师绘制正式立绘 | 0 | [town_aunt.png](../assets/sprites/characters/town_aunt.png)，简单人物剪影占位 |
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
| 纪仪（纪叔） 差分 | 600×800 RGBA，`t1_older_neutral.png`、`t1_older_serious.png`、`t1_older_smile.png`、`t1_older_somber.png` | 4 张，必需（已计入 2.2） | 已产出 4 张 | 0 | `assets/sprites/characters/` 根目录，支线一 1～5 阶段已逐句选配 |
| 纪秋兰 立绘 | 600×800 RGBA，`t1_son.png`（可选增补 `somber` / `warm` 差分） | 1 张，必需（已计入 2.2） | 已产出 1 张 | 0 | [t1_son.png](../assets/sprites/characters/t1_son.png)，支线一 6～7 阶段使用 |
| 杜子隐 差分 | 600×800 RGBA，`t2_ashamed.png`、`t2_curious.png`、`t2_nervous.png`、`t2_neutral.png`、`t2_somber.png`、`t2_warm.png` | 6 张，必需（已计入 2.2） | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录，支线二 5 阶段已逐句选配 |
| 丰菜甲 表情差分 | 600×800 RGBA，`t3_smile.png`、`t3_nervous.png`、`t3_somber.png`、`t3_serious.png`、`t3_surprised.png`（配合基础态 `t3_neutral.png` 共 6 张） | 5 张，必需 | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录，4 次来访已逐句选配 |
| 王婶 表情差分 | 600×800 RGBA，`town_aunt_smile.png`（`warm` 可复用基础图） | 1 张，推荐 | 0，建议人工改画 | 0，不建议纯AI | 主线第1日与第15日共 8 节点 |
| 张叔 表情差分 | 600×800 RGBA，`town_uncle_smile.png`（`warm` 可复用基础图） | 1 张，推荐 | 0，建议人工改画 | 0，不建议纯AI | 主线第9日中盘 4 节点 |
| 秦相守 差分 | 600×800 RGBA，`t4_smile.png`、`t4_nervous.png`、`t4_neutral.png`、`t4_serious.png`、`t4_surprised.png` | 5 张，必需（已计入 2.2） | 已产出 5 张 | 0 | `assets/sprites/characters/` 根目录，7 阶段支线已逐句选配 |
| 林望洋 差分 | 600×800 RGBA，`t5_neutral.png`、`t5_smile.png`、`t5_nervous.png`、`t5_somber.png`、`t5_serious.png`、`t5_surprised.png` | 6 张，必需（已计入 2.2） | 已产出 6 张 | 0 | `assets/sprites/characters/` 根目录，5 阶段支线已逐句选配 |
| 主角李霏 人设/头像 | 600×800 或 256×256 RGBA，老店主孙子，用于结局 CG 设定参考、手记页或对话头像 | 1 张，推荐 | 0，建议人工设计 | 0，可AI辅助前期造型参考 | 柜台为第一人称视角，但结局 CG 必须有固定形象 |
| 爷爷李霖 人设/头像 | 600×800 或 256×256 RGBA，老店主，用于结局 CG 设定参考 | 1 张，推荐 | 0，建议人工设计 | 0，可AI辅助前期造型参考 | 贯穿 15 天代班叙事与第15日庆生归来，目前无形象素材 |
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
| 店墙留念物（2件） | 256×256 RGBA PNG，雪景球、丰菜甲的作文 | 2 个，必需 | 0，重要情感道具，建议人工绘制独立图标 | 已产出占位 | `memorial_snow_globe` 暂复用 [memorial_teacup.png](../assets/sprites/items/memorial_teacup.png)，`simin_essay` 暂复用 [comic_book.png](../assets/sprites/items/comic_book.png) |
| 暂缓扩展物品（旧仓库扩展） | 256×256 RGBA，遗落旧物件、旧相片等 | 3 个，暂缓 | 0，暂缓 | 0，可AI先出初版 | 随旧仓库扩展实装时补充 |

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

仓库已内置 **24 个交互与经营音效（SFX）WAV** 并完成 [Sfx.cs](../src/Godot/Sfx.cs)（12 路优先级音声池、冷却防抖、音高微扰、启动预加载与 SFX 总线映射）；背景音乐（BGM）与环境底噪（Ambience）当前仍为 **0**，后续接入 BGM 时可扩展独立 `BgmManager` 负责淡入淡出与循环切换。

### 3.1 背景音乐（BGM）

建议规格：OGG Vorbis，44.1 kHz 立体声，-14 LUFS 统一响度，首尾无缝循环。风格基调为 1990 年代小镇温情日常，以原声木吉他、温暖钢琴、口琴、柔和弦乐或轻手风琴为主，避开现代电音音色。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 标题主旋律 `bgm_title` | 60~90 秒循环，黄昏老街温暖怀旧，建立全作核心动机 | 1 首，必需 | 0，强烈建议人工编曲定调 | 0，可AI先出风格小样 | 用于标题界面 `TitleView` |
| 晨间备货曲 `bgm_morning` | 60~90 秒循环，清晨宁静、轻快克制，适合晨间整理与迎客准备 | 1 首，必需 | 0，建议人工编曲或对AI底稿做循环剪辑 | 0，可AI生成初版 | 用于 `GamePhase.MorningBriefing` |
| 日常营业曲 `bgm_shop_daily` | 90~120 秒循环，耐听平稳、市井烟火气，主游玩循环曲 | 1 首，必需 | 0，建议人工编曲与无缝循环母带处理 | 0，可AI生成初版 | 全程播放时间最长，忌旋律抢戏或循环断点生硬 |
| 温情剧情曲 `bgm_story_warm` | 60~90 秒循环，温暖舒缓，用于喝茶叙旧、重拾生活、传承对话 | 1 首，必需 | 0，建议人工编曲 | 0，可AI生成初版 | 用于纪仪日常、杜子隐戒酒、丰菜甲赠送作文、秦相守与林望洋支线、第15日主线 |
| 感伤剧情曲 `bgm_story_somber` | 60~90 秒循环，低沉克制，不过度煽情 | 1 首，必需 | 0，建议人工编曲 | 0，可AI生成初版 | 用于纪仪离世报丧、杜子隐饮酒吐露心事 |
| 打烊结算曲 `bgm_evening` | 45~60 秒循环，夜灯下对账与写手记，安静收心 | 1 首，推荐 | 0，可人工做日常曲的慢速钢琴变奏 | 0，可AI生成初版 | 用于 `GamePhase.ClosingSettlement` |
| 圆满结局曲 `bgm_ending_good` | 60~90 秒，标题主旋律的完整变奏升华，爷孙灯火照常 | 1 首，必需 | 0，强烈建议人工编曲，与标题曲动机呼应 | 0，AI难以稳定复用同一主旋律动机 | 用于 `GamePhase.GoodEnding` |
| 破产结局曲 `bgm_ending_bankruptcy` | 30~45 秒短曲，落寞停歇，拉下卷闸门的遗憾感 | 1 首，推荐 | 0，建议人工编曲 | 0，可AI生成初版 | 用于 `GamePhase.Bankruptcy` |
| 旧仓库搜寻曲 `bgm_warehouse` | 60 秒循环，尘封安静、怀旧探索感 | 1 首，暂缓 | 0，暂缓 | 0，可AI生成初版 | 随旧仓库扩展实装 |

### 3.2 环境底噪（Ambience）

建议规格：OGG Vorbis，30~60 秒无缝循环，低音量叠加在 BGM 之下。

| 资产项 | 规格与用途 | 需要 | 人工产出 | AI产出 | 现状路径与备注 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 清晨老街底噪 `amb_morning_town` | 30~60 秒循环，零星鸟鸣、远处自行车铃与街坊早市余音 | 1 条，推荐 | 0，人工采录或整理 CC0 实录音效库拼接 | 0，可AI生成或用实录库 | 叠在 `MorningBriefing` |
| 午后店内底噪 `amb_shop_afternoon` | 30~60 秒循环，老屋木静谧底噪、挂钟缓慢滴答、偶有街声 | 1 条，推荐 | 0，人工实录/音效库混音 | 0，可AI生成或用实录库 | 叠在 `CustomerServe` |
| 秋夜风声与虫鸣 `amb_night_autumn` | 30~60 秒循环，轻风与弱秋虫声 | 1 条，推荐 | 0，人工实录/音效库混音 | 0，可AI生成或用实录库 | 叠在 `ClosingSettlement` 与深秋夜色氛围中 |

### 3.3 交互与剧情音效（SFX）

已接入 **24 个 44.1 kHz / 16-bit 单声道 WAV**（位于 `assets/audio/sfx/`，21 个采用 Kenney.nl / Wikimedia Commons / `code4fukui/sound-cc0` 的 CC0/Public Domain 实录拟音经统一母带整理，3 个为纯原声钢琴和弦提示，许可来源见 [LICENSE.txt](../assets/audio/sfx/LICENSE.txt)，已通过 [verify_sfx.py](../tools/verify_sfx.py) 无削波/零直流/起止零爆音质检与 Godot 冒烟加载校验）。

| 资产项 | 规格与用途 | 现状路径与备注 |
| :--- | :--- | :--- |
| 售出成交 `trade_sell` | 1.18s，Wikimedia Public Domain 机械收银机「ka-CHING!」原声 | [trade_sell.wav](../assets/audio/sfx/trade_sell.wav)，`TradeSold` 与正向 `CashAdjusted` |
| 收购付款 `trade_buy` | 0.41s，Kenney 实录木台落物 + 付钱硬币声 | [trade_buy.wav](../assets/audio/sfx/trade_buy.wav)，`TradeBought` 与负向 `CashAdjusted` |
| 婉拒 / 弃物 `trade_decline` | 0.24s，Kenney 实录柔和双轻搁声 | [trade_decline.wav](../assets/audio/sfx/trade_decline.wav)，`TradeDeclined`、`ItemDiscarded`、删档 |
| 硬币试音 `coin` | 0.72s，Kenney 实录金属硬币碰撞声 | [coin.wav](../assets/audio/sfx/coin.wav)，设置页主音量/音效滑块实时试听 |
| 留念物入柜 `memorial_gain` | 1.40s，纯净原声大九和弦琶音 | [memorial_gain.wav](../assets/audio/sfx/memorial_gain.wav)，`MemorialAcquired` 与 `Milestone` |
| 拾取物品 `item_pick` | 0.13s，Kenney 实录轻巧台面拾起声 | [item_pick.wav](../assets/audio/sfx/item_pick.wav)，`StorageBoard` 拖起/取消拖拽 |
| 放置物品 `item_place` | 0.33s，Kenney 实录实木台面落物声 | [item_place.wav](../assets/audio/sfx/item_place.wav)，`StorageBoard` 放置、`ItemAcquired`/`ItemDelivered` |
| 旋转物品 `item_rotate` | 0.15s，Kenney 实录硬物干脆旋动声 | [item_rotate.wav](../assets/audio/sfx/item_rotate.wav)，`StorageBoard` 按 `R` 键旋转 |
| 不可用轻叩 `ui_invalid` | 0.36s，Kenney 实录闷木双轻叩 | [ui_invalid.wav](../assets/audio/sfx/ui_invalid.wav)，格位被占与 `Warning` 通知 |
| 开门营业 `shutter_open` | 1.11s，Kenney 实录木门开启 + CC0 迎客铜铃 | [shutter_open.wav](../assets/audio/sfx/shutter_open.wav)，晨间点击 `开门` |
| 打烊关门 `shutter_close` | 0.55s，Kenney 实录木门关闭 + 金属落闩 | [shutter_close.wav](../assets/audio/sfx/shutter_close.wav)，傍晚点击 `打烊` |
| 夜晚结束 `day_end` | 0.37s，CC0 实录电木拉绳开关声 | [day_end.wav](../assets/audio/sfx/day_end.wav)，夜晚点击 `结束一天` / `迎接归来` |
| 顾客进门 `door_enter` | 0.77s，Kenney 实录布帘轻拂 + CC0 铜质门铃 | [door_enter.wav](../assets/audio/sfx/door_enter.wav)，营业期切换新访客登场 |
| 顾客离开 `door_leave` | 0.70s，Kenney 实录木地板远去两步 + 布帘轻合 | [door_leave.wav](../assets/audio/sfx/door_leave.wav)，送客客套话最后一句结束 |
| 盖章确认 `stamp` | 0.58s，Kenney 实录厚重木章/账本压纸声 | [stamp.wav](../assets/audio/sfx/stamp.wav)，手动存档与派发委托（含剧情内派发） |
| 委托到货 `commission_arrive` | 0.61s，Kenney 实录木台双敲门 + 货包落地 | [commission_arrive.wav](../assets/audio/sfx/commission_arrive.wav)，`CommissionClaimed`（今晨送达与手动领取） |
| 打烊核账 `settlement_tally` | 0.59s，Kenney 实录筹码连拨（似算盘）+ 合厚账本 | [settlement_tally.wav](../assets/audio/sfx/settlement_tally.wav)，进入打烊结算弹窗 |
| 翻纸 / 切页 `paper` | 0.41s，Kenney 实录纸页翻动原声 | [paper.wav](../assets/audio/sfx/paper.wav)，打开设置/工作台/存档页、切页签、展开结局抽屉 |
| 封面翻书 / 读档 `book_flip` | 0.15s，Kenney 实录打开厚书原声 | [book_flip.wav](../assets/audio/sfx/book_flip.wav)，标题页开书动画与游戏内读档 |
| 按钮点击 `ui_click` | 0.10s，Kenney UI Audio 清脆轻点击 | [ui_click.wav](../assets/audio/sfx/ui_click.wav)，通用设置/存档/弹窗关闭与选项切换 |
| 二次确认武装 `ui_arm` | 0.16s，Kenney UI Audio 机械开关卡扣声 | [ui_arm.wav](../assets/audio/sfx/ui_arm.wav)，拒绝/派发/覆盖/读取/删除/返回标题/退出一次点击武装 |
| 对话翻句 `dialogue_advance` | 0.28s，Kenney 实录极柔纸页轻点 | [dialogue_advance.wav](../assets/audio/sfx/dialogue_advance.wav)，点击/空格推进剧情或送客对话（不含逐字打字音） |
| 圆满结局和弦 `ending_good` | 1.88s，纯净原声大九和弦渐弱 | [ending_good.wav](../assets/audio/sfx/ending_good.wav)，进入第 15 日圆满结局 |
| 破产结局落幕 `ending_bankruptcy` | 1.35s，Kenney 实录轻关木门 + 克制小调和弦 | [ending_bankruptcy.wav](../assets/audio/sfx/ending_bankruptcy.wav)，进入资金断裂结局 |
| 剧情细节音（可选） | 倒热茶 `sfx_tea_pour`、收音机调频 `sfx_radio_tune` | 待后续剧情音频脚本标签扩展时补充 |

---

## 四、推进优先级

1. **第一批（补齐核心缺口与情绪穿帮）**
   - 接入音频管理器并补齐 **6 首必需 BGM + 14 个必需 SFX**。
   - 打包 **1 套开源可商用中文字体**与**应用图标**。
   - 由画师补齐王婶（`town_aunt`）、张叔（`town_uncle`）2 位主线角色的正式立绘，并为 `vegetables`、`memorial_snow_globe`、`baijiu`、`novel_book`、`lollipop`、`simin_essay` 补齐独立物品图标。
   - 人工绘制 **2 张结局 CG**（圆满结局爷孙泡茶、破产结局落卷闸门）。

2. **第二批（完善演出与交互实体感）**
   - 补齐纪仪（纪叔）、纪秋兰、王婶、张叔等其余剧情差分，统一 19 个物品图标描边与细节精修，并按需为棒棒糖与丰菜甲的作文补充独立物品图标。
   - 替换 `MorningCounterView.cs` 中代码绘制的前景木台面、折叠报纸与来信信封，补上 2 张店内晨间/夜灯背景及 3 条环境底噪。
   - 待游戏正式定名后，人工重做 `shop_sign` 招牌字与宣传封面。

3. **第三批（余力增强与暂缓项）**
   - 主角李霏/爷爷李霖独立头像、三位委托手艺人头像、支线特写 CG、UI 纸木九宫格与红泥印章、剧情细节音效。
   - 旧仓库背景、旧物扩展图标与仓库 BGM 待 `IAfterHoursActivity` 正式立项后补充。
