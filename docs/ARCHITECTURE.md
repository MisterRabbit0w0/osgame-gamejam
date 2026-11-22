# 守望小铺 (Shopkeeper) 整体架构说明

本文档对应 [IDEA.md](IDEA.md) 的工程落地结构，基于 Godot 4.7.2 Mono 与 C# (.NET 8)。

## 分层架构

依赖方向单向流动：`Presentation (src/Godot) -> Core (src/Core) -> Data (data/*.json)`。

- `src/Core/` (`Shopkeeper.Core`): 纯 C# 领域逻辑层，不依赖 `Godot`，包含单日状态机 `GameSession`、固定价经济与库存 `EconomySystem`、对外委托 `CommissionSystem`、报刊邮件 `PressAndMailSystem`、客流排程 `CustomerScheduler`、对话与支线运行器 `NarrativeRunner`、存档 `SaveManager`，以及旧仓库扩展点 `IAfterHoursActivity`。
- `data/`: 策划配置 JSON（物品、委托配方、每日报纸、信件、顾客池、剧情排程与 `dialogues/` 对话节点图）。
- `src/Godot/` + `scenes/Main.tscn` (`Shopkeeper`): Godot 表现层，包含 `GameRoot`、`ShopTheme`、`TitleView`、`ShopView`、`OverlaysView`、`EndingView`。
- `tests/Shopkeeper.Core.Tests/`: xUnit 纯 C# 单元测试与 20 天自动化通关仿真测试。

## 常用验证命令

```powershell
# 运行纯 C# 单元测试与 20 天经济/支线仿真
dotnet test Shopkeeper.sln

# 构建 Godot C# 主工程
dotnet build Shopkeeper.csproj

# 使用本地 runtime 无头冒烟测试
.\runtime\Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . -- --smoke-test

# 使用本地 runtime 启动完整游戏窗口
.\runtime\Godot_v4.7.2-stable_mono_win64.exe --path .
```
