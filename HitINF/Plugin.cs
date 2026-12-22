// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using HitINF.Api;
using HitINF.Bridge;
using HitINF.Capture;
#if SCPSL15
using HitINF.DisplayKit;
#endif
using HitINF.Services;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Features.Console;

namespace HitINF;

/// <summary>
/// HitINF 独立 LabAPI 插件入口：
///   - 统计人类枪械 11 区细分命中（头、胸、腹、左右上臂、左右前臂、左右大腿、左右小腿）；
///   - 通过 <see cref="HitInfApi"/> 向第三方 LabAPI 插件开放强类型快照查询与实时命中事件；
///   - 不依赖 SLDataAPI 即可独立运行；同进程存在 SLDataAPI 且允许桥接时自动挂载为 hitinf；
///   - DisplayKit HUD 初始化失败时不影响 11 区统计与公开 API。
/// </summary>
public sealed class Plugin : LabApi.Loader.Features.Plugins.Plugin<Hitbox11Config>
{
    public static Plugin? Instance { get; private set; }

    private Hitbox11Config? _startupConfig;
    private HitInfSlDataApiBridge? _bridge;
    private HitInfApiHost? _apiHost;

    public override string Name => "HitINF";
    public override string Description => "独立人体 11 区细分枪械命中统计与公开事件库（支持 Harmony / 原生事件与可选 SLDataAPI 桥接）";
    public override string Author => "DNT_OF";
    public override Version Version => new Version(1, 0, 0);
#if SCPSL15
    public override Version RequiredApiVersion => new Version(2, 0, 0);
#else
    public override Version RequiredApiVersion => new Version(1, 1, 7);
#endif

    public override void Enable()
    {
        Instance = this;
        Hitbox11Config cfg = Config ?? new Hitbox11Config();
        _startupConfig = Hitbox11ConfigReloadDiff.Clone(cfg);

        Hitbox11Log.SetSink(new LabApiHitbox11LogSink());
        Hitbox11Log.Configure(cfg.LogLevel, cfg.Debug);

        if (!Hitbox11Localization.SetLanguage(cfg.Language))
            Hitbox11Log.Warn($"[HitINF] 配置 language 值非法: \"{cfg.Language}\"，本次按 zh-CN 处理。");

        HitboxStatsBridge.Enable(cfg);
#if SCPSL15
        try
        {
            HitboxDisplayKitHudService.Enable(cfg);
        }
        catch (Exception ex)
        {
            Hitbox11Log.Warn($"[HitINF] DisplayKit HUD 初始化失败，11 区统计与公开 API 继续独立运行: {ex.Message}");
        }
#endif

        LabApi.Events.Handlers.ServerEvents.WaitingForPlayers += OnWaitingForPlayers;
        LabApi.Events.Handlers.ServerEvents.RoundStarted += OnRoundStarted;
        LabApi.Events.Handlers.ServerEvents.RoundEnded += OnRoundEnded;

        _apiHost = new HitInfApiHost(new LiveHitInfRuntime(this));
        HitInfApi.Attach(_apiHost);

        if (cfg.SlDataApiBridgeEnabled)
        {
            try
            {
                var runtime = new LiveHitbox11BridgeRuntime(this);
                _bridge = new HitInfSlDataApiBridge(runtime, Version.ToString(3));
                _bridge.Attach();
            }
            catch (Exception ex)
            {
                Hitbox11Log.Warn($"[HitINF] 可选 SLDataAPI 桥接启动失败，继续以独立模式运行: {ex.Message}");
                SafeExecute(() => _bridge?.Dispose());
                _bridge = null;
            }
        }

        Hitbox11Log.Info($"[HitINF] 插件已启用（enabled={cfg.HitboxStatsEnabled}, fine={HitboxStatsBridge.ResolveFineCaptureStatus()}, bridge={_bridge?.Mode.ToString() ?? "Standalone"}）");
    }

    public override void Disable()
    {
        SafeExecute(() => _bridge?.Dispose());
        _bridge = null;

        SafeExecute(() => HitInfApi.Detach(_apiHost));
        SafeExecute(() => _apiHost?.Dispose());
        _apiHost = null;

        SafeExecute(() => LabApi.Events.Handlers.ServerEvents.WaitingForPlayers -= OnWaitingForPlayers);
        SafeExecute(() => LabApi.Events.Handlers.ServerEvents.RoundStarted -= OnRoundStarted);
        SafeExecute(() => LabApi.Events.Handlers.ServerEvents.RoundEnded -= OnRoundEnded);

#if SCPSL15
        SafeExecute(HitboxDisplayKitHudService.Disable);
#endif
        SafeExecute(HitboxStatsBridge.Disable);

        Hitbox11Log.Info("[HitINF] 插件已停用。");
        Hitbox11Log.SetSink(null);
        _startupConfig = null;
        Instance = null;
    }

    public override void LoadConfigs()
    {
        Hitbox11Config? before = Instance == this ? Config : null;
        base.LoadConfigs();

        if (Instance != this || before == null || Config == null)
            return;

        try
        {
            Hitbox11ConfigReloadResult diff = Hitbox11ConfigReloadDiff.Compare(before, Config, _startupConfig);
            Hitbox11Log.Configure(Config.LogLevel, Config.Debug);
            if (!Hitbox11Localization.SetLanguage(Config.Language))
                Hitbox11Log.Warn($"[HitINF] 热重载 language 值非法: \"{Config.Language}\"，已回退 zh-CN。");

            HitboxStatsBridge.OnConfigReloaded(Config);
#if SCPSL15
            try { HitboxDisplayKitHudService.OnConfigReloaded(Config); }
            catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] DisplayKit HUD 热重载异常（忽略）: {ex.Message}"); }
#endif
            if (diff.Applied.Count > 0)
                Hitbox11Log.Info($"[HitINF] 配置已热重载并立即生效: {string.Join(", ", diff.Applied)}");
            if (diff.RestartRequired.Count > 0)
                Hitbox11Log.Warn($"[HitINF] 以下配置需重启服务器生效: {string.Join(", ", diff.RestartRequired)}");
        }
        catch (Exception ex)
        {
            Hitbox11Log.Error($"[HitINF] 配置热重载异常（已兜底）: {ex.Message}");
        }
    }

    private static void OnWaitingForPlayers()
    {
        try { HitboxStatsBridge.OnWaitingForPlayers(); }
        catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] WaitingForPlayers 异常（忽略）: {ex.Message}"); }
#if SCPSL15
        try { HitboxDisplayKitHudService.OnWaitingForPlayers(); }
        catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] DisplayKit HUD WaitingForPlayers 异常（忽略）: {ex.Message}"); }
#endif
    }

    private static void OnRoundStarted()
    {
        try { HitboxStatsBridge.OnRoundStarted(); }
        catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] RoundStarted 异常（忽略）: {ex.Message}"); }
    }

    private static void OnRoundEnded(RoundEndedEventArgs ev)
    {
        try { HitboxStatsBridge.OnRoundEnded(); }
        catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] RoundEnded 异常（忽略）: {ex.Message}"); }
#if SCPSL15
        try { HitboxDisplayKitHudService.OnRoundEnded(); }
        catch (Exception ex) { Hitbox11Log.Debug($"[HitINF] DisplayKit HUD RoundEnded 异常（忽略）: {ex.Message}"); }
#endif
    }

    private static void SafeExecute(Action action)
    {
        try { action(); }
        catch { }
    }

    private sealed class LabApiHitbox11LogSink : IHitbox11LogSink
    {
        public void Debug(string message) => Logger.Debug(message, true);
        public void Info(string message) => Logger.Info(message);
        public void Warn(string message) => Logger.Warn(message);
        public void Error(string message) => Logger.Error(message);
    }

    private sealed class LiveHitInfRuntime : IHitInfRuntimeProvider
    {
        private readonly Plugin _plugin;

        public LiveHitInfRuntime(Plugin plugin)
        {
            _plugin = plugin;
        }

        public HitboxStatsService Service => HitboxStatsBridge.Service;
        public bool IsEnabled => HitboxStatsBridge.IsEnabled;
        public bool IsFinePatched => HitboxFineHintPatch.IsPatched;
        public bool IsHitregEventActive => HitboxStatsBridge.IsHitregEventActive;
        public string FineCaptureStatus => HitboxStatsBridge.ResolveFineCaptureStatus();
        public bool RoundStarted => HitboxStatsBridge.RoundStarted;
        public BridgeMode BridgeMode => _plugin._bridge?.Mode ?? BridgeMode.Standalone;

        public void ResetStats(bool archivePrevious = false, bool clearHistory = false) =>
            HitboxStatsBridge.Reset(archivePrevious: archivePrevious, clearHistory: clearHistory);
    }

    private sealed class LiveHitbox11BridgeRuntime : IHitbox11BridgeRuntime
    {
        private readonly Plugin _plugin;

        public LiveHitbox11BridgeRuntime(Plugin plugin)
        {
            _plugin = plugin;
        }

        public Hitbox11Config Config => _plugin.Config ?? new Hitbox11Config();
        public HitboxStatsService Service => HitboxStatsBridge.Service;
        public bool IsEnabled => HitboxStatsBridge.IsEnabled;
        public bool IsFinePatched => HitboxFineHintPatch.IsPatched;
        public bool IsHitregEventActive => HitboxStatsBridge.IsHitregEventActive;
        public string FineCaptureStatus => HitboxStatsBridge.ResolveFineCaptureStatus();
        public bool RoundStarted => HitboxStatsBridge.RoundStarted;
        public void ResetStats(bool clearHistory = false) => HitboxStatsBridge.Reset(archivePrevious: false, clearHistory: clearHistory);
    }
}
