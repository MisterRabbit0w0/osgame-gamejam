# 美术与音乐资产清单

本清单依据 [IDEA.md](IDEA.md)、`data/` 全部策划与 32 份 Markdown 对话剧本、`src/Godot/` 表现层代码以及磁盘真实资产盘点同步而成。

当前仓库内已有 **72 个 PNG 图像文件**（场景背景 2 张、角色立绘与表情差分 35 张、物品平涂图标 23 个、前景柜台道具 2 张、主菜单书本组件 8 张、UI 提示角标 1 张、应用图标 1 张）、**3 个内置商用开源中文字体 OTF**（思源宋体 Regular + 思源黑体 Regular/Medium，共 27.8 MB，已全量接入 `ShopTheme`/`ShopClock` 替代 `SystemFont`）、**4 条无缝循环 BGM/环境音 WAV**（22.05 kHz / 16-bit Stereo，经 Godot 原生 QOA `compress/mode=2` + `edit/loop_mode=2` 导入后 `.pck` 仅占 2.39 MB，由 [BgmPlayer.cs](../src/Godot/BgmPlayer.cs) 驱动）以及 **24 个交互与经营音效 SFX WAV**（44.1 kHz / 16-bit Mono，共 1.25 MB，来源于 Kenney / Wikimedia / `code4fukui/sound-cc0` CC0/PD 实录拟音 + 3 个纯净原声和弦，见 [LICENSE.txt](../assets/audio/sfx/LICENSE.txt)，由 [Sfx.cs](../src/Godot/Sfx.cs) 的 12 路优先级音声池驱动）。全部 103 项媒体与字体资产均已配齐 Godot `.import` 元数据并通过 [verify_sfx.py](../tools/verify_sfx.py) 自动化门禁校验。

项目现状约定：
- **物品图标已 100% 独立补齐**：`data/items.json` 全部 23 件物品（含 `lollipop`、`simin_essay`、`vegetables`、`memorial_snow_globe`、`baijiu`、`novel_book`）均具备独立 256×256 RGBA 透明底 PNG，已清理历史遗留孤儿图标（`memorial_pocket_watch`、`memorial_teacup`）及停用字标（`shop_sign`、`newspaper_masthead`）。
- **角色立绘画风口径交由画师统一**：33 张角色立绘已采用赛璐璐平涂手绘（5 张普通顾客 + 4 张纪仪 `t1_older` + 1 张纪秋兰 `t1_son` + 6 张杜子隐 `t2` + 6 张丰菜甲 `t3` + 5 张秦相守 `t4` + 6 张林望洋 `t5`），仅余 2 张主线配角立绘（王婶 `town_aunt`、张叔 `town_uncle`）现为 600×800 RGBA 剪影占位，待画师按统一画风出图替换。
- **立绘差分已对接剧本字段**：代码按 `<portrait>_<expression>.png` -> `<portrait>.png` -> `<基础portrait>_<expression>.png` -> `<基础portrait>.png` 顺序自动加载并安全回退（规则见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)）。
- **应用图标已配置**：[icon.png](../assets/icon.png)（256×256 RGBA，基于现有煤油灯与暖胡桃木框合成）已接入 `project.godot` 的 `config/icon="res://assets/icon.png"`。

表格列说明：
- **需要**：正式完整版的需求数量与优先级。分四档：`必需`（主流程完整闭环）、`推荐`（显著提升情绪与质感）、`可选`（余力增强）、`暂缓`（后续扩展预留项）。
- **人工产出**：标明仓库中已由人工绘制/采集整理的数量，并附注缺口项建议。
- **AI产出**：标明仓库中已由 AI 辅助生成的数量，以及缺口项是否适合用 AI 辅助。

---

## 一、总览汇总

| 资产大类 | 仓库现状（磁盘实测） | 正式完整版目标 | 人工产出（现状） | AI / 程序产出（现状） | 剩余可选/完整版缺口 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 场景背景与结局插画 | **2 张** PNG | 9 张（含暂缓 1） | 0 张 | 2 张（`shop_bg`、`title_bg`） | 7 张（晨/暮背景、结局与支线 CG、旧仓库） |
| 角色立绘与表情差分 | **35 张** PNG | 43 张 | 33 张（普通顾客 5 + 支线 28） | 0（2 张剪影占位：`town_aunt`/`town_uncle`） | 8 张（王婶/张叔正式立绘与差分、纪秋兰差分、主角/爷爷/手艺人头像） |
| 物品平涂图标 | **23 个** PNG | 26 个（含暂缓 3） | 0 个 | 23 个（覆盖 `items.json` 全部 23 件） | 3 个（旧仓库暂缓扩展） |
| 前景道具、书本菜单、字体与图标 | **12 张 PNG + 3 个 OTF** | 完整闭环已就绪 | 3 套思源 OTF（SIL OFL） | 8 张书本菜单 + 2 张柜台道具 + 1 张委托提示角标 + 1 张应用图标 | 宣传封面、印章/指针等可选增强项 |
| 背景音乐 BGM | **2 首** WAV（QOA 循环） | 9 首（含暂缓 1） | 0 首 | 2 首（`bgm_day`、`bgm_night`，配 6 档情绪混音） | 7 首（如需专属标题/感伤/结局/旧仓库独立编曲） |
| 环境音 Ambience | **2 条** WAV（QOA 循环） | 3 条 | 0 条 | 2 条（`ambience_day`、`ambience_night`） | 1 条（如需独立清晨早市底噪） |
| 交互与剧情音效 SFX | **24 个** WAV | 24 个 | 21 个（CC0/PD 实录拟音）+ 3 个原声和弦 | 0 | 0（核心交互全覆盖） |
| **合计（磁盘可导入资产）** | **103 项（72 PNG + 3 OTF + 28 WAV）** | — | **57 项（含字体/立绘/SFX）** | **46 项（背景/道具/物品/图标/BGM）** | — |

---

## 二、美术与包装资产清单

### 2.1 场景背景与剧情插画（现有 2 张 PNG）

| 资产项 | 规格与用途 | 优先级 | 现状路径与备注 |
| :--- | :--- | :--- | :--- |
| 标题外景 `title_bg` | 1280×720 PNG，黄昏街角小铺外景 | 必需 | [title_bg.png](../assets/sprites/backgrounds/title_bg.png)，现用于 `Bankruptcy` 破产结局背景 |
| 店内主场景 `shop_bg` | 1280×720 PNG，柜台后视角，日常营业主背景 | 必需 | [shop_bg.png](../assets/sprites/backgrounds/shop_bg.png)，配合 `ShopView` 0.55s 晨/昼/暮光照过渡与 `GoodEnding` 暖灯背景 |
| 店内场景晨间版 / 夜灯打烊版 | 1280×720 PNG | 推荐（缺口） | 现由 `shop_bg` + 代码光照渐变实现，后续可由画师重绘专属受光版 |
| 圆满结局 CG `ending_good_cg` | 1280×720 PNG，第 15 日爷孙暖灯泡茶 | 推荐（缺口） | `EndingView.cs` 现用 `shop_bg` + 局部吊灯暖光演出，建议人工绘制终稿 |
| 破产结局 CG `ending_bankruptcy_cg` | 1280×720 PNG，卷闸门落下街角冷清 | 推荐（缺口） | `EndingView.cs` 现用 `title_bg` 暗调演出，建议人工绘制关门状态 |
| 支线一雪景球 / 支线二茶与书特写 CG | 1280×720 PNG | 可选（缺口） | 对应 `sq1_day6.md` 与 `sq2_du_day5.md` |
| 旧仓库场景 `warehouse_bg` | 1280×720 PNG | 暂缓 | 随 `IAfterHoursActivity` 扩展立项时补齐 |

### 2.2 角色立绘与表情差分（现有 35 张 PNG：33 张手绘 + 2 张剪影占位）

| 资产项 | 规格与用途 | 现状数量 | 现状路径与备注 |
| :--- | :--- | :--- | :--- |
| 纪仪（纪叔） `t1_older` | 600×800 RGBA，支线一核心角色 | 4 张（手绘） | `assets/sprites/characters/t1_older_{neutral,serious,smile,somber}.png` |
| 纪秋兰 `t1_son` | 600×800 RGBA，支线一，纪仪之子 | 1 张（手绘） | [t1_son.png](../assets/sprites/characters/t1_son.png)（可选由画师增补 `somber`/`warm` 差分） |
| 杜子隐 `t2` | 600×800 RGBA，支线二核心角色 | 6 张（手绘） | `assets/sprites/characters/t2_{ashamed,curious,nervous,neutral,somber,warm}.png` |
| 丰菜甲 `t3` | 600×800 RGBA，支线三核心角色 | 6 张（手绘） | `assets/sprites/characters/t3_{nervous,neutral,serious,smile,somber,surprised}.png` |
| 秦相守 `t4` | 600×800 RGBA，支线四核心角色 | 5 张（手绘） | `assets/sprites/characters/t4_{nervous,neutral,serious,smile,surprised}.png` |
| 林望洋 `t5` | 600×800 RGBA，支线五核心角色 | 6 张（手绘） | `assets/sprites/characters/t5_{nervous,neutral,serious,smile,somber,surprised}.png` |
| 普通顾客 5 人 | 600×800 RGBA，小梅/林老师/刘嫂/周师傅/阿强 | 5 张（手绘） | `npc_child_001.png`、`npc_female_001/002.png`、`npc_male_001/002.png` |
| 王婶 `town_aunt` / 张叔 `town_uncle` | 600×800 RGBA，主线剧情角色 | 2 张（剪影占位） | [town_aunt.png](../assets/sprites/characters/town_aunt.png)、[town_uncle.png](../assets/sprites/characters/town_uncle.png)，待画师补正式立绘与 `smile` 差分 |
| 主角李霏 / 爷爷李霖 / 三位委托手艺人头像 | 600×800 或 128×128 RGBA | 0（缺口） | 推荐/可选，用于结局 CG 设定或委托列表增强 |

### 2.3 物品平涂图标（现有 23 个 PNG，100% 独立覆盖 `data/items.json`）

全部 23 个图标均为 256×256 RGBA 透明底 PNG 且统一开启 `mipmaps/generate=true`：

| 分类 | 数量 | 文件列表（位于 `assets/sprites/items/`） |
| :--- | :--- | :--- |
| 日用类（Daily） | 4 | `enamel_mug.png`、`thermos.png`、`kerosene_lamp.png`、`cloth_shoes.png` |
| 食品类（Food） | 5 | `milk_candy.png`、`malted_milk.png`、`lollipop.png`、`vegetables.png`、`baijiu.png` |
| 电器类（Appliance） | 2 | `flashlight.png`、`working_radio.png` |
| 收藏类（Collectible） | 7 | `comic_book.png`、`tin_frog.png`、`stamp_album.png`、`wooden_toy.png`、`rubiks_cube.png`、`encyclopedia.png`、`novel_book.png` |
| 原材料类（Material） | 3 | `broken_radio.png`、`radio_parts.png`、`cloth_bundle.png` |
| 留念物类（Memorial） | 2 | `memorial_snow_globe.png`、`simin_essay.png` |

### 2.4 前景道具、主菜单组件、字体与应用包装

| 资产项 | 规格与用途 | 现状路径与备注 |
| :--- | :--- | :--- |
| 柜台两侧前景道具 | 320×240 RGBA PNG（2 张），算盘/账本/包裹与牛皮纸/印章/糖罐 | [counter_props_left.png](../assets/sprites/counter/counter_props_left.png)、[counter_props_right.png](../assets/sprites/counter/counter_props_right.png)，已接入 `ShopView.Trade.cs` |
| 主菜单书本组件 | 8 张 PNG，书桌、书脊、3 枚书签与 3 帧翻页 | `assets/sprites/main_menu_book/{desk,book_body,bookmark_1..3,book_flip_1..3}.png`，已接入 `TitleView.cs` |
| 内置商用中文字体 | 3 个 OTF（SIL OFL 1.1），共 27.8 MB | [SourceHanSerifCN-Regular.otf](../assets/fonts/SourceHanSerifCN-Regular.otf)（叙事/书封/手记/时钟）、[SourceHanSansCN-Regular.otf](../assets/fonts/SourceHanSansCN-Regular.otf) & [SourceHanSansCN-Medium.otf](../assets/fonts/SourceHanSansCN-Medium.otf)（HUD/按钮/账目数字），许可证见同目录 `SourceHan*-LICENSE.txt` |
| 委托栏感叹号角标 `commission_alert` | 128×256 RGBA PNG（开启 `mipmaps/generate=true`），手绘朱红独立感叹号 | [commission_alert.png](../assets/sprites/ui/commission_alert.png)，已接入 `ShopView.Hud.cs` 替代旧 6×6 红点 |
| 应用图标 `config/icon` | 256×256 RGBA PNG，暖胡桃木铜边煤油灯徽章 | [icon.png](../assets/icon.png)，已配置在 `project.godot` (`config/icon="res://assets/icon.png"`) 及 [export_presets.cfg.template](export_presets.cfg.template) |
| 宣传封面 / 平台缩略图 | 16:9 封面与商店横幅 | 待正式游戏名定稿后由人工构图排版 |

---

## 三、音乐与音效资产清单

### 3.1 背景音乐与环境底噪（现有 4 条 WAV，已全量接入 `BgmPlayer.cs`）

全部 4 条资产为 22.05 kHz / 16-bit Stereo PCM WAV（共 11.54 MB），经母带响度校准（0 削波、DC = `0.000000`、零接缝爆音）并配置 Godot 原生 QOA 压缩导入（`compress/mode=2`、`edit/loop_mode=2` Forward 循环，`.pck` 打包体积仅 **2.39 MB**，压缩率 -79.3%），已纳入 [verify_sfx.py](../tools/verify_sfx.py) 自动化质检：

| 资产项 | 规格与实测母带参数 | 打包体积 (QOA) | 驱动与用途 |
| :--- | :--- | :--- | :--- |
| 日间营业曲 `bgm_day` | 49.23s（16 小节 @ 78 BPM），Peak `-1.8 dBFS`，LUFS `-16.50`，接缝跳变 `0.00168` | 857 KB | [bgm_day.wav](../assets/audio/bgm/bgm_day.wav)，用于 `BgmMood.Day`（上午/午后日常营业） |
| 夜间暖灯曲 `bgm_night` | 48.00s（16 小节 @ 80 BPM），Peak `-1.5 dBFS`，LUFS `-16.80`，接缝跳变 `0.00049` | 835 KB | [bgm_night.wav](../assets/audio/bgm/bgm_night.wav)，通过分档音量驱动 `Title` / `Night` / `Somber`（`sq1_day6`、`sq2_du_day3`）/ `GoodEnding` / `QuietNight`（破产） |
| 日间店内环境音 `ambience_day` | 20.00s（1.000s 挂钟滴答 + 远鸟），Peak `-5.2 dBFS`，LUFS `-23.97`，接缝跳变 `0.00024` | 348 KB | [ambience_day.wav](../assets/audio/bgm/ambience_day.wav)，叠于 `Day` 之下（80% 总线混音差 11.0 dB） |
| 夜间店内环境音 `ambience_night` | 20.00s（1.000s 挂钟滴答 + 秋虫），Peak `-4.1 dBFS`，LUFS `-23.95`，接缝跳变 `0.00055` | 348 KB | [ambience_night.wav](../assets/audio/bgm/ambience_night.wav)，叠于 `Title` / `Night` / `Somber` / `GoodEnding` / `QuietNight` 之下 |

> 后续完整版如需进一步丰富乐曲数量，可由作曲师按相同母带规范（BGM `-16.5 LUFS`、Peak `<= -1.5 dBFS`、零接缝爆音、`edit/loop_mode=2`）独立增补标题曲、感伤剧情曲与圆满结局变奏曲。

### 3.2 交互与剧情音效（SFX，现有 24 个 WAV）

已接入 **24 个 44.1 kHz / 16-bit 单声道 WAV**（位于 `assets/audio/sfx/`，共 1.25 MB；21 个采用 Kenney.nl / Wikimedia Commons / `code4fukui/sound-cc0` 的 CC0/Public Domain 实录拟音，3 个为纯原声钢琴和弦提示，来源见 [LICENSE.txt](../assets/audio/sfx/LICENSE.txt)），全部经 [verify_sfx.py](../tools/verify_sfx.py) 质检并在 [Sfx.cs](../src/Godot/Sfx.cs) 完成跨总线响度校准（含 `TradeSell` `-4.5 dB` 与 `DoorLeave` `-3.5 dB` 平衡）：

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
| 盖章确认 `stamp` | 0.58s，Kenney 实录厚重木章/账本压纸声 | [stamp.wav](../assets/audio/sfx/stamp.wav)，手动存档、快存与派发委托 |
| 委托到货 `commission_arrive` | 0.61s，Kenney 实录木台双敲门 + 货包落地 | [commission_arrive.wav](../assets/audio/sfx/commission_arrive.wav)，`CommissionClaimed` |
| 打烊核账 `settlement_tally` | 0.59s，Kenney 实录筹码连拨 + 合厚账本 | [settlement_tally.wav](../assets/audio/sfx/settlement_tally.wav)，进入打烊结算弹窗 |
| 翻纸 / 切页 `paper` | 0.41s，Kenney 实录纸页翻动原声 | [paper.wav](../assets/audio/sfx/paper.wav)，打开设置/工作台/存档页、切页签、展开结局抽屉 |
| 封面翻书 / 读档 `book_flip` | 0.15s，Kenney 实录打开厚书原声 | [book_flip.wav](../assets/audio/sfx/book_flip.wav)，标题页开书动画与游戏内读档 |
| 按钮点击 `ui_click` | 0.10s，Kenney UI Audio 清脆轻点击 | [ui_click.wav](../assets/audio/sfx/ui_click.wav)，通用弹窗关闭与选项切换 |
| 二次确认武装 `ui_arm` | 0.16s，Kenney UI Audio 机械开关卡扣声 | [ui_arm.wav](../assets/audio/sfx/ui_arm.wav)，拒绝/派发/丢弃/覆盖/读取/删除/返回标题/退出一次点击武装 |
| 对话翻句 `dialogue_advance` | 0.28s，Kenney 实录极柔纸页轻点 | [dialogue_advance.wav](../assets/audio/sfx/dialogue_advance.wav)，点击/空格推进剧情或送客对话 |
| 圆满结局和弦 `ending_good` | 1.88s，纯净原声大九和弦渐弱 | [ending_good.wav](../assets/audio/sfx/ending_good.wav)，进入第 15 日圆满结局 |
| 破产结局落幕 `ending_bankruptcy` | 1.35s，Kenney 实录轻关木门 + 克制小调和弦 | [ending_bankruptcy.wav](../assets/audio/sfx/ending_bankruptcy.wav)，进入资金断裂结局 |

---

## 四、后续美术与编曲增补建议（非当前发布阻塞项）

1. **画师收尾优先项**：为王婶（`town_aunt`）、张叔（`town_uncle`）绘制赛璐璐正式立绘以替换 2 张剪影占位；按需为纪秋兰补 `somber`/`warm` 差分及 2 张结局 CG。
2. **音乐与视觉锦上添花**：如需独立编曲，可补齐标题曲、感伤剧情曲与圆满结局变奏；游戏正式定名后补齐商店封面与平台宣传横幅。
3. **暂缓扩展项**：旧仓库背景、旧物扩展图标与仓库 BGM 待 `IAfterHoursActivity` 正式立项后补充。
