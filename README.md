# HitINF

面向 **SCP: Secret Laboratory (LabAPI)** 的独立人体 11 区细分命中统计与公开事件库。

- 项目地址：<https://github.com/DNTOF/HitINF>
- 开源协议：[Apache-2.0](LICENSE)

## 核心特性

- **完全独立运行（单 DLL）**：不依附于任何外部业务插件，开箱即用。
- **人体 11 区解剖级细分统计**：在游戏原生粗分区（`head / body / limb`）基础上，结合细分区采集与几何回退策略，将人类枪械命中细分为 11 个标准部位：
  - `head`（头）、`chest`（胸）、`stomach`（腹）
  - `left_upper_arm`（左上臂）、`left_forearm`（左前臂）、`right_upper_arm`（右上臂）、`right_forearm`（右前臂）
  - `left_thigh`（左大腿）、`left_calf`（左小腿）、`right_thigh`（右大腿）、`right_calf`（右小腿）
- **多维度实时聚合与历史归档**：按全局汇总、玩家造成/承受、武器与最近命中环形缓冲区统计，并在回合结束自动归档有界历史快照。
- **面向第三方插件的公开 C# API 与事件库**：直接引用 `HitINF.dll` 即可订阅实时 11 区命中事件或读取强类型统计快照。
- **可选 SLDataAPI 反射桥接**：若同进程安装了 SLDataAPI 且配置开启 `sl_data_api_bridge_enabled`，会自动通过内置反射适配器注册只读与重置端点；未安装 SLDataAPI 时自动以纯独立模式运行。

## 安装与部署

1. 将编译产出的 `HitINF.dll`（以及服务器尚未提供时的 `Newtonsoft.Json.dll`）放入 LabAPI 插件目录（如 `LabAPI/plugins/global/`）。
2. 确保 LabAPI 依赖目录中具备 `0Harmony.dll`（如使用 Harmony 细分区采集）。
3. 启动服务器生成默认配置文件，按需调整容量上限、语言与细分区采集开关。

## 公开 C# API 与事件（第三方 LabAPI 插件集成）

第三方插件只需在编译期引用 `HitINF.dll`（`<Private>false</Private>`），即可通过 `HitINF.Api.HitInfApi` 读取强类型快照或订阅实时命中事件：

```csharp
using HitINF.Api;
using HitINF.Services;

// 1. 订阅实时 11 区命中事件（订阅方异常自动隔离）
HitInfApi.HitRecorded += ev =>
{
    string? fineZone = ev.Classification.FineZone; // 例如 "chest"、"left_forearm"、"head"
    // ev.Attacker, ev.Victim, ev.Weapon, ev.Damage, ev.Hint, ev.RecordedAtUtc
};

HitInfApi.RoundStatsArchived += ev =>
{
    // ev.Summary.TotalHits, ev.Summary.HeadshotRatePercent, ev.HistoryCount
};

// 2. 查询强类型统计快照
if (HitInfApi.IsAvailable)
{
    HitZoneSummarySnapshot? summary = HitInfApi.GetSummarySnapshot();
    PlayerHitStatsSnapshot? player = HitInfApi.GetPlayerSnapshot(playerId: 5);
    var weapons = HitInfApi.GetWeaponsSnapshot();
    var recent = HitInfApi.GetRecentHits(maxCount: 20);
}
```

主要公开接口位于 `HitINF.Api` 命名空间：

| 类型 / 成员 | 说明 |
| --- | --- |
| `HitInfApi` | 静态公开入口，提供状态/汇总/玩家/武器/最近命中强类型快照、纯逻辑分类与重置控制 |
| `IHitInfApi` | 抽象接口契约，便于依赖注入与无游戏环境单元测试 |
| `HitZoneSummarySnapshot` | 包含总命中、总伤害、爆头率、3 粗分区与 11 细分区的完整指标快照 |
| `PlayerHitStatsSnapshot` | 单个玩家当前回合的造成（`Dealt`）与承受（`Taken`）11 区命中统计 |
| `HitRecorded` | 单次 11 区命中事件，携带攻受双方、武器、伤害、分类结果与可选几何提示 |
| `RoundStatsArchived` / `StatsReset` | 回合归档与统计重置事件 |

### 后续扩展点：DisplayKit 11 区可视化绘制

HitINF 已在 `HitInfApi` / `IHitInfApi` 中预留了面向可视化插件的强类型数据契约与实时事件流：

- 后续可在独立扩展插件或模块中接入 **DisplayKit**，通过订阅 `HitInfApi.HitRecorded` 与查询 `HitInfApi.GetPlayerSnapshot(...)` / `GetSummarySnapshot()`，将 11 区命中高亮、受击分布或回合战报热力图直接绘制到游戏内界面。
- 当前仓库仅提供核心统计与公开事件库，不包含 DisplayKit 绘制实现。

## 可选 SLDataAPI 桥接

HitINF 不依附于 SLDataAPI。当服务器同时加载 SLDataAPI 且配置启用桥接时，内置反射桥接会自动以插件 ID `hitinf` 注册以下适配能力：

- 状态回调与只读查询路由：`status`、`stats`、`summary`
- 动作控制路由：`reset`

若未安装 SLDataAPI，桥接层自动降级为 `BridgeMode.Standalone`，不产生任何异常或额外依赖。

## 从源码构建与测试

构建时通过 MSBuild 属性指向本地 SCP:SL 专用服务器 `Managed` 目录与 LabAPI 依赖目录（严禁将游戏程序集提交至仓库）：

```bash
dotnet build HitINF/HitINF.csproj -c Release \
  -p:SCPSL_DIR="/path/to/SCPSL_Data/Managed" \
  -p:LABAPI_DIR="/path/to/LabAPI"

dotnet test tests/HitINF.Tests/HitINF.Tests.csproj -c Release
```

## 开源协议

本项目基于 [Apache License 2.0](LICENSE) 开源。
