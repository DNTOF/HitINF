// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using HitINF.Api;
using HitINF.Bridge;
using HitINF.Services;
using Xunit;

namespace HitINF.Tests;

public sealed class HitInfApiTests : IDisposable
{
    public void Dispose()
    {
        HitInfApi.Detach();
    }

    private sealed class FakeHitInfRuntime : IHitInfRuntimeProvider
    {
        public HitboxStatsService Service { get; }
        public bool IsEnabled { get; set; } = true;
        public bool IsFinePatched { get; set; } = true;
        public bool IsHitregEventActive { get; set; } = true;
        public string FineCaptureStatus { get; set; } = "hitreg_event";
        public bool RoundStarted { get; set; } = true;
        public BridgeMode BridgeMode { get; set; } = BridgeMode.Standalone;

        public FakeHitInfRuntime(Func<DateTime>? utcNow = null)
        {
            Service = new HitboxStatsService(utcNow: utcNow);
        }

        public void ResetStats(bool archivePrevious = false, bool clearHistory = false)
        {
            if (archivePrevious)
                Service.ArchiveCurrentRound(FineCaptureStatus);
            Service.Reset(clearHistory: clearHistory);
        }
    }

    [Fact]
    public void TypedSnapshots_ReturnAccurate11ZonePlayerWeaponAndRecentData()
    {
        var fixedNow = new DateTime(2026, 12, 19, 13, 30, 0, DateTimeKind.Utc);
        var runtime = new FakeHitInfRuntime(() => fixedNow);
        using var host = new HitInfApiHost(runtime, () => fixedNow);

        var attacker = new HitboxPlayerKey(1, "attacker@steam", "Shooter");
        var victim = new HitboxPlayerKey(2, "victim@steam", "Target");

        runtime.Service.RecordHit(attacker, victim, "GunE11SR", 45.0, HitboxCoarse.Head, new HitboxFineHint("head"));
        runtime.Service.RecordHit(attacker, victim, "GunE11SR", 22.5, HitboxCoarse.Body, new HitboxFineHint("chest"));
        runtime.Service.RecordHit(attacker, victim, "GunCrossvec", 14.0, HitboxCoarse.Limb, new HitboxFineHint("left_calf"));

        HitInfStatusSnapshot status = host.GetStatusSnapshot();
        Assert.True(status.IsEnabled);
        Assert.Equal("hitreg_event", status.FineCaptureStatus);
        Assert.Equal(BridgeMode.Standalone, status.BridgeMode);
        Assert.Equal(fixedNow, status.CapturedAtUtc);

        HitZoneSummarySnapshot summary = host.GetSummarySnapshot();
        Assert.Equal(3, summary.TotalHits);
        Assert.Equal(81.5, summary.TotalDamage);
        Assert.Equal(3, summary.FineHits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineHead].Hits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineChest].Hits);
        Assert.Equal(1, summary.FineZones[HitboxStatsPolicy.FineLeftCalf].Hits);
        Assert.Equal("fine", summary.Granularity);

        PlayerHitStatsSnapshot? shooter = host.GetPlayerSnapshot(playerId: 1);
        Assert.NotNull(shooter);
        Assert.Equal("Shooter", shooter!.Nickname);
        Assert.Equal(3, shooter.Dealt.TotalHits);
        Assert.Equal(0, shooter.Taken.TotalHits);

        PlayerHitStatsSnapshot? target = host.GetPlayerSnapshot(userId: "victim@steam");
        Assert.NotNull(target);
        Assert.Equal(3, target!.Taken.TotalHits);
        Assert.Equal(1, target.Taken.FineZones[HitboxStatsPolicy.FineLeftCalf].Hits);

        Assert.Equal(2, host.GetAllPlayersSnapshot().Count);

        IReadOnlyList<WeaponHitStatsSnapshot> weapons = host.GetWeaponsSnapshot();
        Assert.Equal(2, weapons.Count);
        Assert.Equal("GunE11SR", weapons[0].Weapon);
        Assert.Equal(2, weapons[0].Hits);
        Assert.Equal(1, weapons[0].Headshots);

        IReadOnlyList<HitRecordSnapshot> recent = host.GetRecentHits(maxCount: 2);
        Assert.Equal(2, recent.Count);
        Assert.Equal(HitboxStatsPolicy.FineChest, recent[0].FineZone);
        Assert.Equal(HitboxStatsPolicy.FineLeftCalf, recent[1].FineZone);
    }

    [Fact]
    public void Events_DeliverHitArchivedAndResetWithExceptionIsolation()
    {
        var runtime = new FakeHitInfRuntime();
        using var host = new HitInfApiHost(runtime);

        var hits = new List<HitRecordedEventArgs>();
        int archivedCount = 0;
        int resetCount = 0;

        host.HitRecorded += _ => throw new InvalidOperationException("bad subscriber");
        host.HitRecorded += e => hits.Add(e);
        host.RoundStatsArchived += e =>
        {
            archivedCount++;
            Assert.Equal(1, e.Summary.TotalHits);
            Assert.Equal(1, e.HistoryCount);
        };
        host.StatsReset += e =>
        {
            resetCount++;
            Assert.False(e.ClearedHistory);
        };

        runtime.Service.RecordHit(
            new HitboxPlayerKey(10, "a@steam", "A"),
            new HitboxPlayerKey(20, "b@steam", "B"),
            "GunAK",
            30.0,
            HitboxCoarse.Body,
            new HitboxFineHint("stomach"));

        Assert.Single(hits);
        Assert.Equal(HitboxStatsPolicy.FineStomach, hits[0].Classification.FineZone);
        Assert.Equal("GunAK", hits[0].Weapon);

        host.ResetStats(archivePrevious: true, clearHistory: false);
        Assert.Equal(1, archivedCount);
        Assert.Equal(1, resetCount);
        Assert.Equal(0, host.GetSummarySnapshot().TotalHits);
        Assert.Single(host.GetHistorySnapshotJson());
    }

    [Fact]
    public void StaticFacade_AttachDetachClassifyAndForwardEvents()
    {
        HitInfApi.Detach();
        Assert.False(HitInfApi.IsAvailable);
        Assert.Null(HitInfApi.GetSummarySnapshot());

        // Classify works even when plugin is not attached
        HitboxClassification cls = HitInfApi.Classify(HitboxCoarse.Limb, new HitboxFineHint("right_forearm"));
        Assert.Equal(HitboxStatsPolicy.FineRightForearm, cls.FineZone);

        var runtime = new FakeHitInfRuntime();
        using var host = new HitInfApiHost(runtime);
        HitInfApi.Attach(host);

        int staticHits = 0;
        Action<HitRecordedEventArgs> handler = e =>
        {
            if (e.Classification.FineZone == HitboxStatsPolicy.FineHead)
                staticHits++;
        };
        HitInfApi.HitRecorded += handler;
        try
        {
            Assert.True(HitInfApi.IsAvailable);
            runtime.Service.RecordHit(
                new HitboxPlayerKey(1, "p1@steam", "P1"),
                new HitboxPlayerKey(2, "p2@steam", "P2"),
                "GunCOM18",
                55.0,
                HitboxCoarse.Head,
                new HitboxFineHint("head"));

            Assert.Equal(1, staticHits);
            Assert.Equal(1, HitInfApi.GetSummarySnapshot()!.TotalHits);
        }
        finally
        {
            HitInfApi.HitRecorded -= handler;
            HitInfApi.Detach(host);
        }

        Assert.False(HitInfApi.IsAvailable);
    }

    [Fact]
    public void StaticFacade_DetachWithOldHostDoesNotClearNewHost_AndDisposedHostStopsForwarding()
    {
        var rt1 = new FakeHitInfRuntime();
        var rt2 = new FakeHitInfRuntime();
        using var host1 = new HitInfApiHost(rt1);
        using var host2 = new HitInfApiHost(rt2);

        int host1Events = 0;
        host1.HitRecorded += _ => host1Events++;

        HitInfApi.Attach(host1);
        HitInfApi.Attach(host2);
        HitInfApi.Detach(host1);
        Assert.True(HitInfApi.IsAvailable);
        Assert.Same(host2, HitInfApi.Current);

        host1.Dispose();
        rt1.Service.RecordHit(
            new HitboxPlayerKey(1, "a@steam", "A"),
            new HitboxPlayerKey(2, "b@steam", "B"),
            "GunAK", 20.0, HitboxCoarse.Body, new HitboxFineHint("Chest"));
        Assert.Equal(0, host1Events);

        HitInfApi.Detach(host2);
        Assert.False(HitInfApi.IsAvailable);
    }
}
