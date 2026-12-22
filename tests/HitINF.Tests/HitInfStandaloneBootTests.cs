// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using HitINF.Api;
using HitINF.Bridge;
using HitINF.DisplayKit;
using HitINF.Services;
using Xunit;

namespace HitINF.Tests;

public sealed class HitInfStandaloneBootTests : IDisposable
{
    public HitInfStandaloneBootTests()
    {
        HitInfApi.Detach();
        Hitbox11Log.SetSink(null);
        Hitbox11Log.Configure("Info", false);
        Hitbox11Localization.SetLanguage("zh-CN");
    }

    public void Dispose()
    {
        HitInfApi.Detach();
        Hitbox11Log.SetSink(null);
        Hitbox11Log.Configure("Info", false);
        Hitbox11Localization.SetLanguage("zh-CN");
    }

    [Fact]
    public void StandaloneBoot_WithoutSlDataApiOrHudRuntime_Tracks11ZoneHitsAndExposesPublicApi()
    {
        using var runtime = new HitInfStandaloneRuntime();
        runtime.Start(slDataApiRegistryType: null, hudRuntimeAvailable: false);

        Assert.True(runtime.IsStarted);
        Assert.True(runtime.IsEnabled);
        Assert.Equal(BridgeMode.Standalone, runtime.BridgeMode);
        Assert.False(runtime.HudRuntimeAvailable);
        Assert.True(HitInfApi.IsAvailable);

        var attacker = new HitboxPlayerKey(1, "atk@steam", "Shooter");
        var victim = new HitboxPlayerKey(2, "vic@steam", "Target");

        HitboxClassification chest = runtime.RecordHit(
            attacker, victim, "GunE11SR", 28.0, HitboxCoarse.Body, new HitboxFineHint("chest"));
        HitboxClassification head = runtime.RecordHit(
            attacker, victim, "GunE11SR", 80.0, HitboxCoarse.Head, new HitboxFineHint("head"));
        HitboxClassification calf = runtime.RecordHit(
            attacker, victim, "GunCOM18", 14.0, HitboxCoarse.Limb, new HitboxFineHint("left_calf"));

        Assert.Equal(HitboxStatsPolicy.FineChest, chest.FineZone);
        Assert.Equal(HitboxStatsPolicy.FineHead, head.FineZone);
        Assert.Equal(HitboxStatsPolicy.FineLeftCalf, calf.FineZone);

        HitInfStatusSnapshot? status = HitInfApi.GetStatusSnapshot();
        Assert.NotNull(status);
        Assert.True(status!.IsEnabled);
        Assert.Equal(BridgeMode.Standalone, status.BridgeMode);

        HitZoneSummarySnapshot? summary = HitInfApi.GetSummarySnapshot();
        Assert.NotNull(summary);
        Assert.Equal(3, summary!.TotalHits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineChest].Hits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineHead].Hits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineLeftCalf].Hits);

        PlayerHitStatsSnapshot? player = HitInfApi.GetPlayerSnapshot(playerId: 1);
        Assert.NotNull(player);
        Assert.Equal(3, player!.Dealt.TotalHits);

        Assert.Equal(HitHudPhase.Idle, runtime.HudSession.Phase);
        Assert.Equal(0, runtime.HudSession.TargetHitCount);
    }

    [Fact]
    public void StandaloneBoot_DefaultConfig_EnablesHudTimingAndHoldDefaults()
    {
        using var runtime = new HitInfStandaloneRuntime();
        runtime.Start(hudRuntimeAvailable: true);

        Assert.True(runtime.HudEnabled);
        Assert.True(runtime.HudRuntimeAvailable);
        Assert.Equal(5.0f, runtime.HudConfig.DurationSeconds);
        Assert.Equal(0.7f, runtime.HudConfig.FadeInSeconds);
        Assert.Equal(0.5f, runtime.HudConfig.FadeOutSeconds);

        var attacker = new HitboxPlayerKey(7, "a@steam", "A");
        var victim = new HitboxPlayerKey(8, "b@steam", "B");
        runtime.RecordHit(attacker, victim, "GunAK", 24.0, HitboxCoarse.Body, new HitboxFineHint("stomach"));

        Assert.Equal(HitHudPhase.FadingIn, runtime.HudSession.Phase);
        Assert.Equal(0.0f, runtime.HudSession.Opacity);
        Assert.Equal(5.0f, runtime.HudSession.HoldRemaining, 3);

        runtime.HudSession.Tick(0.7f, runtime.HudConfig);
        Assert.Equal(HitHudPhase.Holding, runtime.HudSession.Phase);
        Assert.Equal(1.0f, runtime.HudSession.Opacity);

        runtime.RecordHit(attacker, victim, "GunAK", 18.0, HitboxCoarse.Limb, new HitboxFineHint("right_forearm"));
        Assert.Equal(HitHudPhase.Holding, runtime.HudSession.Phase);
        Assert.Equal(5.0f, runtime.HudSession.HoldRemaining, 3);
        Assert.Equal(2, runtime.HudSession.TargetHitCount);
        Assert.Equal(HitHudZoneVisualState.PreviouslyHit, runtime.HudSession.GetZoneVisualState(HitHudZone.Stomach));
        Assert.Equal(HitHudZoneVisualState.LatestHit, runtime.HudSession.GetZoneVisualState(HitHudZone.RightForearm));

        HitHudTickResult expired = runtime.HudSession.Tick(5.05f, runtime.HudConfig);
        Assert.Equal(HitHudPhase.FadingOut, expired.Phase);
        Assert.False(expired.Completed);

        HitHudTickResult done = runtime.HudSession.Tick(0.5f, runtime.HudConfig);
        Assert.Equal(HitHudPhase.Finished, done.Phase);
        Assert.True(done.Completed);
        Assert.Equal(0.0f, done.Opacity);
    }

    [Fact]
    public void StandaloneBoot_DisabledBridgeConfig_StaysStandaloneEvenIfRegistryTypeProvided()
    {
        var cfg = new Hitbox11Config { SlDataApiBridgeEnabled = false };
        using var runtime = new HitInfStandaloneRuntime(cfg);
        runtime.Start(slDataApiRegistryType: typeof(Hitbox11BridgeTests.FakeHitboxRegistry));

        Assert.Equal(BridgeMode.Standalone, runtime.BridgeMode);
        Assert.Null(Hitbox11BridgeTests.FakeHitboxRegistry.Get("hitinf"));
        Assert.True(HitInfApi.IsAvailable);
        Assert.Equal(BridgeMode.Standalone, HitInfApi.GetStatusSnapshot()!.BridgeMode);
    }

    [Fact]
    public void StandaloneBoot_OptionalBridgeAttachFailure_DoesNotBlockStatsOrApi()
    {
        using var runtime = new HitInfStandaloneRuntime();
        runtime.Start(slDataApiRegistryType: typeof(SlDataApiBridgeAdapterTests.FakeFailingRegistry));

        Assert.Equal(BridgeMode.Failed, runtime.BridgeMode);
        Assert.True(HitInfApi.IsAvailable);

        runtime.RecordHit(
            new HitboxPlayerKey(3, "c@steam", "C"),
            new HitboxPlayerKey(4, "d@steam", "D"),
            "GunFSP9",
            16.0,
            HitboxCoarse.Body,
            new HitboxFineHint("chest"));

        Assert.Equal(1, HitInfApi.GetSummarySnapshot()!.TotalHits);
        Assert.Equal(HitboxStatsPolicy.FineChest, HitInfApi.GetRecentHits(1)[0].FineZone);
    }

    [Fact]
    public void StandaloneBoot_HudDisabled_StillTracksHitsWithoutHudSession()
    {
        var cfg = new Hitbox11Config { DisplayKitHudEnabled = false };
        using var runtime = new HitInfStandaloneRuntime(cfg);
        runtime.Start(hudRuntimeAvailable: true);

        Assert.False(runtime.HudEnabled);
        Assert.False(runtime.HudRuntimeAvailable);

        runtime.RecordHit(
            new HitboxPlayerKey(11, "e@steam", "E"),
            new HitboxPlayerKey(12, "f@steam", "F"),
            "GunE11SR",
            30.0,
            HitboxCoarse.Head,
            new HitboxFineHint("head"));

        Assert.Equal(1, HitInfApi.GetSummarySnapshot()!.TotalHits);
        Assert.Equal(HitHudPhase.Idle, runtime.HudSession.Phase);
    }

    [Fact]
    public void PluginProject_HasNoHardReferenceToSlDataApiDll()
    {
        string csproj = File.ReadAllText(FindRepoFile("HitINF", "HitINF.csproj"));
        Assert.DoesNotContain("SLDataAPI", csproj, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SLDataAPI.dll", csproj, StringComparison.OrdinalIgnoreCase);

        string plugin = File.ReadAllText(FindRepoFile("HitINF", "Plugin.cs"));
        Assert.Contains("DisplayKit HUD 初始化失败", plugin);
        Assert.Contains("可选 SLDataAPI 桥接启动失败", plugin);
    }

    [Fact]
    public void HudLayout_RemainsBottomRightAndCompact()
    {
        HitHudLayoutMetrics metrics = HitHudPolicy.ComputeLayout(1.0f);
        Assert.Equal(24f, metrics.MarginRight);
        Assert.Equal(130f, metrics.MarginBottom);
        Assert.InRange(metrics.HudWidth, 100f, 130f);
        Assert.InRange(metrics.SilhouetteWidth, 40f, 60f);
        Assert.InRange(metrics.SilhouetteHeight, 108f, 116f);
    }

    private static string FindRepoFile(params string[] relativeParts)
    {
        DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(new[] { dir.FullName }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("Unable to locate " + string.Join("/", relativeParts));
    }
}
