# 守望小铺 (Shopkeeper) 整体架构说明

本文档对应 [IDEA.md](IDEA.md) 的工程落地结构，基于 Godot 4.7.2 Mono 与 C# (.NET 8)。文案替换与 Markdown 对话语法详见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)，美术与音频资产需求及现状盘点见 [ASSET_LIST.md](ASSET_LIST.md)。

## 分层架构

依赖方向单向流动：`Presentation (src/Godot) -> Core (src/Core) -> Data (data/*.json)`；工具链 `tools/Shopkeeper.Cli` 复用 `src/Core` 完成剧本转换与校验。

- `src/Core/` (`Shopkeeper.Core`): 纯 C# 领域逻辑层，不依赖 `Godot`，包含单日 5×3 时序矩阵状态机（`DayPeriod`: `Morning`/`Forenoon`/`Afternoon`/`Closing`/`Night` × `PhaseMoment`: `Before`/`During`/`After`，全 15 格无限制可执行剧情）与变更位掩码 `GameSession` / `SessionChangeKind`、固定价经济与 `6×8` 实例网格库存 `EconomySystem`、连续台面占地与旋转碰撞求解器 `StorageLayout` / `StoragePlacement`（6×8 货柜与 12×3 柜台，按实例键稳定绑定坐标并兼容旧序号键继承；留念物独立存于 `MemorialItems` 且仅可在货柜展示、不占交易柜台）、库存统计兼容视图 `LegacyStockView`、集中式剧情处理器 `StoryProcessor`（统一 `timing: { period, moment }` 落位、时间触发与前置锁、AST 条件求值 `StoryConditionEvaluator`、槽位触发、解锁、跨天时序与里程碑）、对外委托 `CommissionSystem`、按上下午配额拆分与按需逐位择客排程 `CustomerScheduler.PickNextVisitor` / `PickStoryEventForSlot`、对话运行器 `NarrativeRunner`、Markdown 对话转换与静态校验 `DialogueMarkdown` / `GameDataValidator`、v5 多槽位存档 `SaveManager` / `SaveSlotStore`，以及夜晚打烊后扩展点 `IAfterHoursActivity`。当前版本已暂时停用 `PressAndMailSystem` 每日晨间报纸与信件投递逻辑。
- `data/`: 策划与文案配置（`config.json` 含 `6×8` 仓储尺寸与首日初始 `radio_parts`、`baijiu` 库存、`items.json` 以 `gridWidth` / `gridHeight` 定义物品多格占地、委托配方 `commissions.json`、顾客池与买卖寒暄模板 `customers.json`、结局 `endings.json`、主角手记 `narrative_texts.json`、剧情排程 `schedule.json`（全量接入 `timing: { period, moment }` 矩阵，兼容旧 `atClosing: true` 等价 `Closing.Before`）、剧情弧、保底与里程碑规则 `story_rules.json`、运行时对话 `dialogues/*.json` 与可编辑剧本源 `dialogues_md/*.md`；晨间报纸与信箱功能仍暂时停用，`sq1`～`sq5` 五条支线的排程、委托与结局条目均已启用）。发布包支持通过执行目录同级 `data/`、`user://data` 或环境变量 `SHOPKEEPER_DATA_DIR` 免编译热覆盖任意配置或 `.md`/`.json` 对话。
- `src/Godot/` + `scenes/Main.tscn` (`Shopkeeper`): Godot 表现层，包含 `GameRoot`、`ShopTheme`、`WoodSurface`、`PaperInkLine`、`TornPaperTooltip`、`ShopClock`、`GameSettingsService`、`GameSaveService`、书本主菜单 `TitleView`、木质商店界面 `ShopView`（拆分为 `Views/Shop/ShopView.{Hud,Shelf,Trade,Dialogue}.cs` 按 `SessionChangeKind` 局部刷新，配 `StorageBoard` 承载 6×8 货柜与 12×3 柜台拖放及 `R` 键旋转，晨间准备完成后自动调用 `OpenShopForToday` 直接迎客，暂时移除报纸与信箱入口）、`OverlaysView`、撕纸手绘 `SettingsView`、`SaveLoadView`、`EndingView`，以及仅编入 `Debug` 构建的冒烟与截图测试框架 `src/Godot/Debug/`（`Release`/`ExportRelease` 排除）。
- `tools/Shopkeeper.Cli/`: 统一命令行工具（`import` / `export` / `check`），由 `tools/dev.py` 调度完成 Markdown 对话导表与跨表静态校验。
- `tests/Shopkeeper.Core.Tests/`: xUnit 纯 C# 单元测试、连续网格布局与回滚测试、文案配置引用完整性校验与 20 天自动化通关仿真测试。

## 常用验证与文案导表命令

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

# 运行本地 Godot Runtime 无头冒烟回归测试（Debug）
./run.sh smoke    # Windows: .\run.bat smoke
```
