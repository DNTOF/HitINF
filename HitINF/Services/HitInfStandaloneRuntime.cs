// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using HitINF.Api;
using HitINF.Bridge;
using HitINF.DisplayKit;
using HitINF.Services;

namespace HitINF;

/// <summary>
/// HitINF 无游戏进程独立启动宿主：加载独立配置、初始化 11 区统计与公开 API，
/// 并在 SLDataAPI / DisplayKit HUD 缺席时保持非致命降级。
/// 零 Unity / LabAPI / Harmony 依赖，可供单元测试覆盖独立启动路径。
/// </summary>
public sealed class HitInfStandaloneRuntime : IHitInfRuntimeProvider, IHitbox11BridgeRuntime, IDisposable
{
    private readonly object _gate = new object();
    private HitInfApiHost? _apiHost;
    private HitInfSlDataApiBridge? _bridge;
    private bool _started;
    private bool _disposed;
    private bool _hudRuntimeAvailable;
    private string _fineCaptureStatus = "unavailable";

    public Hitbox11Config Config { get; }
    public HitboxStatsService Service { get; }
    public HitHudConfig HudConfig { get; private set; }
    public HitHudSessionState HudSession { get; } = new HitHudSessionState();

    public bool IsEnabled => Config.HitboxStatsEnabled;
    public bool IsFinePatched { get; private set; }
    public bool IsHitregEventActive { get; private set; }
    public string FineCaptureStatus => _fineCaptureStatus;
    public bool RoundStarted { get; private set; }
    public BridgeMode BridgeMode => _bridge?.Mode ?? BridgeMode.Standalone;
    public bool HudEnabled => HudConfig.Enabled;
    public bool HudRuntimeAvailable => _hudRuntimeAvailable;
    public bool IsStarted => _started;
    public IHitInfApi? Api => _apiHost;

    public HitInfStandaloneRuntime(Hitbox11Config? config = null)
    {
        Config = Hitbox11ConfigReloadDiff.Clone(config ?? new Hitbox11Config());
        Service = new HitboxStatsService(
            maxPlayers: Config.MaxPlayers,
            maxWeapons: Config.MaxWeapons,
            maxRecent: Config.MaxRecent,
            maxHistoryRounds: Config.MaxHistoryRounds);
        HudConfig = HitHudConfig.FromConfig(Config);
    }

    /// <summary>
    /// 按独立配置启动统计、公开 API 与可选桥接。
    /// <paramref name="slDataApiRegistryType"/> 为 null 时强制模拟未安装 SLDataAPI。
    /// <paramref name="hudRuntimeAvailable"/> 为 false 时模拟 DisplayKit / HUD 运行时缺席。
    /// </summary>
    public void Start(
        Type? slDataApiRegistryType = null,
        bool hudRuntimeAvailable = true,
        bool attachStaticApi = true,
        bool fineCaptureAvailable = true)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_started)
                return;

            Hitbox11Log.Configure(Config.LogLevel, Config.Debug);
            if (!Hitbox11Localization.SetLanguage(Config.Language))
                Hitbox11Log.Warn($"[HitINF] 配置 language 值非法: \"{Config.Language}\"，本次按 zh-CN 处理。");

            IsFinePatched = Config.HitboxStatsEnabled && Config.EnableFineHarmonyPatch && fineCaptureAvailable;
            IsHitregEventActive = Config.HitboxStatsEnabled && Config.HitboxFineUseHitregEvent && fineCaptureAvailable;
            _fineCaptureStatus = ResolveFineCaptureStatus();
            _hudRuntimeAvailable = hudRuntimeAvailable && HudConfig.Enabled;
            RoundStarted = true;

            _apiHost = new HitInfApiHost(this);
            if (attachStaticApi)
                HitInfApi.Attach(_apiHost);

            TryAttachBridge(slDataApiRegistryType);

            if (HudConfig.Enabled && !_hudRuntimeAvailable)
                Hitbox11Log.Warn("[HitINF] DisplayKit HUD 运行时不可用，11 区统计与公开 API 继续独立运行。");

            _started = true;
            Hitbox11Log.Info($"[HitINF] 独立运行时已启动（enabled={IsEnabled}, fine={FineCaptureStatus}, bridge={BridgeMode}, hud={(_hudRuntimeAvailable ? "ready" : "unavailable")}）");
        }
    }

    public HitboxClassification RecordHit(
        HitboxPlayerKey attacker,
        HitboxPlayerKey victim,
        string? weapon,
        double damage,
        HitboxCoarse coarse,
        HitboxFineHint? hint = null)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (!_started)
                throw new InvalidOperationException("HitINF standalone runtime has not started.");

            if (!IsEnabled)
                return HitboxStatsPolicy.Classify(coarse, hint);

            HitboxClassification classification = Service.RecordHit(attacker, victim, weapon, damage, coarse, hint);
            TryNotifyHud(victim, classification, damage);
            return classification;
        }
    }

    public void ResetStats(bool archivePrevious = false, bool clearHistory = false)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (archivePrevious)
                Service.ArchiveCurrentRound(FineCaptureStatus);
            Service.Reset(clearHistory);
        }
    }

    void IHitbox11BridgeRuntime.ResetStats(bool clearHistory) =>
        ResetStats(archivePrevious: false, clearHistory: clearHistory);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;

            try { _bridge?.Dispose(); } catch { }
            _bridge = null;

            try { HitInfApi.Detach(_apiHost); } catch { }
            try { _apiHost?.Dispose(); } catch { }
            _apiHost = null;
            _started = false;
        }
    }

    private void TryAttachBridge(Type? slDataApiRegistryType)
    {
        if (!Config.SlDataApiBridgeEnabled)
            return;

        try
        {
            _bridge = slDataApiRegistryType == null
                ? new HitInfSlDataApiBridge(this, registryType: null, version: "1.0.0")
                : new HitInfSlDataApiBridge(this, slDataApiRegistryType, version: "1.0.0");
            _bridge.Attach();
        }
        catch (Exception ex)
        {
            Hitbox11Log.Warn($"[HitINF] 可选 SLDataAPI 桥接启动失败，继续以独立模式运行: {ex.Message}");
            try { _bridge?.Dispose(); } catch { }
            _bridge = null;
        }
    }

    private void TryNotifyHud(HitboxPlayerKey victim, HitboxClassification classification, double damage)
    {
        if (!HudConfig.Enabled || !_hudRuntimeAvailable)
            return;

        try
        {
            HudSession.RecordHit(
                victim.ResolveStorageKey(),
                victim.Nickname,
                classification,
                damage,
                HudConfig);
        }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] 独立 HUD 状态更新失败（忽略）: {ex.Message}");
        }
    }

    private string ResolveFineCaptureStatus()
    {
        if (!IsEnabled)
            return "disabled";
        if (IsHitregEventActive || IsFinePatched)
            return "active";
        return "unavailable";
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(HitInfStandaloneRuntime));
    }
}
