# 文案配置与 Markdown 对话语法速览

本文档说明《守望小铺》全部文字素材的存放位置、Markdown 对话剧本编写语法、变量占位符规则，以及跨平台一键转换启动流程。

---

## 1. 文字素材文件地图

所有文案与数值均集中在 `data/` 目录下，修改文字无需改动 C# 代码：

| 内容类别 | 文件路径 | 说明 |
| :--- | :--- | :--- |
| **对话剧本（可编辑源）** | `data/dialogues_md/*.md` | 推荐编辑此目录下的 Markdown 文件，通过脚本自动编译为 JSON |
| **对话节点图（运行时）** | `data/dialogues/*.json` | 游戏运行时读取的 JSON 节点图（由 `import` 自动生成） |
| **剧情排程与双触发器** | `data/schedule.json` | 统一配置时间触发器（`time`：天数/槽位/冷却/跨天延迟）与前置锁（`lock`：解锁/Flag/继承变量/已完成事件/来信/话题/库存）；支持 `atClosing: true` 打烊后事件与 `daysAfterEvent` 精确跨天触发（`0` 为当天） |
| **剧情弧与常驻/保底规则** | `data/story_rules.json` | 声明各主支线弧（`arcs`）、常驻特殊访客（`recurringVisits`）、任务物品出现/保护指令（`itemDirectives`）与主角心境里程碑 |
| **顾客信息与日常寒暄** | `data/customers.json` | 角色姓名、身份、立绘 Key、常客问候语，以及普通顾客买卖台词模板 |
| **结局与支线后日谈** | `data/endings.json` | 破产结局、20 天期满主段落、`sq1`～`sq5` 各支线结局判词 |
| **打烊手记与里程碑提示** | `data/narrative_texts.json` | 主角 0～3 阶段每晚打烊手记、阿明收藏里程碑提示、默认寒暄与兜底镇报 |
| **每日《青山镇报》** | `data/papers.json` | 第 1～20 日头条、副标题、正文与解锁的闲聊话题 `topicTags` |
| **来信与附件** | `data/mails.json` | 每日信件标题、寄件人、正文（支持 `\n` 换行）与随信附赠物品 |
| **物品名称与描述** | `data/items.json` | 店内商品与留念物的名称、平涂图标路径（`iconPath`）、进售价、物品说明，以及 `storyTradeOnly: true`（仅剧情交付、排除出普通买卖池） |
| **对外委托说明** | `data/commissions.json` | 委托标题、手艺人称呼、原料工费与委托描述 |

---

## 2. 跨平台一键转换、编译与启动

项目根目录提供 `run.sh`（macOS / Linux）与 `run.bat`（Windows CMD / PowerShell），底层统一调用 `tools/dev.py` 自动探测 `.NET 8` 与 `./runtime/` 下的 Godot 引擎：

```bash
# macOS / Linux                         # Windows (PowerShell / CMD)
./run.sh                                .\run.bat            # 一键：转换 Markdown -> 编译 C# -> 启动游戏窗口
./run.sh md                             .\run.bat md         # 仅将 data/dialogues_md/*.md 转换为 JSON 并校验引用
./run.sh export-md                      .\run.bat export-md  # 将 data/dialogues/*.json 反向导出为 Markdown
./run.sh check                          .\run.bat check      # 校验语法、MD/JSON 同步状态与全表物品/节点 ID
./run.sh build                          .\run.bat build      # 转换 Markdown + 编译 Shopkeeper.csproj
./run.sh test                           .\run.bat test       # 转换校验 + 运行全部单元测试与 20 天通关仿真
./run.sh smoke                          .\run.bat smoke      # 转换 + 编译 + 运行 Godot 无头冒烟回归测试
./run.sh editor                         .\run.bat editor     # 转换 + 编译 + 打开 Godot 编辑器
./run.sh run --no-build                 .\run.bat run --no-build # 仅转换文案并直接启动游戏（跳过 C# 编译）
```

> 可选环境变量：`GODOT_BIN` 指定自定义 Godot 可执行文件路径；`DOTNET_BIN` 指定自定义 `dotnet` 路径；`SHOPKEEPER_DATA_DIR` 指定外部热覆盖数据目录。

---

## 3. Markdown 对话剧本语法 (`data/dialogues_md/*.md`)

### 3.1 完整示例

```markdown
<!-- 单行 HTML 注释可随时写入策划备注，不会进入游戏 -->
---
id: sq1_oldman_regular
entry: start
---

## start
- speaker: 周老伯
- portrait: oldman
- expression: warm
- enter: AddFlagCounter sq1_oldman_visits 1, SetFlag sq1_visit_1 1, AdvanceQuest sq1 1

小老板，双数日我照例来转一圈。（老人摸出磨得发亮的黄铜怀表对了对时辰。）家里翻出本旧小人书想换点零钱，顺道也想买盒甜嘴奶糖。

### Choices
- [按固定价收下老伯带来的旧连环画] -> bought
  - requireMinCash: 14
  - do: AdjustCash -14, GivePlayerItem comic_book 1, RecordNeighborHelp 1
- [卖给老伯一盒铁盒奶糖] -> sold
  - requireItem: milk_candy
  - do: TakePlayerItem milk_candy 1, AdjustCash +19, RecordNeighborHelp 1
- [先请老伯拉条凳子歇脚喝茶，下次再换] -> chat_only
  - do: RecordNeighborHelp 1

## bought
- speaker: 周老伯
- portrait: oldman
- expression: smile
- next: farewell

好孩子，你爸从前收东西也是这么爽快。

## farewell
- speaker: 阿林
- portrait: oldman
- expression: warm

（周老伯笑着揣好零钱，慢悠悠跨出门槛。）
```

### 3.2 文件头（Frontmatter）

位于文件顶部 `---` 之间：
- `id`（必填）：对话唯一 ID，需与文件名 `<id>.md` 及 `schedule.json` 中的 `dialogueId` 一致。
- `entry`（选填，默认 `start`）：进入对话时的起始节点 ID。
- `route`（选填，可写多行）：条件入口路由 `<条件表达式> -> <节点ID>`（如 `route: var:sq3_route==cash -> cash_entry`），命中第一条时直接从对应节点进入。

### 3.3 节点定义 (`## <节点ID>`)

每个二级标题 `## <节点ID>` 开启一个对话节点，紧跟在标题下方的列表项为节点属性（均可选填）：

| 属性键 | 含义 | 说明 |
| :--- | :--- | :--- |
| `- speaker:` | 说话人名称 | 填 `阿林` 时姓名牌自动按主角金色高亮；留空或整段正文以全角括号包裹时作为旁白处理 |
| `- portrait:` | 立绘资源键 | 须以小写字母开头，后接小写字母、数字或下划线，须匹配 `customers.json` 中的基础键（如 `oldman`、`neighbor_li`、`poor_zhou`、`reader_chen`、`collector`、`oldman_son`、`town_aunt`、`town_uncle`、`npc_child_001`、`npc_female_001`、`npc_female_002`、`npc_male_001`、`npc_male_002`），或以 `<基础键>_` 开头的形态变体键（如 `neighbor_li_recovered`） |
| `- expression:` | 表情标记 | 默认 `neutral`，仅允许规范标准值：`neutral`、`warm`、`smile`、`tired`、`somber`、`grateful`、`hopeful`、`nervous`、`ashamed`、`excited`、`curious`、`serious`、`surprised`（写错会在 `check` / `md` 校验时报错） |
| `- enter:` | 进节点动作 | 首次进入该节点时立即执行的动作列表，多个动作以英文逗号 `,` 分隔 |
| `- branch:` | 条件自动跳转 | 可写多行，格式 `<条件表达式> -> <节点ID>`；无选项节点推进时按顺序匹配第一条，否则走 `- next:` |
| `- next:` | 线性跳转节点 | 无分支选项且未命中 `- branch:` 时跳转的目标节点 ID；不填且无 `### Choices` 表示结束本次接待 |

**立绘差分自动匹配与回退规则**：
- 游戏会按以下顺序在 `assets/sprites/characters/` 及 `<portrait>/` 子目录中查找贴图（找不到自动回退，不会报缺失图）：
  1. `<portrait>_<expression>.png`（例如 `oldman_son_somber.png`、`neighbor_li_recovered_smile.png`）
  2. `<portrait>.png` 与 `<portrait>_neutral.png`（同一角色缺失某个表情时优先回退到自身中性立绘，不会误切到其他角色）
  3. `<顾客基础portraitKey>_<expression>.png`（仅当 `portrait` 为形态变体且未找到变体贴图时，例如 `neighbor_li_smile.png`）
  4. `<顾客基础portraitKey>.png` 与 `<顾客基础portraitKey>_neutral.png`（例如 `neighbor_li.png`）
- 同一角色在连续节点中仅切换 `expression` 时，立绘会原地换图，不会重复触发角色入场位移动画。
- 节点属性区如出现未知字段（如把 `expression` 误写为 `expr`），解析器会直接报错，避免元数据误显示为台词正文。

**正文排版规则**：
- 属性列表下方空一行即可直接书写台词正文，支持多行自然换行。
- **纯旁白规则**：若整段正文以全角括号 `（...）` 包裹（如 `（小周低着头快步钻出布帘。）`），UI 会自动隐藏左上角姓名牌、去外层括号并以旁白样式渲染，历史记录自动归为 `旁白`。

### 3.4 分支选项 (`### Choices`)

节点正文下方添加 `### Choices` 即可声明玩家分支：
- **带跳转选项**：`- [选项显示文本] -> 目标节点ID`
- **直接结束接待的选项**：`- [选项显示文本]`（省略 `-> 目标节点ID`）
- **选项文本提示**：无需在选项文字末尾手写 `（花 ¥14）`——UI 会自动根据 `AdjustCash` 金额与 `StartCommission` 工费在选项右侧生成 `+¥19` / `-¥14` 金额标签，并在缺钱、缺原料或委托不可发起时自动置灰且标注原因（如 `需现金 ¥14`、`无现货`）。

每个选项下方缩进两个空格可配置前置条件与执行动作：

| 缩进属性键 | 示例 | 作用 |
| :--- | :--- | :--- |
| `requireFlags` | `requireFlags: sq2_met, collector_sales_count>=3` | 必须满足全部 Flag 才显示该选项（支持 `>=`、`<=`、`==`、`!=`、`>`、`<`、`!`） |
| `forbidFlags` | `forbidFlags: sq2_got_radio` | 任一 Flag 已激活时隐藏该选项 |
| `requireVars` | `requireVars: sq3_route=cash` | 要求继承/全局剧情变量等于指定值才显示 |
| `requireEvents` | `requireEvents: sq3_thief_incident` | 要求前置排程事件已完成才显示 |
| `forbidEvents` | `forbidEvents: sq3_thief_followup` | 任一事件已完成时隐藏 |
| `requireUnlocked` | `requireUnlocked: secret_clue` | 要求指定解锁键已解锁才显示 |
| `requireItem` | `requireItem: working_radio` | 要求库存持有该物品；不足时选项显示但置灰不可点 |
| `requireCategory` | `requireCategory: Collectible` | 要求库存中有对应类别的可售现货（`Daily` / `Food` / `Appliance` / `Collectible` / `Material` / `Memorial` / `Misc`） |
| `requireMinCash` | `requireMinCash: 14` | 最低现金门槛（若 `do:` 中含负向 `AdjustCash`，系统也会自动校验不低于支出额） |
| `do` | `do: TakePlayerItem milk_candy 1, AdjustCash +19` | 选中该项后按顺序执行的动作列表，逗号分隔 |

### 3.5 动作指令速查表 (`enter:` 与 `do:` 通用)

| 动作类型 | 语法格式 | 示例 | 效果说明 |
| :--- | :--- | :--- | :--- |
| `SetFlag` | `SetFlag <Flag名> [数值=1]` | `SetFlag sq2_got_radio 1` | 设置剧情标记或赋值 |
| `ClearFlag` | `ClearFlag <Flag名>` | `ClearFlag temp_flag` | 清除指定剧情标记 |
| `AddFlagCounter` | `AddFlagCounter <Flag名> <增量>` | `AddFlagCounter sq5_chats 1` | 累加计数型 Flag（可用于结局统计或 `>=N` 判断） |
| `GivePlayerItem` | `GivePlayerItem <物品ID> [数量=1]` | `GivePlayerItem comic_book 1` | 向玩家货架添加物品并弹出提示 |
| `TakePlayerItem` | `TakePlayerItem <物品ID> [数量=1]` | `TakePlayerItem working_radio 1` | 从玩家货架扣除物品（自动开启库存校验） |
| `GiveMemorial` | `GiveMemorial <留念物ID>` | `GiveMemorial memorial_teacup` | 将 `isMemorial: true` 的留念物陈列到店墙与结局栏 |
| `AdjustCash` | `AdjustCash <正负整数>` | `AdjustCash -14` / `AdjustCash +95` | 增减玩家现金并记入当日账本其他往来 |
| `UnlockCommission` | `UnlockCommission <配方ID>` | `UnlockCommission comm_fix_radio` | 解锁 `unlockedByDefault: false` 的委托配方 |
| `StartCommission` | `StartCommission <配方ID>` | `StartCommission comm_cloth_shoes` | 在对话中直接发起委托（自动校验并扣除工费与原料，到期后交付成品） |
| `UnlockStory` | `UnlockStory <事件或信件ID>` | `UnlockStory mail_sq3_zhou_strict_day12` | 解锁带 `requiresUnlock: true` 的剧情事件、信件、委托或自定义解锁键 |
| `SetStoryVar` | `SetStoryVar <键> <值>` | `SetStoryVar sq3_route cash` | 写入可跨天继承的字符串分支状态（支持 `var:键==值` 判断与 `{var:键}` 模板插值） |
| `ClearStoryVar` | `ClearStoryVar <键>` | `ClearStoryVar temp_route` | 清除指定剧情变量 |
| `CompleteEvent` | `CompleteEvent <事件ID>` | `CompleteEvent sq3_thief_incident` | 直接标记指定排程事件已完成 |
| `AdvanceQuest` | `AdvanceQuest <支线ID> <阶段号>` | `AdvanceQuest sq2 2` | 更新支线进度阶段记录 |
| `SetSonPerspective` | `SetSonPerspective <0~3>` | `SetSonPerspective 2` | 提升主角心境阶段（只升不降，影响每晚打烊手记） |
| `RecordNeighborHelp` | `RecordNeighborHelp [次数=1]` | `RecordNeighborHelp 2` | 增加邻里帮衬计数（累积后自动推动主角心境成长） |

---

## 4. 变量占位符与包外热替换

### 4.1 文本占位符

- **`data/endings.json` 与 `data/narrative_texts.json`** 支持以下动态占位符：
  - `{day}`：当前天数（如 `8`）
  - `{cash}`：带人民币符号的结余金额（如 `¥328`、`-¥12`）
  - `{total_trades}`：累计成交笔数
  - `{memorial_count}`：店墙留念物数量
  - `{neighbor_help_count}`：累计邻里帮衬次数
  - `{son_perspective}`：主角当前心境阶段（`0`～`3`）
  - `{<任意Flag名>}`：读取任意计数 Flag 的当前整数值（如 `{collector_sales_count}`、`{sq5_chats}`）
- **`data/customers.json`** 中的 `buyGreetingTemplates` / `sellGreetingTemplates` 支持：
  - `{item}`：本次求购或出售的物品名称
  - `{price}`：本次固定售价或收购价数字

### 4.2 导出包免编译热覆盖顺序

游戏启动时按以下优先级从低到高增量合并数据（只需放置修改过的单个 `.json` 或 `dialogues/*.md` 文件即可覆盖内置同名配置）：

1. 内置资源包 `res://data`
2. 游戏可执行文件同级目录 `./data`（macOS 导出包同时支持 `Shopkeeper.app` 同级 `./data`）
3. 用户存档目录 `user://data`
4. 环境变量 `SHOPKEEPER_DATA_DIR` 指定的目录
