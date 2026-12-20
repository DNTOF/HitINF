// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HitINF.Services;

namespace HitINF;

/// <summary>
/// HitINF 独立插件配置（无需 SLDataAPI 即可独立运行）。
/// </summary>
public sealed class Hitbox11Config
{
    /// <summary>是否启用人体 11 区细分命中部位统计（默认 true，支持热重载）。</summary>
    public bool HitboxStatsEnabled { get; set; } = true;

    /// <summary>是否启用 11 区细分 Harmony 前置补丁采集（默认 true；关闭时仅统计原生粗分区，除非 15.0 开启 Hitreg 事件路径）。</summary>
    public bool EnableFineHarmonyPatch { get; set; } = true;

    /// <summary>
    /// 【仅 SCP:SL 15.0 / LabAPI 1.2】是否改用原生 <c>PlayerEvents.HitregApplyingDamage</c>
    /// 采集 11 区细分区提示（默认 false，保持 Harmony 前置补丁路径不变；支持热重载）。
    /// </summary>
    public bool HitboxFineUseHitregEvent { get; set; } = false;

    /// <summary>15.0 Hitreg 事件短时配对窗口（毫秒，默认 250）。</summary>
    public long FineEventPairWindowMs { get; set; } = HitboxFineEventQueue.DefaultTtlMs;

    /// <summary>单对 (攻击者, 受击者) 配对队列上限（默认 32）。</summary>
    public int FineEventMaxPerPair { get; set; } = HitboxFineEventQueue.DefaultMaxPerPair;

    /// <summary>配对队列全局总条目上限（默认 512）。</summary>
    public int FineEventQueueLimit { get; set; } = HitboxFineEventQueue.DefaultMaxTotalEntries;

    /// <summary>内存中保留的历史已结束回合统计快照数量（默认 5；0 表示不保留历史回合）。</summary>
    public int MaxHistoryRounds { get; set; } = 5;

    /// <summary>单局最多追踪的独立玩家条目数（默认 200）。</summary>
    public int MaxPlayers { get; set; } = HitboxStatsService.DefaultMaxPlayers;

    /// <summary>单局最多追踪的武器种类数（默认 64）。</summary>
    public int MaxWeapons { get; set; } = HitboxStatsService.DefaultMaxWeapons;

    /// <summary>单局最近命中环形缓冲保留条数（默认 50）。</summary>
    public int MaxRecent { get; set; } = HitboxStatsService.DefaultMaxRecent;

    /// <summary>日志级别：Debug / Info / Warn / Error（默认 Info）。</summary>
    public string LogLevel { get; set; } = "Info";

    /// <summary>是否开启调试日志（为 true 时等效于 LogLevel=Debug）。</summary>
    public bool Debug { get; set; } = false;

    /// <summary>接口输出语言：zh-CN（默认）或 en。</summary>
    public string Language { get; set; } = "zh-CN";

    /// <summary>是否允许在同进程存在 SLDataAPI 时自动挂载桥接端点（默认 true；未安装 SLDataAPI 时静默独立运行）。</summary>
    public bool SlDataApiBridgeEnabled { get; set; } = true;

    /// <summary>【仅 SCP:SL 15.0】是否启用 DisplayKit 右下角 11 区命中提示 HUD（默认 true，支持热重载）。</summary>
    public bool DisplayKitHudEnabled { get; set; } = true;

    /// <summary>【仅 SCP:SL 15.0】DisplayKit 11 区命中 HUD 常亮持续时间（秒，默认 5.0，运行时钳制 [0.5, 30.0]）。</summary>
    public float DisplayKitHudDurationSeconds { get; set; } = 5.0f;

    /// <summary>【仅 SCP:SL 15.0】DisplayKit 11 区命中 HUD 渐显动画时长（秒，默认 0.7，运行时钳制 [0.0, 5.0]）。</summary>
    public float DisplayKitHudFadeInSeconds { get; set; } = 0.7f;

    /// <summary>【仅 SCP:SL 15.0】DisplayKit 11 区命中 HUD 渐隐动画时长（秒，默认 0.5，运行时钳制 [0.0, 5.0]）。</summary>
    public float DisplayKitHudFadeOutSeconds { get; set; } = 0.5f;

    /// <summary>【仅 SCP:SL 15.0】DisplayKit 11 区命中 HUD 画布排序层级 SortOrder（默认 50）。</summary>
    public int DisplayKitHudSortOrder { get; set; } = 50;

    /// <summary>【仅 SCP:SL 15.0】DisplayKit 11 区命中 HUD 整体缩放倍率（默认 1.0，运行时钳制 [0.6, 1.5]）。</summary>
    public float DisplayKitHudScale { get; set; } = 1.0f;
}

/// <summary>配置热重载差异结果。</summary>
public sealed class Hitbox11ConfigReloadResult
{
    public List<string> Applied { get; } = new List<string>();
    public List<string> RestartRequired { get; } = new List<string>();
    public bool HasChanges => Applied.Count > 0 || RestartRequired.Count > 0;
}

/// <summary>
/// <c>Hitbox11Config</c> 热重载差异对比工具（纯逻辑，零 Unity / LabAPI 依赖）。
/// </summary>
public static class Hitbox11ConfigReloadDiff
{
    /// <summary>仅重启生效的配置项（YAML snake_case 键名）。</summary>
    public static readonly HashSet<string> RestartOnly = new HashSet<string>(StringComparer.Ordinal)
    {
        "sl_data_api_bridge_enabled",
        "fine_event_pair_window_ms",
        "fine_event_max_per_pair",
        "fine_event_queue_limit",
        "max_history_rounds",
        "max_players",
        "max_weapons",
        "max_recent",
    };

    public static string ToYamlKey(string propertyName)
    {
        var sb = new StringBuilder(propertyName.Length + 8);
        for (int i = 0; i < propertyName.Length; i++)
        {
            char c = propertyName[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    public static Hitbox11Config Clone(Hitbox11Config source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        var dest = new Hitbox11Config();
        foreach (PropertyInfo p in typeof(Hitbox11Config).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length != 0)
                continue;
            p.SetValue(dest, p.GetValue(source));
        }
        return dest;
    }

    public static Hitbox11ConfigReloadResult Compare(
        Hitbox11Config? before,
        Hitbox11Config? after,
        Hitbox11Config? startup = null)
    {
        var result = new Hitbox11ConfigReloadResult();
        if (before == null || after == null)
            return result;

        foreach (PropertyInfo p in typeof(Hitbox11Config).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || p.GetIndexParameters().Length != 0)
                continue;

            object? a = p.GetValue(before);
            object? b = p.GetValue(after);
            if (Equals(a, b))
                continue;

            string key = ToYamlKey(p.Name);
            if (RestartOnly.Contains(key))
            {
                if (startup != null && Equals(p.GetValue(startup), b))
                    continue;
                result.RestartRequired.Add(key);
            }
            else
            {
                result.Applied.Add(key);
            }
        }

        result.Applied.Sort(StringComparer.Ordinal);
        result.RestartRequired.Sort(StringComparer.Ordinal);
        return result;
    }
}
