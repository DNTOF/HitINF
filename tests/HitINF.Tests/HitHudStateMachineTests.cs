// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using HitINF.DisplayKit;
using HitINF.Services;
using Xunit;

namespace HitINF.Tests;

public sealed class HitHudStateMachineTests : IDisposable
{
    public HitHudStateMachineTests()
    {
        Hitbox11Localization.SetLanguage("zh-CN");
    }

    public void Dispose()
    {
        Hitbox11Localization.SetLanguage("zh-CN");
    }

    [Fact]
    public void ConfigDefaults_AndHotReloadDiff_AreValidAndNotRestartOnly()
    {
        var defaults = new Hitbox11Config();
        Assert.True(defaults.DisplayKitHudEnabled);
        Assert.Equal(5.0f, defaults.DisplayKitHudDurationSeconds);
        Assert.Equal(0.7f, defaults.DisplayKitHudFadeInSeconds);
        Assert.Equal(0.5f, defaults.DisplayKitHudFadeOutSeconds);
        Assert.Equal(50, defaults.DisplayKitHudSortOrder);
        Assert.Equal(1.0f, defaults.DisplayKitHudScale);

        string[] expectedKeys =
        {
            "display_kit_hud_duration_seconds",
            "display_kit_hud_enabled",
            "display_kit_hud_fade_in_seconds",
            "display_kit_hud_fade_out_seconds",
            "display_kit_hud_scale",
            "display_kit_hud_sort_order",
        };

        foreach (string key in expectedKeys)
            Assert.DoesNotContain(key, Hitbox11ConfigReloadDiff.RestartOnly);

        var changed = Hitbox11ConfigReloadDiff.Clone(defaults);
        changed.DisplayKitHudEnabled = false;
        changed.DisplayKitHudDurationSeconds = 7.5f;
        changed.DisplayKitHudFadeInSeconds = 0.4f;
        changed.DisplayKitHudFadeOutSeconds = 0.9f;
        changed.DisplayKitHudSortOrder = 80;
        changed.DisplayKitHudScale = 1.2f;

        Hitbox11ConfigReloadResult diff = Hitbox11ConfigReloadDiff.Compare(defaults, changed, defaults);
        Assert.Empty(diff.RestartRequired);
        Assert.Equal(expectedKeys, diff.Applied);
    }

    [Fact]
    public void FromConfig_ClampsRanges_AndRecoversNonFiniteValues()
    {
        var low = new Hitbox11Config
        {
            DisplayKitHudDurationSeconds = 0.05f,
            DisplayKitHudFadeInSeconds = -2.0f,
            DisplayKitHudFadeOutSeconds = -1.0f,
            DisplayKitHudScale = 0.1f,
            DisplayKitHudSortOrder = -10,
        };
        HitHudConfig clampedLow = HitHudConfig.FromConfig(low);
        Assert.Equal(0.5f, clampedLow.DurationSeconds);
        Assert.Equal(0.0f, clampedLow.FadeInSeconds);
        Assert.Equal(0.0f, clampedLow.FadeOutSeconds);
        Assert.Equal(0.6f, clampedLow.Scale);
        Assert.Equal(-10, clampedLow.SortOrder);

        var high = new Hitbox11Config
        {
            DisplayKitHudDurationSeconds = 999f,
            DisplayKitHudFadeInSeconds = 20f,
            DisplayKitHudFadeOutSeconds = 15f,
            DisplayKitHudScale = 5.0f,
        };
        HitHudConfig clampedHigh = HitHudConfig.FromConfig(high);
        Assert.Equal(30.0f, clampedHigh.DurationSeconds);
        Assert.Equal(5.0f, clampedHigh.FadeInSeconds);
        Assert.Equal(5.0f, clampedHigh.FadeOutSeconds);
        Assert.Equal(1.5f, clampedHigh.Scale);

        var nan = new Hitbox11Config
        {
            DisplayKitHudDurationSeconds = float.NaN,
            DisplayKitHudFadeInSeconds = float.PositiveInfinity,
            DisplayKitHudFadeOutSeconds = float.NegativeInfinity,
            DisplayKitHudScale = float.NaN,
        };
        HitHudConfig recovered = HitHudConfig.FromConfig(nan);
        Assert.Equal(5.0f, recovered.DurationSeconds);
        Assert.Equal(0.7f, recovered.FadeInSeconds);
        Assert.Equal(0.5f, recovered.FadeOutSeconds);
        Assert.Equal(1.0f, recovered.Scale);
    }

    [Fact]
    public void FadeIn_FollowsEaseOutCubic_Over0Point7Seconds()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        Assert.True(state.RecordHit("t1", "Alpha", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 28.0, cfg));
        Assert.Equal(HitHudPhase.FadingIn, state.Phase);
        Assert.Equal(0.0f, state.Opacity);

        float prev = state.Opacity;
        int changedCount = 0;
        for (int i = 1; i <= 14; i++)
        {
            HitHudTickResult tick = state.Tick(HitHudConfig.TickIntervalSeconds, cfg);
            Assert.True(tick.Opacity >= prev);
            Assert.False(tick.Completed);
            if (tick.OpacityChanged)
                changedCount++;
            prev = tick.Opacity;

            if (i == 7)
            {
                // t = 0.35 / 0.7 = 0.5 => EaseOutCubic(0.5) = 1 - 0.125 = 0.875
                Assert.Equal(0.875f, tick.Opacity, 3);
                Assert.Equal(HitHudPhase.FadingIn, tick.Phase);
                Assert.True(tick.OpacityChanged);
            }

            if (i == 14)
            {
                Assert.Equal(1.0f, tick.Opacity);
                Assert.True(tick.OpacityChanged);
            }
        }

        Assert.True(changedCount >= 10);
        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
    }

    [Fact]
    public void FadeInZero_EntersHoldingImmediately()
    {
        var cfg = new HitHudConfig(true, 5.0f, 0.0f, 0.5f, 50, 1.0f);
        var state = new HitHudSessionState();

        Assert.True(state.RecordHit("t1", "Bravo", new HitboxClassification(HitboxCoarse.Head, HitboxStatsPolicy.FineHead, HitboxStatsPolicy.SourceName), 60.0, cfg));
        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);
        Assert.Equal(HitHudZoneVisualState.LatestHeadshot, state.GetZoneVisualState(HitHudZone.Head));

        HitHudTickResult tick = state.Tick(0.05f, cfg);
        Assert.False(tick.OpacityChanged);
        Assert.Equal(1.0f, tick.Opacity);
    }

    [Fact]
    public void Holding_StaysConstantOpacity_WithoutRedundantUpdates()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Charlie", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineStomach, HitboxStatsPolicy.SourceName), 22.0, cfg);
        state.Tick(0.7f, cfg);
        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);

        // 4.95 秒常亮停留：每 0.05s 步进均不应触发透明度变更包
        for (int i = 0; i < 99; i++)
        {
            HitHudTickResult tick = state.Tick(HitHudConfig.TickIntervalSeconds, cfg);
            Assert.Equal(HitHudPhase.Holding, tick.Phase);
            Assert.Equal(1.0f, tick.Opacity);
            Assert.False(tick.OpacityChanged);
            Assert.False(tick.Completed);
        }
    }

    [Fact]
    public void ConsecutiveHitDuringFadeIn_DoesNotResetOpacity_AndExtendsHold()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Delta", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 25.0, cfg);
        state.Tick(0.35f, cfg);
        float opacityBeforeSecondHit = state.Opacity;
        Assert.Equal(0.875f, opacityBeforeSecondHit, 3);

        // 渐显途中继续命中同一目标腹部
        state.RecordHit("t1", "Delta", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineStomach, HitboxStatsPolicy.SourceName), 20.0, cfg);

        Assert.Equal(HitHudPhase.FadingIn, state.Phase);
        Assert.Equal(opacityBeforeSecondHit, state.Opacity, 4);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
        Assert.Equal(2, state.TargetHitCount);
        Assert.Equal(45.0, state.TargetTotalDamage, 3);
        Assert.Equal(HitHudZoneVisualState.PreviouslyHit, state.GetZoneVisualState(HitHudZone.Chest));
        Assert.Equal(HitHudZoneVisualState.LatestHit, state.GetZoneVisualState(HitHudZone.Stomach));

        // 剩余 0.35s 到达常亮
        state.Tick(0.35f, cfg);
        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);
    }

    [Fact]
    public void ConsecutiveHitDuringHold_UpdatesZones_AccumulatesStats_AndExtendsTimer()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Echo", new HitboxClassification(HitboxCoarse.Limb, HitboxStatsPolicy.FineLeftThigh, HitboxStatsPolicy.SourceGeometry), 18.0, cfg);
        state.Tick(0.7f, cfg);
        state.Tick(3.5f, cfg);
        Assert.Equal(1.5f, state.HoldRemaining, 3);

        // 常亮期间爆头命中
        state.RecordHit("t1", "Echo", new HitboxClassification(HitboxCoarse.Head, HitboxStatsPolicy.FineHead, HitboxStatsPolicy.SourceName), 54.0, cfg);

        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
        Assert.Equal(2, state.TargetHitCount);
        Assert.Equal(72.0, state.TargetTotalDamage, 3);
        Assert.Equal(HitHudZoneVisualState.PreviouslyHit, state.GetZoneVisualState(HitHudZone.LeftThigh));
        Assert.Equal(HitHudZoneVisualState.LatestHeadshot, state.GetZoneVisualState(HitHudZone.Head));

        HitHudTickResult nextTick = state.Tick(0.05f, cfg);
        Assert.False(nextTick.OpacityChanged);
    }

    [Fact]
    public void SwitchingTarget_ResetsZoneHighlightsAndTotals_WithoutOpacityFlash()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "TargetOne", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 30.0, cfg);
        state.Tick(0.7f, cfg);
        state.RecordHit("t1", "TargetOne", new HitboxClassification(HitboxCoarse.Limb, HitboxStatsPolicy.FineRightUpperArm, HitboxStatsPolicy.SourceName), 20.0, cfg);
        state.Tick(2.0f, cfg);

        // 切换为新目标 t2
        state.RecordHit("t2", "TargetTwo", new HitboxClassification(HitboxCoarse.Limb, HitboxStatsPolicy.FineLeftCalf, HitboxStatsPolicy.SourceName), 15.0, cfg);

        Assert.Equal(HitHudPhase.Holding, state.Phase);
        Assert.Equal(1.0f, state.Opacity);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
        Assert.Equal("t2", state.TargetKey);
        Assert.Equal(1, state.TargetHitCount);
        Assert.Equal(15.0, state.TargetTotalDamage, 3);

        // 旧目标高亮部位全部清空
        Assert.Equal(HitHudZoneVisualState.Unhit, state.GetZoneVisualState(HitHudZone.Chest));
        Assert.Equal(HitHudZoneVisualState.Unhit, state.GetZoneVisualState(HitHudZone.RightUpperArm));
        Assert.Equal(HitHudZoneVisualState.LatestHit, state.GetZoneVisualState(HitHudZone.LeftCalf));
    }

    [Fact]
    public void CoarseFallback_MapsZonesProperly_AndLocalizesLabels()
    {
        HitHudPolicy.ResolveZonesForHit(
            new HitboxClassification(HitboxCoarse.Body, null, HitboxStatsPolicy.SourceNative),
            out HitHudZone[] bodyZones,
            out bool bodyFallback);
        Assert.True(bodyFallback);
        Assert.Equal(new[] { HitHudZone.Chest, HitHudZone.Stomach }, bodyZones);

        HitHudPolicy.ResolveZonesForHit(
            new HitboxClassification(HitboxCoarse.Limb, null, HitboxStatsPolicy.SourceNative),
            out HitHudZone[] limbZones,
            out bool limbFallback);
        Assert.True(limbFallback);
        Assert.Equal(8, limbZones.Length);

        HitHudPolicy.ResolveZonesForHit(
            new HitboxClassification(HitboxCoarse.Head, null, HitboxStatsPolicy.SourceNative),
            out HitHudZone[] headZones,
            out bool headFallback);
        Assert.True(headFallback);
        Assert.Equal(new[] { HitHudZone.Head }, headZones);

        var state = new HitHudSessionState();
        state.RecordHit("t1", "VeryLongPlayerNicknameHere", new HitboxClassification(HitboxCoarse.Body, null, HitboxStatsPolicy.SourceNative), 28.4, HitHudConfig.Default);

        Hitbox11Localization.SetLanguage("zh-CN");
        Assert.Equal("VeryLongPla…", state.BuildTargetText());
        Assert.Contains("躯干", state.BuildHitDetailText());
        Assert.Contains("+28", state.BuildHitDetailText());
        Assert.Contains("粗分区", state.BuildSummaryText());

        Hitbox11Localization.SetLanguage("en");
        Assert.Contains("Torso", state.BuildHitDetailText());
        Assert.Contains("+28", state.BuildHitDetailText());
        Assert.Contains("Coarse", state.BuildSummaryText());
        Assert.Equal("R. Upper Arm", HitHudPolicy.GetZoneLabel(HitHudZone.RightUpperArm));
        Assert.Equal("L. Calf", HitHudPolicy.GetZoneLabel(HitHudZone.LeftCalf));
    }

    [Fact]
    public void NormalExpiration_FadesOutSmoothly_Over0Point5Seconds_ThenCompletes()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Foxtrot", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 28.0, cfg);
        state.Tick(0.7f, cfg);
        Assert.Equal(HitHudPhase.Holding, state.Phase);

        // 满 5.0 秒到期后，推进 0.05s 应进入 FadingOut 且透明度平稳下降
        HitHudTickResult enterFadeOut = state.Tick(5.05f, cfg);
        Assert.Equal(HitHudPhase.FadingOut, enterFadeOut.Phase);
        Assert.True(enterFadeOut.OpacityChanged);
        Assert.False(enterFadeOut.Completed);
        Assert.Equal(0.9f, enterFadeOut.Opacity, 3);

        // 继续推进 0.40s（累计 0.45s）
        HitHudTickResult nearEnd = state.Tick(0.40f, cfg);
        Assert.Equal(HitHudPhase.FadingOut, nearEnd.Phase);
        Assert.Equal(0.1f, nearEnd.Opacity, 3);
        Assert.False(nearEnd.Completed);

        // 最后 0.05s 完成渐隐并触发 Completed
        HitHudTickResult done = state.Tick(0.05f, cfg);
        Assert.Equal(HitHudPhase.Finished, done.Phase);
        Assert.Equal(0.0f, done.Opacity);
        Assert.True(done.OpacityChanged);
        Assert.True(done.Completed);
    }

    [Fact]
    public void FadeOutZero_CompletesImmediatelyWhenHoldExpires()
    {
        var cfg = new HitHudConfig(true, 1.0f, 0.0f, 0.0f, 50, 1.0f);
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Golf", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 20.0, cfg);
        HitHudTickResult done = state.Tick(1.0f, cfg);
        Assert.Equal(HitHudPhase.Finished, done.Phase);
        Assert.Equal(0.0f, done.Opacity);
        Assert.True(done.Completed);
    }

    [Fact]
    public void HitDuringFadeOut_CancelsFadeOut_RecoversSmoothlyFromCurrentOpacity_AndExtendsTimer()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "Hotel", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 24.0, cfg);
        state.Tick(0.7f, cfg);
        state.Tick(5.0f, cfg);
        state.Tick(0.3f, cfg); // fade-out 0.3 / 0.5 => Opacity = 0.4

        Assert.Equal(HitHudPhase.FadingOut, state.Phase);
        Assert.Equal(0.4f, state.Opacity, 3);

        // 同目标命中：立刻取消渐隐，从 0.4 按比例 0.7 * (1 - 0.4) = 0.42s 平滑补回 1.0
        state.RecordHit("t1", "Hotel", new HitboxClassification(HitboxCoarse.Limb, HitboxStatsPolicy.FineRightForearm, HitboxStatsPolicy.SourceName), 16.0, cfg);

        Assert.Equal(HitHudPhase.FadingIn, state.Phase);
        Assert.Equal(0.4f, state.Opacity, 3);
        Assert.Equal(0.4f, state.TransitionStartOpacity, 3);
        Assert.Equal(0.42f, state.TransitionDuration, 3);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
        Assert.Equal(2, state.TargetHitCount);
        Assert.Equal(40.0, state.TargetTotalDamage, 3);
        Assert.Equal(HitHudZoneVisualState.PreviouslyHit, state.GetZoneVisualState(HitHudZone.Chest));
        Assert.Equal(HitHudZoneVisualState.LatestHit, state.GetZoneVisualState(HitHudZone.RightForearm));

        // 一半恢复时间：0.4 + 0.6 * EaseOutCubic(0.5) = 0.4 + 0.6 * 0.875 = 0.925
        HitHudTickResult midRecover = state.Tick(0.21f, cfg);
        Assert.Equal(HitHudPhase.FadingIn, midRecover.Phase);
        Assert.Equal(0.925f, midRecover.Opacity, 3);
        Assert.True(midRecover.OpacityChanged);

        // 完成恢复后进入完整 5.0 秒常亮停留
        HitHudTickResult recovered = state.Tick(0.21f, cfg);
        Assert.Equal(HitHudPhase.Holding, recovered.Phase);
        Assert.Equal(1.0f, recovered.Opacity);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
    }

    [Fact]
    public void NewTargetHitDuringFadeOut_ResetsHighlightsAndRecoversWithoutFlash()
    {
        HitHudConfig cfg = HitHudConfig.Default;
        var state = new HitHudSessionState();

        state.RecordHit("t1", "OldTarget", new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName), 30.0, cfg);
        state.Tick(0.7f, cfg);
        state.Tick(5.25f, cfg); // fade-out 0.25 / 0.5 => Opacity = 0.5
        Assert.Equal(HitHudPhase.FadingOut, state.Phase);
        Assert.Equal(0.5f, state.Opacity, 3);

        state.RecordHit("t2", "NewTarget", new HitboxClassification(HitboxCoarse.Head, HitboxStatsPolicy.FineHead, HitboxStatsPolicy.SourceName), 55.0, cfg);

        Assert.Equal(HitHudPhase.FadingIn, state.Phase);
        Assert.Equal(0.5f, state.Opacity, 3);
        Assert.Equal(0.35f, state.TransitionDuration, 3);
        Assert.Equal(5.0f, state.HoldRemaining, 3);
        Assert.Equal("t2", state.TargetKey);
        Assert.Equal(1, state.TargetHitCount);
        Assert.Equal(55.0, state.TargetTotalDamage, 3);
        Assert.Equal(HitHudZoneVisualState.Unhit, state.GetZoneVisualState(HitHudZone.Chest));
        Assert.Equal(HitHudZoneVisualState.LatestHeadshot, state.GetZoneVisualState(HitHudZone.Head));
    }

    [Fact]
    public void RecordHit_RejectsInvalidDamage()
    {
        var state = new HitHudSessionState();
        var cls = new HitboxClassification(HitboxCoarse.Body, HitboxStatsPolicy.FineChest, HitboxStatsPolicy.SourceName);
        Assert.False(state.RecordHit("t1", "Bad", cls, 0.0, HitHudConfig.Default));
        Assert.False(state.RecordHit("t1", "Bad", cls, -5.0, HitHudConfig.Default));
        Assert.False(state.RecordHit("t1", "Bad", cls, double.NaN, HitHudConfig.Default));
        Assert.False(state.RecordHit("t1", "Bad", cls, double.PositiveInfinity, HitHudConfig.Default));
        Assert.Equal(HitHudPhase.Idle, state.Phase);
    }

    [Fact]
    public void LayoutMetrics_SilhouetteStaysCompactAndMarginsAvoidNativeHud()
    {
        HitHudLayoutMetrics metrics = HitHudPolicy.ComputeLayout(1.0f);
        Assert.InRange(metrics.SilhouetteWidth, 40f, 60f);
        Assert.InRange(metrics.SilhouetteHeight, 108f, 116f);
        Assert.InRange(metrics.HudWidth, 100f, 130f);
        Assert.Equal(24f, metrics.MarginRight);
        Assert.Equal(130f, metrics.MarginBottom);

        HitHudLayoutMetrics scaled = HitHudPolicy.ComputeLayout(2.5f);
        Assert.Equal(1.5f, scaled.Scale);
        Assert.Equal(HitHudSilhouetteData.BaseHeight * 1.5f, scaled.SilhouetteHeight, 3);
    }

    [Fact]
    public void SilhouetteData_CoversAll11ZonesWithValidScanlineSlices()
    {
        HitHudSilhouetteSlice[] slices = HitHudSilhouetteData.Slices;
        Assert.InRange(slices.Length, 90, 140);

        int[] counts = new int[HitHudPolicy.ZoneCount];
        foreach (HitHudSilhouetteSlice sl in slices)
        {
            int idx = (int)sl.Zone;
            Assert.InRange(idx, 0, HitHudPolicy.ZoneCount - 1);
            counts[idx]++;

            Assert.True(sl.Width > 0f);
            Assert.True(sl.Height > 0f);
            Assert.True(sl.X >= 0f && sl.X + sl.Width <= HitHudSilhouetteData.BaseWidth + 0.5f);
            Assert.True(sl.Y >= 0f && sl.Y + sl.Height <= HitHudSilhouetteData.BaseHeight + 0.5f);
            Assert.True(sl.TopRadius >= 0f && sl.BottomRadius >= 0f);
        }

        for (int z = 0; z < HitHudPolicy.ZoneCount; z++)
            Assert.True(counts[z] >= 4, $"Zone {(HitHudZone)z} should have curved scanline slices, got {counts[z]}");
    }

    [Fact]
    public void CompactFooterLine_FormatsConciseNicknameHitsAndDamage()
    {
        var state = new HitHudSessionState();
        state.RecordHit("t1", "D-9341", new HitboxClassification(HitboxCoarse.Limb, HitboxStatsPolicy.FineRightThigh, HitboxStatsPolicy.SourceName), 18.0, HitHudConfig.Default);

        Hitbox11Localization.SetLanguage("zh-CN");
        Assert.Equal("D-9341 · 1发 共18", state.BuildCompactFooterText());

        Hitbox11Localization.SetLanguage("en");
        Assert.Equal("D-9341 · 1h 18", state.BuildCompactFooterText());
    }

    [Fact]
    public void IdlePhaseTick_DoesNotReportOpacityChanged()
    {
        var state = new HitHudSessionState();
        HitHudTickResult tick = state.Tick(0.05f, HitHudConfig.Default);
        Assert.False(tick.OpacityChanged);
        Assert.Equal(HitHudPhase.Idle, tick.Phase);
        Assert.Equal(0f, tick.Opacity);
        Assert.False(tick.Completed);
    }

    [Fact]
    public void TruncateNickname_PreservesUtf16SurrogatePairsWithoutSplitting()
    {
        // 5 ASCII chars + 1 emoji (2 UTF-16 code units) + extra text, truncated to maxChars=7
        string raw = "Alpha😀Beta";
        string truncated = HitHudPolicy.TruncateNickname(raw, maxChars: 7);
        Assert.EndsWith("…", truncated);
        for (int i = 0; i < truncated.Length; i++)
            Assert.False(char.IsHighSurrogate(truncated[i]) && (i + 1 >= truncated.Length || !char.IsLowSurrogate(truncated[i + 1])));
    }
}
