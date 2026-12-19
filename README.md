# HitINF

面向 **SCP: Secret Laboratory (LabAPI)** 的独立人体 11 区解剖命中统计、游戏内 DisplayKit 11 区命中 HUD 与公开事件/接口插件。

- 项目地址：<https://github.com/DNTOF/HitINF>
- 作者：DNT_OF
- 开源协议：[Apache-2.0](LICENSE)

## 核心特性

- **完全独立运行（单 DLL）**：不依附于任何外部业务插件，开箱即用。
- **人体 11 区解剖级细分统计**：在游戏原生粗分区（`head / body / limb`）基础上，结合 Harmony 前置补丁采集（以及 SCP:SL 15.0 可选原生 `PlayerEvents.HitregApplyingDamage` 事件路径）与几何回退策略，将人类枪械命中细分为 11 个标准部位：
  - `head`（头）、`chest`（胸）、`stomach`（腹）
  - `left_upper_arm`（左上臂）、`left_forearm`（左前臂）、`right_upper_arm`（右上臂）、`right_forearm`（右前臂）
  - `left_thigh`（左大腿）、`left_calf`（左小腿）、`right_thigh`（右大腿）、`right_calf`（右小腿）
- **游戏内 DisplayKit 11 区命中 HUD（SCP:SL 15.0）**：在屏幕右下角透明悬浮渲染真实人体解剖轮廓的 11 区扫描线切片剪影，仅向造成命中的真实在线攻击者单播高亮展示。
- **多维度实时聚合与历史归档**：按全局汇总、玩家造成/承受、武器与最近命中环形缓冲区统计，并在回合结束自动归档有界历史快照。
- **面向第三方插件的公开 C# API 与事件库**：直接引用 `HitINF.dll` 即可订阅实时 11 区命中事件或读取强类型统计快照。
- **可选 SLDataAPI 反射桥接**：若同进程安装了 SLDataAPI 且配置开启 `sl_data_api_bridge_enabled`，会自动通过内置反射适配器注册只读与重置端点；未安装 SLDataAPI 时自动以纯独立模式运行。

## 安装与部署

1. 将编译产出的 `HitINF.dll`（以及服务器尚未提供时的 `Newtonsoft.Json.dll`）放入 LabAPI 插件目录（如 `LabAPI/plugins/global/`）。
2. 确保 LabAPI 依赖目录中具备 `0Harmony.dll`（如使用 Harmony 细分区采集）。
3. 启动服务器生成默认配置文件，按需调整容量上限、语言、细分区采集方式与 DisplayKit HUD 参数。

## 游戏内 DisplayKit 11 区命中 HUD

- **适用范围与可见性**：仅在 **SCP:SL 15.0** 构建（`SCPSL_DIR` 存在 `Northwood.SCPSL.dll` 时自动定义 `SCPSL15`）中编译启用；仅向造成有效人类枪械命中的真实在线攻击者**单播**显示，自动排除 Host、NPC、Dummy 与自伤，其他玩家不可见。
- **界面形态与 11 区真实人体剪影**：
  - 锚定于玩家屏幕**右下角**（预留底部边距避开游戏原生弹药与物品栏），完全透明悬浮，**无黑底卡片、无矩形外框**，整体尺寸克制。
  - 中部采用 **11 区真实人体扫描线切片剪影**（真实人体解剖轮廓），部位间保留清晰解剖分界间隙。
  - 按未命中、同目标此前命中、最新命中与最新爆头分级高亮；若当次命中回退至原生粗分区，则高亮该粗分区对应的部位组。
  - 顶部显示紧凑的单次命中信息（部位名 + 单次伤害），底部显示当前目标摘要（昵称、命中发数与累计伤害），文本带阴影描边适配明暗环境，并随 `language` 配置在 `zh-CN` / `en` 间切换。
- **触发、动画与计时逻辑**：
  - 开枪命中有效人类目标后触发，默认 **0.7 秒**平滑渐显（`EaseOutCubic` 缓动）；
  - 默认常亮持续 **5.0 秒**；
  - 到期后默认 **0.5 秒**线性渐隐消失，不瞬间消失；
  - **连续命中**：实时更新高亮部位、单次伤害与累计数据，并顺延重置常亮计时（渐显阶段连续命中不归零重播；切换攻击目标时自动重置部位高亮与累计统计）；
  - **渐隐过程中再次命中**：立即取消渐隐，从当前透明度按剩余比例平滑恢复至完全不透明，实时更新显示内容并重新顺延计时；
  - 攻击者离开、死亡、切换角色、进入等待大厅或回合结束时自动销毁画布；底层仅维护单条共享协程，无活跃会话时自动停止，零空转开销。

### HUD 相关配置项速览

| YAML 配置键 | 默认值 | 运行时钳制 | 说明 |
| --- | --- | --- | --- |
| `display_kit_hud_enabled` | `true` | — | 是否启用右下角 11 区命中提示 HUD |
| `display_kit_hud_duration_seconds` | `5.0` | `0.5`–`30.0` 秒 | 常亮停留时长 |
| `display_kit_hud_fade_in_seconds` | `0.7` | `0.0`–`5.0` 秒 | 渐显动画时长（`0` 表示直接显示） |
| `display_kit_hud_fade_out_seconds` | `0.5` | `0.0`–`5.0` 秒 | 渐隐动画时长（`0` 表示到期直接消失） |
| `display_kit_hud_sort_order` | `50` | 整数 | DisplayKit 画布排序层级 `SortOrder` |
| `display_kit_hud_scale` | `1.0` | `0.6`–`1.5` | 整体缩放倍率 |

## 配置说明

配置文件采用 YAML `snake_case` 键名（由 `Hitbox11Config` 属性名自动转换）：

| YAML 配置键 | 类型 | 默认值 | 取值 / 运行时约束 | 热重载 | 说明 |
| --- | --- | --- | --- | --- | --- |
| `hitbox_stats_enabled` | `bool` | `true` | `true` / `false` | 即时生效 | 是否启用人体 11 区细分命中部位统计 |
| `enable_fine_harmony_patch` | `bool` | `true` | `true` / `false` | 即时生效 | 是否启用 11 区细分 Harmony 前置补丁采集（关闭时仅统计原生粗分区，除非 SCP:SL 15.0 开启 Hitreg 事件路径） |
| `hitbox_fine_use_hitreg_event` | `bool` | `false` | `true` / `false` | 即时生效 | 【仅 SCP:SL 15.0】是否改用原生 `PlayerEvents.HitregApplyingDamage` 采集 11 区细分区提示（订阅失败时自动回退 Harmony 路径） |
| `fine_event_pair_window_ms` | `long` | `250` | `> 0`（毫秒） | 启用初始化生效 | 【仅 SCP:SL 15.0】原生 Hitreg 事件短时配对窗口（毫秒） |
| `fine_event_max_per_pair` | `int` | `32` | `> 0` | 启用初始化生效 | 【仅 SCP:SL 15.0】单对（攻击者、受击者）配对队列上限 |
| `fine_event_queue_limit` | `int` | `512` | `> 0` | 启用初始化生效 | 【仅 SCP:SL 15.0】配对队列全局总条目上限 |
| `max_history_rounds` | `int` | `5` | `>= 0` | 启用初始化生效 | 内存中保留的历史已结束回合统计快照数量（`0` 表示不保留历史回合） |
| `max_players` | `int` | `200` | `> 0` | 启用初始化生效 | 单局最多追踪的独立玩家条目数 |
| `max_weapons` | `int` | `64` | `> 0` | 启用初始化生效 | 单局最多追踪的武器种类数 |
| `max_recent` | `int` | `50` | `> 0` | 启用初始化生效 | 单局最近命中环形缓冲保留条数 |
| `log_level` | `string` | `Info` | `Debug` / `Info` / `Warn` / `Error` | 即时生效 | 插件日志级别 |
| `debug` | `bool` | `false` | `true` / `false` | 即时生效 | 是否开启调试日志（为 `true` 时等效于 `log_level: Debug`） |
| `language` | `string` | `zh-CN` | `zh-CN` / `en` | 即时生效 | 接口与 HUD 输出语言（非法值自动回退 `zh-CN`） |
| `sl_data_api_bridge_enabled` | `bool` | `true` | `true` / `false` | **需重启生效** | 是否允许在同进程存在 SLDataAPI 时自动挂载桥接端点（未安装 SLDataAPI 时静默独立运行） |
| `display_kit_hud_enabled` | `bool` | `true` | `true` / `false` | 即时生效 | 【仅 SCP:SL 15.0】是否启用 DisplayKit 右下角 11 区命中提示 HUD（关闭时立即清理当前显示） |
| `display_kit_hud_duration_seconds` | `float` | `5.0` | 运行时钳制 `0.5`–`30.0` | 即时生效 | 【仅 SCP:SL 15.0】命中 HUD 常亮持续时间（秒） |
| `display_kit_hud_fade_in_seconds` | `float` | `0.7` | 运行时钳制 `0.0`–`5.0` | 即时生效 | 【仅 SCP:SL 15.0】命中 HUD 渐显动画时长（秒；`0` 表示直接显示） |
| `display_kit_hud_fade_out_seconds` | `float` | `0.5` | 运行时钳制 `0.0`–`5.0` | 即时生效 | 【仅 SCP:SL 15.0】命中 HUD 渐隐动画时长（秒；`0` 表示到期直接消失） |
| `display_kit_hud_sort_order` | `int` | `50` | 整数 | 即时生效 | 【仅 SCP:SL 15.0】DisplayKit 画布排序层级 `SortOrder`（热重载即时更新活跃画布） |
| `display_kit_hud_scale` | `float` | `1.0` | 运行时钳制 `0.6`–`1.5` | 即时生效 | 【仅 SCP:SL 15.0】命中 HUD 整体缩放倍率（热重载变更后清空活跃会话，下次命中按新比例重建） |

> **热重载说明**：`sl_data_api_bridge_enabled` 仅在插件启动时读取，修改后**需重启服务器生效**；统计开关、采集路径、日志级别、语言及全部 DisplayKit HUD 参数均支持热重载即时生效；容量上限与配对队列参数（`max_*`、`fine_event_*`）在插件启用初始化时应用，修改后建议重启服务器生效。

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
| `HitInfStatusSnapshot` | 插件运行时状态快照（启用状态、细分区采集状态、桥接模式、回合与历史计数等） |
| `HitZoneSummarySnapshot` | 包含总命中、总伤害、爆头率、3 粗分区与 11 细分区的完整指标快照 |
| `PlayerHitStatsSnapshot` | 单个玩家当前回合的造成（`Dealt`）与承受（`Taken`）11 区命中统计 |
| `WeaponHitStatsSnapshot` | 按武器聚合的命中次数、伤害与爆头率快照 |
| `HitRecordSnapshot` | 单次最近命中记录的只读快照（含粗/细分区、几何提示、攻受双方与伤害） |
| `HitRecorded` | 单次 11 区命中事件，携带攻受双方、武器、伤害、分类结果与可选几何提示 |
| `RoundStatsArchived` / `StatsReset` | 回合归档与统计重置事件 |

## 可选 SLDataAPI 桥接

HitINF 不依附于 SLDataAPI。当服务器同时加载 SLDataAPI 且配置启用 `sl_data_api_bridge_enabled` 时，内置反射桥接会自动以插件 ID `hitinf` 注册以下适配能力：

- 状态回调与只读查询路由：`status`、`stats`（支持查询参数 `player_id`、`userid` / `user_id`、`recent=1|true`）、`summary`
- 动作控制路由：`reset`（可选 JSON 请求体 `{"clear_history": true|false}`）

若未安装 SLDataAPI，桥接层自动降级为 `BridgeMode.Standalone`；若宿主 SLDataAPI 不支持动作注册或动作注册被拒绝，则优雅降级为 `BridgeMode.AttachedReadOnly`，不产生任何异常或额外依赖。

## 从源码构建与测试

构建时通过 MSBuild 属性指向本地 SCP:SL 专用服务器 `Managed` 目录与 LabAPI 依赖目录（严禁将游戏程序集提交至仓库）：

```bash
dotnet build HitINF/HitINF.csproj -c Release \
  -p:SCPSL_DIR="/path/to/SCPSL_Data/Managed" \
  -p:LABAPI_DIR="/path/to/LabAPI"

dotnet test tests/HitINF.Tests/HitINF.Tests.csproj -c Release
```

当 `SCPSL_DIR` 中存在 `Northwood.SCPSL.dll` 时，构建会自动定义 `SCPSL15` 条件编译符号，启用 DisplayKit 11 区命中 HUD 与原生 `PlayerEvents.HitregApplyingDamage` 采集路径。

## 开源协议

本项目基于 [Apache License 2.0](LICENSE) 开源。
