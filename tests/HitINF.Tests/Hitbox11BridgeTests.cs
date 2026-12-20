// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;
using HitINF.Bridge;
using HitINF;
using HitINF.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace HitINF.Tests;

public sealed class Hitbox11BridgeTests : IDisposable
{
    public Hitbox11BridgeTests()
    {
        Hitbox11Localization.SetLanguage("zh-CN");
        Hitbox11Log.SetSink(null);
        Hitbox11Log.Configure("Info", false);
        FakeHitboxRegistry.Clear();
        FakeLegacyHitboxRegistry.Clear();
    }

    public void Dispose()
    {
        Hitbox11Log.SetSink(null);
        Hitbox11Log.Configure("Info", false);
        Hitbox11Localization.SetLanguage("zh-CN");
        FakeHitboxRegistry.Clear();
        FakeLegacyHitboxRegistry.Clear();
    }

    // ────────────── 模拟 SLDataAPI Registry（精确对齐 PluginEndpointRegistry） ──────────────

    public sealed class AdaptedRoute
    {
        public string Path { get; set; } = "";
        public Func<AdaptedRouteRequest, string?>? Handler { get; set; }
    }

    public sealed class AdaptedRouteRequest
    {
        public string PluginId { get; set; } = "";
        public string Path { get; set; } = "";
        public string Query { get; set; } = "";
    }

    public sealed class AdaptedAction
    {
        public string Path { get; set; } = "";
        public string Description { get; set; } = "";
        public Func<AdaptedActionRequest, string?>? Handler { get; set; }
    }

    public sealed class AdaptedActionRequest
    {
        public string PluginId { get; set; } = "";
        public string Path { get; set; } = "";
        public string BodyJson { get; set; } = "{}";
        public string Actor { get; set; } = "";
        public string Transport { get; set; } = "";
    }

    public sealed class AdaptedActionException : Exception
    {
        public int StatusCode { get; }
        public AdaptedActionException(string message, int statusCode = 400) : base(message) => StatusCode = statusCode;
    }

    public sealed class RegistryEntry
    {
        public string Id = "";
        public string Name = "";
        public string Version = "";
        public string[] Capabilities = Array.Empty<string>();
        public Func<string?>? StatusCallback;
        public List<AdaptedRoute> Routes = new();
        public List<AdaptedAction> Actions = new();
    }

    public static class FakeHitboxRegistry
    {
        private static readonly Dictionary<string, RegistryEntry> Map = new(StringComparer.OrdinalIgnoreCase);

        public static void Clear() => Map.Clear();
        public static RegistryEntry? Get(string id) => Map.TryGetValue(id, out var e) ? e : null;

        public static bool TryRegister(
            string id,
            string name,
            string version,
            IEnumerable<string>? capabilities,
            Func<string?>? statusCallback,
            IEnumerable<AdaptedRoute>? routes,
            out string error)
        {
            error = "";
            if (Map.ContainsKey(id))
            {
                error = $"duplicate id '{id}'";
                return false;
            }
            Map[id] = new RegistryEntry
            {
                Id = id,
                Name = name,
                Version = version,
                Capabilities = capabilities?.ToArray() ?? Array.Empty<string>(),
                StatusCallback = statusCallback,
                Routes = routes?.ToList() ?? new List<AdaptedRoute>(),
            };
            return true;
        }

        public static bool TryRegisterActions(string id, IEnumerable<AdaptedAction>? actions, out string error)
        {
            error = "";
            if (!Map.TryGetValue(id, out var e))
            {
                error = "not registered";
                return false;
            }
            e.Actions = actions?.ToList() ?? new List<AdaptedAction>();
            return true;
        }

        public static bool Unregister(string id) => Map.Remove(id);
    }

    public static class FakeLegacyHitboxRegistry
    {
        private static readonly Dictionary<string, RegistryEntry> Map = new(StringComparer.OrdinalIgnoreCase);

        public static void Clear() => Map.Clear();
        public static RegistryEntry? Get(string id) => Map.TryGetValue(id, out var e) ? e : null;

        public static bool TryRegister(
            string id,
            string name,
            string version,
            IEnumerable<string>? capabilities,
            Func<string?>? statusCallback,
            IEnumerable<AdaptedRoute>? routes,
            out string error)
        {
            error = "";
            Map[id] = new RegistryEntry
            {
                Id = id,
                Name = name,
                Version = version,
                Capabilities = capabilities?.ToArray() ?? Array.Empty<string>(),
                StatusCallback = statusCallback,
                Routes = routes?.ToList() ?? new List<AdaptedRoute>(),
            };
            return true;
        }

        public static bool Unregister(string id) => Map.Remove(id);
    }

    private sealed class FakeHitboxRuntime : IHitbox11BridgeRuntime
    {
        public Hitbox11Config Config { get; }
        public HitboxStatsService Service { get; }
        public bool IsEnabled => Config.HitboxStatsEnabled;
        public bool IsFinePatched { get; set; } = true;
        public bool IsHitregEventActive { get; set; }
        public string FineCaptureStatus => !IsEnabled ? "disabled" : (IsFinePatched || IsHitregEventActive ? "active" : "unavailable");
        public bool RoundStarted { get; set; } = true;

        public FakeHitboxRuntime(Hitbox11Config config)
        {
            Config = config;
            Service = new HitboxStatsService(
                maxPlayers: config.MaxPlayers,
                maxWeapons: config.MaxWeapons,
                maxRecent: config.MaxRecent,
                maxHistoryRounds: config.MaxHistoryRounds);
        }

        public void ResetStats(bool clearHistory = false) => Service.Reset(clearHistory);
    }

    private sealed class MemoryHitboxLogSink : IHitbox11LogSink
    {
        public List<string> Entries { get; } = new();
        public void Debug(string message) => Entries.Add("DEBUG:" + message);
        public void Info(string message) => Entries.Add("INFO:" + message);
        public void Warn(string message) => Entries.Add("WARN:" + message);
        public void Error(string message) => Entries.Add("ERROR:" + message);
    }

    // ──────────────────── 测试用例 ────────────────────

    [Fact]
    public void StandaloneConfigAndLog_InitializeWithExpectedDefaults()
    {
        var cfg = new Hitbox11Config();
        Assert.True(cfg.HitboxStatsEnabled);
        Assert.True(cfg.EnableFineHarmonyPatch);
        Assert.False(cfg.HitboxFineUseHitregEvent);
        Assert.Equal(250L, cfg.FineEventPairWindowMs);
        Assert.Equal(32, cfg.FineEventMaxPerPair);
        Assert.Equal(512, cfg.FineEventQueueLimit);
        Assert.Equal(5, cfg.MaxHistoryRounds);
        Assert.Equal("Info", cfg.LogLevel);
        Assert.True(cfg.SlDataApiBridgeEnabled);

        var sink = new MemoryHitboxLogSink();
        Hitbox11Log.SetSink(sink);
        Hitbox11Log.Configure("Warn", debugFlag: false);
        Hitbox11Log.Debug("skip");
        Hitbox11Log.Info("skip");
        Hitbox11Log.Warn("hello\nworld");
        Assert.Single(sink.Entries);
        Assert.Equal(@"WARN:hello\nworld", sink.Entries[0]);
    }

    [Fact]
    public void Bridge_WhenSlDataApiAbsentOrDisabled_DegradesSilentlyToStandalone()
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = true };
        var runtime = new FakeHitboxRuntime(cfg);

        using (var bridge = new HitInfSlDataApiBridge(runtime, registryType: null, version: "1.0.0"))
        {
            BridgeAttachResult res = bridge.Attach();
            Assert.Equal(BridgeMode.Standalone, res.Mode);
            Assert.False(bridge.IsAttached);
            Assert.False(bridge.Detach());
        }

        cfg.SlDataApiBridgeEnabled = false;
        using (var bridge = new HitInfSlDataApiBridge(runtime, typeof(FakeHitboxRegistry), version: "1.0.0"))
        {
            BridgeAttachResult res = bridge.Attach();
            Assert.Equal(BridgeMode.Standalone, res.Mode);
            Assert.Null(FakeHitboxRegistry.Get(HitInfSlDataApiBridge.PluginId));
        }
    }

    [Fact]
    public void Bridge_WhenAttachedToSimulatedRegistry_ExposesStatusStatsSummaryAndReset()
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = true, MaxHistoryRounds = 3 };
        var runtime = new FakeHitboxRuntime(cfg);

        var p1 = new HitboxPlayerKey(10, "u10@steam", "Shooter");
        var p2 = new HitboxPlayerKey(20, "u20@steam", "Target");

        // Archive one historical round first
        runtime.Service.RecordHit(p1, p2, "GunAK", 30.0, HitboxCoarse.Body, new HitboxFineHint("Chest"));
        runtime.Service.ArchiveCurrentRound("active");
        runtime.Service.Reset(clearHistory: false);

        // Current round 11-zone hits
        runtime.Service.RecordHit(p1, p2, "GunE11SR", 80.0, HitboxCoarse.Head, new HitboxFineHint("Head"));
        runtime.Service.RecordHit(p1, p2, "GunE11SR", 25.0, HitboxCoarse.Body, new HitboxFineHint("Arm.L", 5, 0.69, -0.23));
        runtime.Service.RecordHit(p2, p1, "GunFSP9", 20.0, HitboxCoarse.Limb, new HitboxFineHint("Thigh.R", 12, 0.39, 0.13));

        using var bridge = new HitInfSlDataApiBridge(runtime, typeof(FakeHitboxRegistry), version: "1.0.0");
        BridgeAttachResult res = bridge.Attach();
        Assert.Equal(BridgeMode.AttachedFull, res.Mode);
        Assert.True(bridge.IsAttached);

        RegistryEntry? entry = FakeHitboxRegistry.Get("hitinf");
        Assert.NotNull(entry);
        Assert.Equal("HitINF", entry!.Name);
        Assert.Contains("hitbox.11zone", entry.Capabilities);

        // 1. statusCallback
        JObject statusCb = JObject.Parse(entry.StatusCallback!()!);
        Assert.True(statusCb["ok"]!.Value<bool>());
        Assert.Equal("hitinf", statusCb["plugin"]!.ToString());
        Assert.True(statusCb["enabled"]!.Value<bool>());
        Assert.Equal("active", statusCb["fine_capture"]!.ToString());
        Assert.True(statusCb["fine_patched"]!.Value<bool>());
        Assert.Equal(3, statusCb["total_hits"]!.Value<int>());
        Assert.Equal(3, statusCb["fine_hits"]!.Value<int>());
        Assert.Equal(1, statusCb["history_rounds"]!.Value<int>());

        // 2. Route: status
        AdaptedRoute statusRoute = entry.Routes.Single(r => r.Path == "status");
        JObject statusResp = JObject.Parse(statusRoute.Handler!(new AdaptedRouteRequest { PluginId = "hitinf", Path = "status" })!);
        Assert.Equal(3, statusResp["total_hits"]!.Value<int>());

        // 3. Route: stats (all players + filtered by player_id + recent=1 + invalid player_id)
        AdaptedRoute statsRoute = entry.Routes.Single(r => r.Path == "stats");
        JObject allStats = JObject.Parse(statsRoute.Handler!(new AdaptedRouteRequest { PluginId = "hitinf", Path = "stats" })!);
        Assert.True(allStats["success"]!.Value<bool>());
        Assert.Equal(3, allStats["summary"]!["total_hits"]!.Value<int>());
        Assert.Equal(1, allStats["summary"]!["fine"]!["left_upper_arm"]!["hits"]!.Value<int>());
        Assert.Equal(1, allStats["summary"]!["fine"]!["right_thigh"]!["hits"]!.Value<int>());
        Assert.Equal(2, ((JArray)allStats["players"]!).Count);

        JObject filteredStats = JObject.Parse(statsRoute.Handler!(new AdaptedRouteRequest
        {
            PluginId = "hitinf",
            Path = "stats",
            Query = "player_id=10&recent=1",
        })!);
        Assert.Single((JArray)filteredStats["players"]!);
        Assert.Equal(10, filteredStats["players"]![0]!["player_id"]!.Value<int>());
        Assert.Equal(3, ((JArray)filteredStats["recent"]!).Count);

        JObject badStats = JObject.Parse(statsRoute.Handler!(new AdaptedRouteRequest
        {
            PluginId = "hitinf",
            Path = "stats",
            Query = "player_id=notanumber",
        })!);
        Assert.False(badStats["success"]!.Value<bool>());
        Assert.Equal(Hitbox11Localization.CodeInvalidArgument, badStats["code"]!.ToString());

        // 4. Route: summary
        AdaptedRoute summaryRoute = entry.Routes.Single(r => r.Path == "summary");
        JObject summaryResp = JObject.Parse(summaryRoute.Handler!(new AdaptedRouteRequest { PluginId = "hitinf", Path = "summary" })!);
        Assert.True(summaryResp["enabled"]!.Value<bool>());
        Assert.Equal(3, summaryResp["total_hits"]!.Value<int>());
        Assert.Equal("fine", summaryResp["granularity"]!.ToString());

        // 5. Action: reset (default preserves history; clear_history=true clears history; bad JSON throws 400)
        AdaptedAction resetAction = entry.Actions.Single(a => a.Path == "reset");
        JObject resetResp = JObject.Parse(resetAction.Handler!(new AdaptedActionRequest
        {
            PluginId = "hitinf",
            Path = "reset",
            Actor = "admin-key",
            BodyJson = "{}",
        })!);
        Assert.True(resetResp["ok"]!.Value<bool>());
        Assert.True(resetResp["reset"]!.Value<bool>());
        Assert.Equal("admin-key", resetResp["caller"]!.ToString());
        Assert.Equal(0, runtime.Service.BuildCompactSummary()["total_hits"]!.Value<int>());
        Assert.Equal(1, runtime.Service.HistoryCount);

        JObject clearHistoryResp = JObject.Parse(resetAction.Handler!(new AdaptedActionRequest
        {
            PluginId = "hitinf",
            Path = "reset",
            Actor = "root",
            BodyJson = "{\"clear_history\":true}",
        })!);
        Assert.True(clearHistoryResp["clear_history"]!.Value<bool>());
        Assert.Equal(0, runtime.Service.HistoryCount);

        var badEx = Assert.Throws<AdaptedActionException>(() => resetAction.Handler!(new AdaptedActionRequest
        {
            PluginId = "hitinf",
            Path = "reset",
            BodyJson = "{\"clear_history\":\"bad\"}",
        }));
        Assert.Equal(400, badEx.StatusCode);

        // Detach cleans up
        Assert.True(bridge.Detach());
        Assert.Null(FakeHitboxRegistry.Get("hitinf"));
    }

    [Fact]
    public void Bridge_WithLegacyRegistryWithoutActions_DegradesGracefullyToReadOnly()
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = true };
        var runtime = new FakeHitboxRuntime(cfg);

        using var bridge = new HitInfSlDataApiBridge(runtime, typeof(FakeLegacyHitboxRegistry), version: "1.0.0");
        BridgeAttachResult res = bridge.Attach();

        Assert.Equal(BridgeMode.AttachedReadOnly, res.Mode);
        Assert.True(bridge.IsAttached);

        RegistryEntry? entry = FakeLegacyHitboxRegistry.Get("hitinf");
        Assert.NotNull(entry);
        Assert.Equal(3, entry!.Routes.Count);
        Assert.Empty(entry.Actions);

        Assert.True(bridge.Detach());
        Assert.Null(FakeLegacyHitboxRegistry.Get("hitinf"));
    }

    [Theory]
    [InlineData("player_id=%ZZ")]
    [InlineData("player_id=%2")]
    [InlineData("player_id=%")]
    [InlineData("userid=%E0%2")]
    [InlineData("%ZZ=1&player_id=10")]
    public void StatsRoute_MalformedPercentEncoding_ReturnsInvalidArgumentWithoutThrowing(string query)
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = true };
        var runtime = new FakeHitboxRuntime(cfg);
        using var bridge = new HitInfSlDataApiBridge(runtime, typeof(FakeHitboxRegistry), version: "1.0.0");
        Assert.Equal(BridgeMode.AttachedFull, bridge.Attach().Mode);

        AdaptedRoute statsRoute = FakeHitboxRegistry.Get("hitinf")!.Routes.Single(r => r.Path == "stats");
        JObject resp = JObject.Parse(statsRoute.Handler!(new AdaptedRouteRequest
        {
            PluginId = "hitinf",
            Path = "stats",
            Query = query,
        })!);

        Assert.False(resp["success"]!.Value<bool>());
        Assert.Equal(Hitbox11Localization.CodeInvalidArgument, resp["code"]!.ToString());
    }

    [Fact]
    public void Bridge_DisablingConfigAndReattaching_DetachesExistingRegistration()
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = true };
        var runtime = new FakeHitboxRuntime(cfg);
        using var bridge = new HitInfSlDataApiBridge(runtime, typeof(FakeHitboxRegistry), version: "1.0.0");

        Assert.Equal(BridgeMode.AttachedFull, bridge.Attach().Mode);
        Assert.NotNull(FakeHitboxRegistry.Get("hitinf"));

        cfg.SlDataApiBridgeEnabled = false;
        BridgeAttachResult res = bridge.Attach();
        Assert.Equal(BridgeMode.Standalone, res.Mode);
        Assert.False(bridge.IsAttached);
        Assert.Null(FakeHitboxRegistry.Get("hitinf"));
    }
}
