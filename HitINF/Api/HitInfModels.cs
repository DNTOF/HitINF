// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using HitINF.Bridge;
using HitINF.Services;
using Newtonsoft.Json.Linq;

namespace HitINF.Api;

/// <summary>单个命中分区的命中次数、伤害与占比快照。</summary>
public readonly struct HitZoneMetric
{
    public string Zone { get; }
    public int Hits { get; }
    public double Damage { get; }
    public double HitRatePercent { get; }

    public HitZoneMetric(string zone, int hits, double damage, double hitRatePercent)
    {
        Zone = zone ?? "";
        Hits = hits;
        Damage = damage;
        HitRatePercent = hitRatePercent;
    }
}

/// <summary>11 区与 3 粗分区汇总统计快照（适用于排行榜、战报以及后续 DisplayKit 11 区可视化绘制）。</summary>
public sealed class HitZoneSummarySnapshot
{
    public int TotalHits { get; }
    public double TotalDamage { get; }
    public int FineHits { get; }
    public double FineDamage { get; }
    public int CoarseOnlyHits { get; }
    public double HeadshotRatePercent { get; }
    public string Granularity { get; }
    public IReadOnlyDictionary<string, HitZoneMetric> CoarseZones { get; }
    public IReadOnlyDictionary<string, HitZoneMetric> FineZones { get; }

    public HitZoneSummarySnapshot(
        int totalHits,
        double totalDamage,
        int fineHits,
        double fineDamage,
        int coarseOnlyHits,
        double headshotRatePercent,
        string granularity,
        IReadOnlyDictionary<string, HitZoneMetric> coarseZones,
        IReadOnlyDictionary<string, HitZoneMetric> fineZones)
    {
        TotalHits = totalHits;
        TotalDamage = totalDamage;
        FineHits = fineHits;
        FineDamage = fineDamage;
        CoarseOnlyHits = coarseOnlyHits;
        HeadshotRatePercent = headshotRatePercent;
        Granularity = granularity ?? "none";
        CoarseZones = coarseZones ?? new Dictionary<string, HitZoneMetric>(StringComparer.Ordinal);
        FineZones = fineZones ?? new Dictionary<string, HitZoneMetric>(StringComparer.Ordinal);
    }
}

/// <summary>单个玩家在当前回合的造成/承受 11 区命中统计快照。</summary>
public sealed class PlayerHitStatsSnapshot
{
    public int PlayerId { get; }
    public string UserId { get; }
    public string Nickname { get; }
    public HitZoneSummarySnapshot Dealt { get; }
    public HitZoneSummarySnapshot Taken { get; }

    public PlayerHitStatsSnapshot(
        int playerId,
        string userId,
        string nickname,
        HitZoneSummarySnapshot dealt,
        HitZoneSummarySnapshot taken)
    {
        PlayerId = playerId;
        UserId = userId ?? "";
        Nickname = nickname ?? "";
        Dealt = dealt ?? throw new ArgumentNullException(nameof(dealt));
        Taken = taken ?? throw new ArgumentNullException(nameof(taken));
    }
}

/// <summary>按武器聚合的命中统计快照。</summary>
public sealed class WeaponHitStatsSnapshot
{
    public string Weapon { get; }
    public int Hits { get; }
    public double Damage { get; }
    public int Headshots { get; }
    public double HeadshotRatePercent { get; }

    public WeaponHitStatsSnapshot(string weapon, int hits, double damage, int headshots, double headshotRatePercent)
    {
        Weapon = weapon ?? "";
        Hits = hits;
        Damage = damage;
        Headshots = headshots;
        HeadshotRatePercent = headshotRatePercent;
    }
}

/// <summary>最近单次命中记录只读快照。</summary>
public sealed class HitRecordSnapshot
{
    public DateTime TimeUtc { get; }
    public string Weapon { get; }
    public HitboxCoarse Coarse { get; }
    public string? FineZone { get; }
    public string Source { get; }
    public string? HitboxName { get; }
    public int? HitboxIndex { get; }
    public double? HeightRatio { get; }
    public double? LateralMeters { get; }
    public double Damage { get; }
    public int AttackerPlayerId { get; }
    public string AttackerUserId { get; }
    public int VictimPlayerId { get; }
    public string VictimUserId { get; }

    public HitRecordSnapshot(
        DateTime timeUtc,
        string weapon,
        HitboxCoarse coarse,
        string? fineZone,
        string source,
        string? hitboxName,
        int? hitboxIndex,
        double? heightRatio,
        double? lateralMeters,
        double damage,
        int attackerPlayerId,
        string attackerUserId,
        int victimPlayerId,
        string victimUserId)
    {
        TimeUtc = timeUtc;
        Weapon = weapon ?? "";
        Coarse = coarse;
        FineZone = fineZone;
        Source = source ?? HitboxStatsPolicy.SourceNative;
        HitboxName = hitboxName;
        HitboxIndex = hitboxIndex;
        HeightRatio = heightRatio;
        LateralMeters = lateralMeters;
        Damage = damage;
        AttackerPlayerId = attackerPlayerId;
        AttackerUserId = attackerUserId ?? "";
        VictimPlayerId = victimPlayerId;
        VictimUserId = victimUserId ?? "";
    }
}

/// <summary>HitINF 运行时状态只读快照。</summary>
public sealed class HitInfStatusSnapshot
{
    public bool IsEnabled { get; }
    public bool IsFinePatched { get; }
    public bool IsHitregEventActive { get; }
    public string FineCaptureStatus { get; }
    public bool RoundStarted { get; }
    public int HistoryCount { get; }
    public int PlayersOverflow { get; }
    public BridgeMode BridgeMode { get; }
    public DateTime CapturedAtUtc { get; }

    public HitInfStatusSnapshot(
        bool isEnabled,
        bool isFinePatched,
        bool isHitregEventActive,
        string fineCaptureStatus,
        bool roundStarted,
        int historyCount,
        int playersOverflow,
        BridgeMode bridgeMode,
        DateTime capturedAtUtc)
    {
        IsEnabled = isEnabled;
        IsFinePatched = isFinePatched;
        IsHitregEventActive = isHitregEventActive;
        FineCaptureStatus = fineCaptureStatus ?? "unavailable";
        RoundStarted = roundStarted;
        HistoryCount = historyCount;
        PlayersOverflow = playersOverflow;
        BridgeMode = bridgeMode;
        CapturedAtUtc = capturedAtUtc;
    }
}

/// <summary>
/// 单次人体 11 区命中记录完成事件参数。
/// <para>
/// 该事件是第三方插件与后续扩展（例如在 DisplayKit 上按 11 区实时绘制命中高亮与热力图）的核心订阅入口。
/// </para>
/// </summary>
public sealed class HitRecordedEventArgs : EventArgs
{
    public HitboxPlayerKey Attacker { get; }
    public HitboxPlayerKey Victim { get; }
    public string Weapon { get; }
    public double Damage { get; }
    public HitboxClassification Classification { get; }
    public HitboxFineHint? Hint { get; }
    public DateTime RecordedAtUtc { get; }

    public HitRecordedEventArgs(
        HitboxPlayerKey attacker,
        HitboxPlayerKey victim,
        string weapon,
        double damage,
        HitboxClassification classification,
        HitboxFineHint? hint,
        DateTime recordedAtUtc)
    {
        Attacker = attacker;
        Victim = victim;
        Weapon = weapon ?? "Unknown";
        Damage = damage;
        Classification = classification;
        Hint = hint;
        RecordedAtUtc = recordedAtUtc;
    }
}

/// <summary>回合命中统计归档完成事件参数。</summary>
public sealed class RoundStatsArchivedEventArgs : EventArgs
{
    public HitZoneSummarySnapshot Summary { get; }
    public int HistoryCount { get; }
    public DateTime ArchivedAtUtc { get; }

    public RoundStatsArchivedEventArgs(HitZoneSummarySnapshot summary, int historyCount, DateTime archivedAtUtc)
    {
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        HistoryCount = historyCount;
        ArchivedAtUtc = archivedAtUtc;
    }
}

/// <summary>统计重置事件参数。</summary>
public sealed class StatsResetEventArgs : EventArgs
{
    public bool ClearedHistory { get; }
    public DateTime ResetAtUtc { get; }

    public StatsResetEventArgs(bool clearedHistory, DateTime resetAtUtc)
    {
        ClearedHistory = clearedHistory;
        ResetAtUtc = resetAtUtc;
    }
}

/// <summary>
/// HitINF 对外公开 C# API 抽象契约（零 Unity / LabAPI / Harmony 依赖，便于第三方插件集成与单元测试）。
/// <para>
/// 后续 DisplayKit 11 区绘制扩展可直接消费本接口的 <see cref="HitRecorded"/> 事件及
/// <see cref="GetPlayerSnapshot"/> / <see cref="GetSummarySnapshot"/> 快照，而无需改动核心统计逻辑。
/// </para>
/// </summary>
public interface IHitInfApi
{
    bool IsEnabled { get; }
    string FineCaptureStatus { get; }
    bool RoundStarted { get; }
    BridgeMode BridgeMode { get; }

    HitInfStatusSnapshot GetStatusSnapshot();
    HitZoneSummarySnapshot GetSummarySnapshot();
    PlayerHitStatsSnapshot? GetPlayerSnapshot(int? playerId = null, string? userId = null);
    IReadOnlyList<PlayerHitStatsSnapshot> GetAllPlayersSnapshot();
    IReadOnlyList<WeaponHitStatsSnapshot> GetWeaponsSnapshot();
    IReadOnlyList<HitRecordSnapshot> GetRecentHits(int maxCount = 50);
    JArray GetHistorySnapshotJson();
    HitboxClassification Classify(HitboxCoarse coarse, HitboxFineHint? hint = null);
    void ResetStats(bool archivePrevious = false, bool clearHistory = false);

    event Action<HitRecordedEventArgs>? HitRecorded;
    event Action<RoundStatsArchivedEventArgs>? RoundStatsArchived;
    event Action<StatsResetEventArgs>? StatsReset;
}
