# 守望小铺 (Shopkeeper) 整体架构说明

本文档对应 [IDEA.md](IDEA.md) 的工程落地结构，基于 Godot 4.7.2 Mono 与 C# (.NET 8)。文案替换与 Markdown 对话语法详见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)，美术与音频资产需求及现状盘点见 [ASSET_LIST.md](ASSET_LIST.md)。

## 分层架构

依赖方向单向流动：`Presentation (src/Godot) -> Core (src/Core) -> Data (data/*.json)`。

- `src/Core/` (`Shopkeeper.Core`): 纯 C# 领域逻辑层，不依赖 `Godot`，包含单日状态机 `GameSession`、固定价经济与库存 `EconomySystem`、集中式剧情处理器 `StoryProcessor`（双触发器时间+前置锁、槽位触发、解锁与前置状态继承、跨天时序与旧存档迁移 `SaveStateMigrator`）、对外委托 `CommissionSystem`、报刊邮件 `PressAndMailSystem`、客流排程 `CustomerScheduler`、对话运行器 `NarrativeRunner`、Markdown 对话转换与静态校验 `DialogueMarkdown` / `GameDataValidator`、多槽位存档 `SaveManager` / `SaveSlotStore`，以及旧仓库扩展点 `IAfterHoursActivity`。
- `data/`: 策划与文案配置（物品、委托配方、每日报纸、信件、顾客池与买卖寒暄模板、结局 `endings.json`、主角手记与里程碑 `narrative_texts.json`、剧情排程 `schedule.json`、剧情弧与常驻/保底规则 `story_rules.json`、运行时对话 `dialogues/*.json` 与可编辑剧本源 `dialogues_md/*.md`）。发布包支持通过执行目录同级 `data/`、`user://data` 或环境变量 `SHOPKEEPER_DATA_DIR` 免编译热覆盖任意配置或 `.md`/`.json` 对话。
- `src/Godot/` + `scenes/Main.tscn` (`Shopkeeper`): Godot 表现层，包含 `GameRoot`、`ShopTheme`、`GameSettingsService`、`GameSaveService`、`TitleView`、`ShopView`、`OverlaysView`、`SettingsView`、`SaveLoadView`、`EndingView`。
- `tests/Shopkeeper.Core.Tests/`: xUnit 纯 C# 单元测试、文案配置引用完整性校验与 20 天自动化通关仿真测试。

## 常用验证与文案导表命令

远程仓储更新合入后，经济库存以 `WarehouseItems`、交易用 `CounterItem` 和 `PendingDeliveryItemIds` 为准；`LegacyStockView` 为保留的木质 UI 提供按物品 ID 统计的兼容视图，不另存一份库存。`StoragePlacements` 只保存 UI 上多物品柜台和柜子的摆放位置；成交通过 `GameSession` 的实例交易接口执行。旧库存字典的读取使用 `SaveManager.Deserialize` 迁移。

经营界面的连续收纳由 `StorageLayout`（Core 占地与碰撞判定）和 `StorageBoard`（Godot 木板绘制、拖放、R 键旋转）配合实现。`items.json` 的 `storageWidth` / `storageHeight` 定义物品占地，默认均为 1；同类物品按件摆放。`GameState.StoragePlacements` 保存区域、坐标和朝向，柜子固定为 6×8 格，柜台为 12×3 格，不滚动、不扩容。满仓阻止继续收购；旧存档或剧情奖励超量时保留经济库存，通过“待整理”入口查看，腾出空间后自动摆入。柜台右侧上下排列“交易”“拒绝”，替代对话框下方的交易条。顾客待收购物品锁定位置且不计入库存，点击“交易”成交后保留位置并解锁拖放；顾客求购时沿用原有库存交易逻辑。

每日准备结算完成后，表现层自动调用 `OpenShopForToday`，直接接待首位顾客；新游戏、次日和旧晨间存档都无需点击开门，晨间“存档”“开门迎客”按钮已移除。自动存档仍在开始接待前执行。晨间不再提供报纸和来信入口，阅读类覆盖层也停止开放。对话框固定为三行文字高度（不分页），不随文字长度或交易类型改变尺寸，并移除记录、自动、快进、隐藏和存档五个对话快捷按钮。

推荐使用根目录跨平台脚本 `run.sh`（macOS / Linux）或 `run.bat`（Windows）：

```bash
# 一键转换 Markdown 对话 -> 编译 C# -> 启动游戏窗口
./run.sh          # Windows: .\run.bat

# 仅导入转换 Markdown 对话 / 反向导出 / 静态引用校验
./run.sh md       # Windows: .\run.bat md
./run.sh export-md
./run.sh check

# 运行纯 C# 单元测试与 20 天经济/支线仿真
./run.sh test     # Windows: .\run.bat test

# 运行本地 Godot Runtime 无头冒烟回归测试
./run.sh smoke    # Windows: .\run.bat smoke
```
