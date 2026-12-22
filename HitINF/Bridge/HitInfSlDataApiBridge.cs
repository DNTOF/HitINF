// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using HitINF.Bridge;
using HitINF.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HitINF.Bridge;

/// <summary>
/// 供 SLDataAPI 桥接适配器访问 HitINF 运行时状态的抽象契约（解耦 Unity / Harmony 便于独立测试）。
/// </summary>
public interface IHitbox11BridgeRuntime
{
    Hitbox11Config Config { get; }
    HitboxStatsService Service { get; }
    bool IsEnabled { get; }
    bool IsFinePatched { get; }
    bool IsHitregEventActive { get; }
    string FineCaptureStatus { get; }
    bool RoundStarted { get; }
    void ResetStats(bool clearHistory = false);
}

/// <summary>
/// HitINF 专属 SLDataAPI 桥接适配器：
///   - 以 ID <c>hitinf</c> 注册 statusCallback、只读路由（status / stats / summary）与动作路由（reset）；
///   - 未检测到 SLDataAPI 时静默以独立模式运行，零异常、零强引用。
/// </summary>
public sealed class HitInfSlDataApiBridge : IDisposable
{
    public const string PluginId = "hitinf";
    public const string PluginName = "HitINF";

    private readonly IHitbox11BridgeRuntime _runtime;
    private readonly string _version;
    private readonly SlDataApiBridgeAdapter _adapter;

    public BridgeMode Mode => _adapter.Mode;
    public bool IsAttached => _adapter.IsAttached;

    public HitInfSlDataApiBridge(
        IHitbox11BridgeRuntime runtime,
        string version = "1.0.0",
        IBridgeLogger? logger = null)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version;
        _adapter = new SlDataApiBridgeAdapter(logger ?? Hitbox11Log.AsBridgeLogger());
    }

    /// <summary>支持注入模拟 Registry 类型的构造函数（传 null 强制进入独立模式，便于单测）。</summary>
    public HitInfSlDataApiBridge(
        IHitbox11BridgeRuntime runtime,
        Type? registryType,
        string version = "1.0.0",
        IBridgeLogger? logger = null)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version;
        _adapter = new SlDataApiBridgeAdapter(registryType, logger ?? Hitbox11Log.AsBridgeLogger());
    }

    public BridgeAttachResult Attach()
    {
        if (!_runtime.Config.SlDataApiBridgeEnabled)
        {
            if (_adapter.IsAttached)
                _adapter.Detach();
            return BridgeAttachResult.Standalone();
        }

        var registration = new BridgeRegistration
        {
            Id = PluginId,
            Name = PluginName,
            Version = _version,
            Capabilities = new[]
            {
                "hitbox.11zone",
                "hitbox.stats",
                "hitbox.summary",
            },
            StatusCallback = BuildStatusJson,
            Routes = new[]
            {
                new BridgeRoute
                {
                    Path = "status",
                    Handler = _ => BuildStatusJson(),
                },
                new BridgeRoute
                {
                    Path = "stats",
                    Handler = HandleStatsRoute,
                },
                new BridgeRoute
                {
                    Path = "summary",
                    Handler = _ => _runtime.Service.BuildCompactSummary(_runtime.IsEnabled).ToString(Formatting.None),
                },
            },
            Actions = new[]
            {
                new BridgeAction
                {
                    Path = "reset",
                    Description = "Clear current round hitbox statistics (optional body: {\"clear_history\": true|false})",
                    Handler = HandleResetAction,
                },
            },
        };

        return _adapter.TryAttach(registration);
    }

    public bool Detach() => _adapter.Detach();

    public void Dispose() => _adapter.Dispose();

    public string BuildStatusJson()
    {
        var m = _runtime.Service.GetOverviewMetrics();
        var obj = new JObject
        {
            ["ok"] = true,
            ["plugin"] = PluginId,
            ["version"] = _version,
            ["bridge_mode"] = _adapter.Mode.ToString(),
            ["enabled"] = _runtime.IsEnabled,
            ["fine_capture"] = _runtime.FineCaptureStatus,
            ["fine_harmony_enabled"] = _runtime.Config.EnableFineHarmonyPatch,
            ["fine_patched"] = _runtime.IsFinePatched,
            ["hitreg_event_active"] = _runtime.IsHitregEventActive,
            ["round_started"] = _runtime.RoundStarted,
            ["total_hits"] = m.TotalHits,
            ["fine_hits"] = m.FineHits,
            ["coarse_only_hits"] = m.CoarseOnlyHits,
            ["headshot_rate"] = m.HeadshotRate,
            ["granularity"] = m.Granularity,
            ["tracked_players"] = m.TrackedPlayers,
            ["history_rounds"] = _runtime.Service.HistoryCount,
            ["lang"] = Hitbox11Localization.Language,
        };
        return obj.ToString(Formatting.None);
    }

    private string HandleStatsRoute(string queryOrPath)
    {
        if (!HitboxStatsQuery.TryParseQueryString(queryOrPath, out HitboxStatsQuery query, out string? errorMessage))
        {
            return new JObject
            {
                ["success"] = false,
                ["code"] = Hitbox11Localization.CodeInvalidArgument,
                ["message"] = errorMessage ?? Hitbox11Localization.T("无效查询参数", "Invalid query parameter"),
                ["lang"] = Hitbox11Localization.Language,
            }.ToString(Formatting.None);
        }

        JObject snap = _runtime.Service.BuildSnapshot(
            filterPlayerId: query.PlayerId,
            filterUserId: query.UserId,
            includeRecent: query.IncludeRecent,
            enabled: _runtime.IsEnabled,
            fineCaptureStatus: _runtime.FineCaptureStatus,
            roundStarted: _runtime.RoundStarted);

        return snap.ToString(Formatting.None);
    }

    private string HandleResetAction(BridgeActionContext ctx)
    {
        bool clearHistory = false;
        string rawBody = string.IsNullOrWhiteSpace(ctx.RawBody) ? "{}" : ctx.RawBody;
        try
        {
            JObject body = JObject.Parse(rawBody);
            JToken? tok = body["clear_history"];
            if (tok != null && tok.Type != JTokenType.Null)
            {
                if (tok.Type != JTokenType.Boolean)
                    throw new BridgeActionException("field 'clear_history' must be a boolean", 400);
                clearHistory = tok.Value<bool>();
            }
        }
        catch (BridgeActionException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new BridgeActionException("request body must be a valid JSON object", 400);
        }

        _runtime.ResetStats(clearHistory);
        var root = new JObject
        {
            ["ok"] = true,
            ["reset"] = true,
            ["clear_history"] = clearHistory,
            ["caller"] = ctx.CallerName,
            ["lang"] = Hitbox11Localization.Language,
        };
        return root.ToString(Formatting.None);
    }
}
