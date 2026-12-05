# 守望小铺 (Shopkeeper) 整体架构说明

本文档对应 [IDEA.md](IDEA.md) 的工程落地结构，基于 Godot 4.7.2 Mono 与 C# (.NET 8)。文案替换与 Markdown 对话语法详见 [DIALOGUE_GUIDE.md](DIALOGUE_GUIDE.md)，美术与音频资产需求及现状盘点见 [ASSET_LIST.md](ASSET_LIST.md)。

## 分层架构

依赖方向单向流动：`Presentation (src/Godot) -> Core (src/Core) -> Data (data/*.json)`；工具链 `tools/Shopkeeper.Cli` 复用 `src/Core` 完成剧本转换与校验。

- `src/Core/` (`Shopkeeper.Core`): 纯 C# 领域逻辑层，不依赖 `Godot`，包含单日 5×3 时序矩阵状态机（`DayPeriod`: `Morning`/`Forenoon`/`Afternoon`/`Closing`/`Night` × `PhaseMoment`: `Before`/`During`/`After`，全 15 格无限制可执行剧情）与变更位掩码 `GameSession` / `SessionChangeKind`、固定价经济与 `6×5` 实例网格库存 `EconomySystem`（支持货柜/柜台与 `PendingDeliveryItemIds` 满仓溢出统一丢弃接口 `DiscardOwnedEntry` / `DiscardPendingDeliveryItem` / `DiscardItemById`）、连续台面占地与旋转碰撞求解器 `StorageLayout` / `StoragePlacement`（6×5 货柜与 3×3 柜台，按实例键稳定绑定坐标并兼容旧序号键继承；留念物独立存于 `MemorialItems` 且仅可在货柜展示、不占交易柜台）、库存统计兼容视图 `LegacyStockView`、集中式剧情处理器 `StoryProcessor`（统一 `timing: { period, moment }` 落位、时间触发与前置锁、AST 条件求值 `StoryConditionEvaluator`、槽位触发、解锁、跨天时序与里程碑）、对外委托 `CommissionSystem`（单日限制 3、每类委托限制 1，剧情脚本触发的夜间委托不占日间配额）、按上下午配额拆分与按需逐位择客排程 `CustomerScheduler.PickNextVisitor` / `PickStoryEventForSlot` + 可配置确定性库存感知调度器 `InventoryEncounterDirector`（含统一在途库存/账龄与 `StorageLayout.AnalyzeCapacity` 空间快照、持久化买卖抽牌袋、死区响应曲线 DDA、有界 `AdaptationFactor`、两阶段 Smart Drop 过滤与多因子效用重排、状态化软/硬保底及非持久化决策归因追踪）、对话运行器 `NarrativeRunner`、Markdown 对话转换与静态校验 `DialogueMarkdown` / `GameDataValidator`、v5 多槽位存档 `SaveManager` / `SaveSlotStore`、`GameSettings`（已移除幽灵 `AutoSpeed` 配置并兼容旧存档 JSON 忽略未知字段），以及夜晚打烊后扩展点 `IAfterHoursActivity`。`PressAndMailSystem` 及 `papers.json`/`mails.json` 作为存档兼容空壳保留但不在前端暴露。
- `data/`: 策划与文案配置（`config.json` 含 `6×5` 仓储尺寸、15 天周期、初始资金 ¥150、每日水电 ¥28 与首日初始库存、`items.json` 共 23 件物品并定义多格占地与独立图标路径、委托配方 `commissions.json`、顾客池与买卖寒暄模板 `customers.json`、结局 `endings.json`、主角手记 `narrative_texts.json`、剧情排程 `schedule.json`（全量接入 `timing: { period, moment }` 矩阵）、剧情弧、保底与里程碑规则 `story_rules.json`、32 份运行时对话 `dialogues/*.json` 与可编辑剧本源 `dialogues_md/*.md`；`sq1`～`sq5` 五条支线的排程、委托与结局条目均已启用）。发布包通过 `DataLoader` 优先加载 `.pck` 内置 `res://data` 基线，再按优先级叠加执行目录同级 `data/`（macOS 支持 `.app` 同级 `data/`）、`user://data` 或环境变量 `SHOPKEEPER_DATA_DIR`，支持部分文件免编译热覆盖。
- `src/Godot/` + `scenes/Main.tscn` (`Shopkeeper`): Godot 表现层与运行期资源管线：
  - **主题、字体与资源**：`ShopTheme` 与 `ShopClock` 全量接入 `assets/fonts/` 内置思源字体（`SourceHanSerifCN-Regular.otf` 用于叙事/书封/手记/刻木时钟，`SourceHanSansCN-Regular/Medium.otf` 用于 HUD/按钮/账目数字，零 `SystemFont` 依赖）；`AssetCatalog` 与 `DataLoader` 针对开发直读与导出 `.pck`（`OS.HasFeature("standalone")` 优先 `ResourceLoader`）双路径做了完整适配；`WoodSurface`、`PaperInkLine`、`TornPaperTooltip`、`ItemDetailCard`、`ShopIcons` 提供统一木质/撕纸手绘表现。
  - **音频系统**：`BgmPlayer` 驱动 `assets/audio/bgm/` 4 轨无缝循环音频（`bgm_day` / `bgm_night` / `ambience_day` / `ambience_night`，WAV 源文件经 Godot 原生 QOA `compress/mode=2` + `edit/loop_mode=2` 压缩至 2.39 MB 打包），支持双轨真并行交叉淡入淡出、同曲情绪原地渐变防重播、`Title`/`Day`/`Night`/`Somber`/`GoodEnding`/`QuietNight` 六档氛围与剧情轻度 ducking；`Sfx` 驱动 24 个 44.1 kHz 实录拟音 WAV 的 12 路优先级音声池；`GameSettingsService` 注册并控制 `Master`/`BGM`/`SFX` 总线。
  - **界面与流程**：`GameRoot`（含 0.38s 场景淡入衔接）、书本主菜单 `TitleView`、木质商店界面 `ShopView`（拆分为 `Views/Shop/ShopView.{Hud,Shelf,Trade,Dialogue}.cs`，配 `StorageBoard` 承载 6×5 货柜与 3×3 柜台拖放及 `R` 键旋转、0.55s 昼/昏/夜光照平滑过渡、3 行对话自适应安全阀、物品详情卡两击弃置 + 拖拽底缘弃置区以化解满仓溢出）、统一撕纸材质的弹窗 `OverlaysView`（`Commissions`/`Backlog`/`Settlement`，已移除旧工作台顶部 4 切换栏及 `Inventory`/`Ledger` 页）、撕纸手绘 `SettingsView`、深漆暖灯舞台 `SaveLoadView` 与 `EndingView`（已清理历史废弃的 6 个旧 UI 控件与无入口 `Auto/Skip`），以及仅编入 `Debug` 构建的冒烟与截图回归框架 `src/Godot/Debug/`（`Release`/`ExportRelease` 自动排除）。
- `tools/Shopkeeper.Cli/` 与 `tools/`: 统一命令行工具（`import` / `export` / `check`）、跨平台启动构建脚本 `tools/dev.py`、声学与 `.import`/图标门禁校验脚本 `tools/verify_sfx.py`（目录已配置 `.gdignore`，避免 Godot 索引非游戏脚本）。
- `tests/Shopkeeper.Core.Tests/`: xUnit 纯 C# 单元测试、连续网格布局与溢出丢弃测试、文案配置引用完整性校验、存档/设置兼容测试与 15 天多策略盲玩遥测仿真测试（目录已配置 `.gdignore`）。

## 常用验证、文案导表与导出发布命令

推荐使用根目录跨平台脚本 `run.sh`（macOS / Linux）或 `run.bat`（Windows）：

```bash
# 一键转换 Markdown 对话 -> 编译 C# -> 启动游戏窗口
./run.sh          # Windows: .\run.bat

# 仅导入转换 Markdown 对话 / 反向导出 / 静态引用校验
./run.sh md       # Windows: .\run.bat md
./run.sh export-md
./run.sh check

# 运行纯 C# 单元测试与 15 天经济/支线仿真
./run.sh test     # Windows: .\run.bat test

# 声学质量（24 SFX + 4 BGM/环境音无缝循环与混音平衡）、全量 .import 与应用图标校验
python3 tools/verify_sfx.py

# Release 编译校验（排除 src/Godot/Debug/）
dotnet build Shopkeeper.csproj -c Release --nologo

# 运行本地 Godot Runtime 无头冒烟回归测试（Debug）
./run.sh smoke    # Windows: .\run.bat smoke
```

## 跨平台打包与导出说明

- 仓库提供受版本控制的导出模板 [export_presets.cfg.template](export_presets.cfg.template)（覆盖 macOS / Windows Desktop / Linux）。本地打包前执行 `cp docs/export_presets.cfg.template export_presets.cfg`（`export_presets.cfg` 已在 `.gitignore` 中忽略）并安装对应 Godot 4.7.2 .NET 导出模板。
- **关键配置**：导出预设已显式设置 `include_filter="data/*.json,data/dialogues/*.json"` 与 `exclude_filter="tests/*,tools/*,docs/*,runtime/*"`，确保 `.pck` 完整打入策划/剧情 JSON 数据且排除测试与工具目录；应用图标已在 `project.godot` 配置为 `config/icon="res://assets/icon.png"`。
- **无头导入提示**：若在空 `.godot/imported/` 环境下执行 `godot --headless --import`，请先按 `tools/dev.py` 注入 `DOTNET_ROOT` 与 `PATH`；Godot 4.7.2 冷导入大尺寸 OTF 偶发并发崩溃时，复跑一次 `--import` 即可顺利完成。
