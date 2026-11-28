# 守望小铺 (Shopkeeper) 整体架构说明

本文档对应 [IDEA.md](IDEA.md) 的工程落地结构，基于 Godot 4.7.2 Mono 与 C# (.NET 8)。文案替换与 Markdown 对话语法详见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)，美术与音频资产需求及现状盘点见 [ASSET_LIST.md](ASSET_LIST.md)。

## 分层架构

依赖方向单向流动：`Presentation (src/Godot) -> Core (src/Core) -> Data (data/*.json)`；工具链 `tools/Shopkeeper.Cli` 复用 `src/Core` 完成剧本转换与校验。

- `src/Core/` (`Shopkeeper.Core`): 纯 C# 领域逻辑层，不依赖 `Godot`，包含单日状态机与变更位掩码 `GameSession` / `SessionChangeKind`、固定价经济与网格库存 `EconomySystem`、集中式剧情处理器 `StoryProcessor`（统一时间触发与前置锁、AST 条件求值 `StoryConditionEvaluator`、槽位触发、解锁、跨天时序与里程碑）、对外委托 `CommissionSystem`、报刊邮件 `PressAndMailSystem`、按需逐位择客排程 `CustomerScheduler.PickNextVisitor`、对话运行器 `NarrativeRunner`、Markdown 对话转换与静态校验 `DialogueMarkdown` / `GameDataValidator`、v5 多槽位存档 `SaveManager` / `SaveSlotStore`，以及打烊后扩展点 `IAfterHoursActivity`。
- `data/`: 策划与文案配置（物品、委托配方、每日报纸、信件、顾客池与买卖寒暄模板、结局 `endings.json`、主角手记 `narrative_texts.json`、剧情排程 `schedule.json`、剧情弧、保底与里程碑规则 `story_rules.json`、运行时对话 `dialogues/*.json` 与可编辑剧本源 `dialogues_md/*.md`）。发布包支持通过执行目录同级 `data/`、`user://data` 或环境变量 `SHOPKEEPER_DATA_DIR` 免编译热覆盖任意配置或 `.md`/`.json` 对话。
- `src/Godot/` + `scenes/Main.tscn` (`Shopkeeper`): Godot 表现层，包含 `GameRoot`、`ShopTheme`、`GameSettingsService`、`GameSaveService`、`TitleView`、`ShopView`（拆分为 `Views/Shop/ShopView.{Hud,Shelf,Trade,Dialogue}.cs` 按 `SessionChangeKind` 局部刷新）、`OverlaysView`、`SettingsView`、`SaveLoadView`、`EndingView`，以及仅编入 `Debug` 构建的冒烟与截图测试框架 `src/Godot/Debug/`（`Release`/`ExportRelease` 排除）。
- `tools/Shopkeeper.Cli/`: 统一命令行工具（`import` / `export` / `check`），由 `tools/dev.py` 调度完成 Markdown 对话导表与跨表静态校验。
- `tests/Shopkeeper.Core.Tests/`: xUnit 纯 C# 单元测试、文案配置引用完整性校验与 20 天自动化通关仿真测试。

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
