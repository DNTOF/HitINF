// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Threading;
using HitINF.Bridge;
using HitINF.Services;
using Newtonsoft.Json.Linq;

namespace HitINF.Api;

/// <summary>供 <see cref="HitInfApiHost"/> 读取运行时状态的轻量后端契约。</summary>
public interface IHitInfRuntimeProvider
{
    HitboxStatsService Service { get; }
    bool IsEnabled { get; }
    bool IsFinePatched { get; }
    bool IsHitregEventActive { get; }
    string FineCaptureStatus { get; }
    bool RoundStarted { get; }
    BridgeMode BridgeMode { get; }
    void ResetStats(bool archivePrevious = false, bool clearHistory = false);
}

/// <summary>
/// HitINF 公开 C# API 实例实现（线程安全、事件异常隔离，可独立实例化进行单测）。
/// </summary>
public sealed class HitInfApiHost : IHitInfApi, IDisposable
{
    private readonly IHitInfRuntimeProvider _provider;
    private readonly Func<DateTime> _utcNow;
    private readonly HitboxStatsService _subscribedService;
    private int _disposed;

    public HitInfApiHost(IHitInfRuntimeProvider provider, Func<DateTime>? utcNow = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _subscribedService = provider.Service ?? throw new ArgumentNullException(nameof(provider.Service));

        _subscribedService.HitRecorded += OnServiceHitRecorded;
        _subscribedService.RoundStatsArchived += OnServiceRoundStatsArchived;
        _subscribedService.StatsReset += OnServiceStatsReset;
    }

    public bool IsEnabled => _provider.IsEnabled;
    public string FineCaptureStatus => _provider.FineCaptureStatus;
    public bool RoundStarted => _provider.RoundStarted;
    public BridgeMode BridgeMode => _provider.BridgeMode;

    public event Action<HitRecordedEventArgs>? HitRecorded;
    public event Action<RoundStatsArchivedEventArgs>? RoundStatsArchived;
    public event Action<StatsResetEventArgs>? StatsReset;

    public HitInfStatusSnapshot GetStatusSnapshot()
    {
        HitboxStatsService svc = _provider.Service;
        return new HitInfStatusSnapshot(
            isEnabled: _provider.IsEnabled,
            isFinePatched: _provider.IsFinePatched,
            isHitregEventActive: _provider.IsHitregEventActive,
            fineCaptureStatus: _provider.FineCaptureStatus,
            roundStarted: _provider.RoundStarted,
            historyCount: svc.HistoryCount,
            playersOverflow: svc.PlayersOverflow,
            bridgeMode: _provider.BridgeMode,
            capturedAtUtc: _utcNow().ToUniversalTime());
    }

    public HitZoneSummarySnapshot GetSummarySnapshot() => _provider.Service.GetTypedSummarySnapshot();

    public PlayerHitStatsSnapshot? GetPlayerSnapshot(int? playerId = null, string? userId = null) =>
        _provider.Service.GetTypedPlayerSnapshot(playerId, userId);

    public IReadOnlyList<PlayerHitStatsSnapshot> GetAllPlayersSnapshot() =>
        _provider.Service.GetTypedAllPlayersSnapshot();

    public IReadOnlyList<WeaponHitStatsSnapshot> GetWeaponsSnapshot() =>
        _provider.Service.GetTypedWeaponsSnapshot();

    public IReadOnlyList<HitRecordSnapshot> GetRecentHits(int maxCount = 50) =>
        _provider.Service.GetTypedRecentHits(maxCount);

    public JArray GetHistorySnapshotJson() => _provider.Service.GetHistorySnapshot();

    public HitboxClassification Classify(HitboxCoarse coarse, HitboxFineHint? hint = null) =>
        HitboxStatsPolicy.Classify(coarse, hint);

    public void ResetStats(bool archivePrevious = false, bool clearHistory = false) =>
        _provider.ResetStats(archivePrevious, clearHistory);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _subscribedService.HitRecorded -= OnServiceHitRecorded;
        _subscribedService.RoundStatsArchived -= OnServiceRoundStatsArchived;
        _subscribedService.StatsReset -= OnServiceStatsReset;
    }

    private void OnServiceHitRecorded(HitRecordedEventArgs args)
    {
        if (args == null || Volatile.Read(ref _disposed) != 0) return;
        SafeInvoke(HitRecorded, args, nameof(HitRecorded));
        if (ReferenceEquals(HitInfApi.CurrentHost, this))
            HitInfApi.RaiseStaticHitRecorded(args);
    }

    private void OnServiceRoundStatsArchived(RoundStatsArchivedEventArgs args)
    {
        if (args == null || Volatile.Read(ref _disposed) != 0) return;
        SafeInvoke(RoundStatsArchived, args, nameof(RoundStatsArchived));
        if (ReferenceEquals(HitInfApi.CurrentHost, this))
            HitInfApi.RaiseStaticRoundStatsArchived(args);
    }

    private void OnServiceStatsReset(StatsResetEventArgs args)
    {
        if (args == null || Volatile.Read(ref _disposed) != 0) return;
        SafeInvoke(StatsReset, args, nameof(StatsReset));
        if (ReferenceEquals(HitInfApi.CurrentHost, this))
            HitInfApi.RaiseStaticStatsReset(args);
    }

    private static void SafeInvoke<T>(Action<T>? handler, T arg, string eventName)
    {
        if (handler == null) return;
        foreach (Delegate d in handler.GetInvocationList())
        {
            try
            {
                ((Action<T>)d)(arg);
            }
            catch (Exception ex)
            {
                Hitbox11Log.Warn($"[HitINF] 公开事件 {eventName} 订阅方抛出异常（已隔离）: {ex.Message}");
            }
        }
    }
}

/// <summary>
/// HitINF 面向第三方 LabAPI 插件的静态公开 API 与事件入口。
/// <para>
/// 第三方插件只需编译期引用 HitINF.dll，即可查询 11 区命中统计或订阅 <see cref="HitRecorded"/> 等事件。
/// 后续 DisplayKit 11 区可视化绘制模块亦可通过本入口订阅实时命中并拉取玩家 11 区快照。
/// </para>
/// </summary>
public static class HitInfApi
{
    private static HitInfApiHost? _current;

    /// <summary>当前是否已绑定运行中的 HitINF 插件实例。</summary>
    public static bool IsAvailable => Volatile.Read(ref _current) != null;

    /// <summary>当前公开 API 实例（插件未启用时为 null）。</summary>
    public static IHitInfApi? Current => Volatile.Read(ref _current);

    internal static HitInfApiHost? CurrentHost => Volatile.Read(ref _current);

    public static event Action<HitRecordedEventArgs>? HitRecorded;
    public static event Action<RoundStatsArchivedEventArgs>? RoundStatsArchived;
    public static event Action<StatsResetEventArgs>? StatsReset;

    public static void Attach(HitInfApiHost host)
    {
        if (host == null) throw new ArgumentNullException(nameof(host));
        Interlocked.Exchange(ref _current, host);
    }

    public static void Detach(HitInfApiHost? expected = null)
    {
        if (expected == null)
            Interlocked.Exchange(ref _current, null);
        else
            Interlocked.CompareExchange(ref _current, null, expected);
    }

    public static HitInfStatusSnapshot? GetStatusSnapshot() => Volatile.Read(ref _current)?.GetStatusSnapshot();

    public static HitZoneSummarySnapshot? GetSummarySnapshot() => Volatile.Read(ref _current)?.GetSummarySnapshot();

    public static PlayerHitStatsSnapshot? GetPlayerSnapshot(int? playerId = null, string? userId = null) =>
        Volatile.Read(ref _current)?.GetPlayerSnapshot(playerId, userId);

    public static IReadOnlyList<PlayerHitStatsSnapshot> GetAllPlayersSnapshot() =>
        Volatile.Read(ref _current)?.GetAllPlayersSnapshot() ?? Array.Empty<PlayerHitStatsSnapshot>();

    public static IReadOnlyList<WeaponHitStatsSnapshot> GetWeaponsSnapshot() =>
        Volatile.Read(ref _current)?.GetWeaponsSnapshot() ?? Array.Empty<WeaponHitStatsSnapshot>();

    public static IReadOnlyList<HitRecordSnapshot> GetRecentHits(int maxCount = 50) =>
        Volatile.Read(ref _current)?.GetRecentHits(maxCount) ?? Array.Empty<HitRecordSnapshot>();

    public static JArray GetHistorySnapshotJson() =>
        Volatile.Read(ref _current)?.GetHistorySnapshotJson() ?? new JArray();

    public static HitboxClassification Classify(HitboxCoarse coarse, HitboxFineHint? hint = null) =>
        HitboxStatsPolicy.Classify(coarse, hint);

    public static void ResetStats(bool archivePrevious = false, bool clearHistory = false) =>
        Volatile.Read(ref _current)?.ResetStats(archivePrevious, clearHistory);

    internal static void RaiseStaticHitRecorded(HitRecordedEventArgs args)
    {
        if (args == null) return;
        SafeInvokeStatic(HitRecorded, args, nameof(HitRecorded));
    }

    internal static void RaiseStaticRoundStatsArchived(RoundStatsArchivedEventArgs args)
    {
        if (args == null) return;
        SafeInvokeStatic(RoundStatsArchived, args, nameof(RoundStatsArchived));
    }

    internal static void RaiseStaticStatsReset(StatsResetEventArgs args)
    {
        if (args == null) return;
        SafeInvokeStatic(StatsReset, args, nameof(StatsReset));
    }

    private static void SafeInvokeStatic<T>(Action<T>? handler, T arg, string eventName)
    {
        if (handler == null) return;
        foreach (Delegate d in handler.GetInvocationList())
        {
            try
            {
                ((Action<T>)d)(arg);
            }
            catch (Exception ex)
            {
                Hitbox11Log.Warn($"[HitINF] 静态公开事件 {eventName} 订阅方抛出异常（已隔离）: {ex.Message}");
            }
        }
    }
}
