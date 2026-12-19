// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using HitINF.Services;

namespace HitINF.DisplayKit;

/// <summary>11 区人形解剖示意图的部位枚举（按正面朝向视角排布）。</summary>
public enum HitHudZone
{
    Head = 0,
    Chest = 1,
    Stomach = 2,
    LeftUpperArm = 3,
    LeftForearm = 4,
    RightUpperArm = 5,
    RightForearm = 6,
    LeftThigh = 7,
    LeftCalf = 8,
    RightThigh = 9,
    RightCalf = 10,
}

/// <summary>单个解剖部位色块的视觉高亮状态。</summary>
public enum HitHudZoneVisualState
{
    Unhit = 0,
    PreviouslyHit = 1,
    LatestHit = 2,
    LatestHeadshot = 3,
}

/// <summary>单个玩家命中 HUD 会话的状态机阶段。</summary>
public enum HitHudPhase
{
    Idle = 0,
    FadingIn = 1,
    Holding = 2,
    FadingOut = 3,
    Finished = 4,
}

/// <summary>经运行时钳制与非有限值兜底后的 DisplayKit HUD 参数快照。</summary>
public readonly struct HitHudConfig
{
    public const bool DefaultEnabled = true;
    public const float DefaultDurationSeconds = 5.0f;
    public const float MinDurationSeconds = 0.5f;
    public const float MaxDurationSeconds = 30.0f;

    public const float DefaultFadeInSeconds = 0.7f;
    public const float MinFadeInSeconds = 0.0f;
    public const float MaxFadeInSeconds = 5.0f;

    public const float DefaultFadeOutSeconds = 0.5f;
    public const float MinFadeOutSeconds = 0.0f;
    public const float MaxFadeOutSeconds = 5.0f;

    public const int DefaultSortOrder = 50;

    public const float DefaultScale = 1.0f;
    public const float MinScale = 0.6f;
    public const float MaxScale = 1.5f;

    /// <summary>动画推进步长（20Hz，避免刷爆网络带宽）。</summary>
    public const float TickIntervalSeconds = 0.05f;

    /// <summary>触发透明度同步的最小变化阈值。</summary>
    public const float OpacityEpsilon = 0.004f;

    public bool Enabled { get; }
    public float DurationSeconds { get; }
    public float FadeInSeconds { get; }
    public float FadeOutSeconds { get; }
    public int SortOrder { get; }
    public float Scale { get; }

    public HitHudConfig(
        bool enabled,
        float durationSeconds,
        float fadeInSeconds,
        float fadeOutSeconds,
        int sortOrder,
        float scale)
    {
        Enabled = enabled;
        DurationSeconds = HitHudPolicy.SanitizeAndClamp(durationSeconds, DefaultDurationSeconds, MinDurationSeconds, MaxDurationSeconds);
        FadeInSeconds = HitHudPolicy.SanitizeAndClamp(fadeInSeconds, DefaultFadeInSeconds, MinFadeInSeconds, MaxFadeInSeconds);
        FadeOutSeconds = HitHudPolicy.SanitizeAndClamp(fadeOutSeconds, DefaultFadeOutSeconds, MinFadeOutSeconds, MaxFadeOutSeconds);
        SortOrder = sortOrder;
        Scale = HitHudPolicy.SanitizeAndClamp(scale, DefaultScale, MinScale, MaxScale);
    }

    public static HitHudConfig Default => new HitHudConfig(
        DefaultEnabled,
        DefaultDurationSeconds,
        DefaultFadeInSeconds,
        DefaultFadeOutSeconds,
        DefaultSortOrder,
        DefaultScale);

    public static HitHudConfig FromConfig(Hitbox11Config? cfg)
    {
        if (cfg == null)
            return Default;

        return new HitHudConfig(
            cfg.DisplayKitHudEnabled,
            cfg.DisplayKitHudDurationSeconds,
            cfg.DisplayKitHudFadeInSeconds,
            cfg.DisplayKitHudFadeOutSeconds,
            cfg.DisplayKitHudSortOrder,
            cfg.DisplayKitHudScale);
    }
}

/// <summary>按缩放倍率计算后的卡片与 11 区人形解剖色块布局尺寸（像素）。</summary>
public readonly struct HitHudLayoutMetrics
{
    public float Scale { get; }
    public float CardWidth { get; }
    public float MarginRight { get; }
    public float MarginBottom { get; }
    public float PaddingH { get; }
    public float PaddingV { get; }
    public float CardBorderRadius { get; }

    public float TargetFontSize { get; }
    public float HitDetailFontSize { get; }
    public float SummaryFontSize { get; }

    public float HeadSize { get; }
    public float HeadRadius { get; }
    public float ChestWidth { get; }
    public float ChestHeight { get; }
    public float StomachWidth { get; }
    public float StomachHeight { get; }
    public float UpperArmWidth { get; }
    public float UpperArmHeight { get; }
    public float ForearmWidth { get; }
    public float ForearmHeight { get; }
    public float ThighWidth { get; }
    public float ThighHeight { get; }
    public float CalfWidth { get; }
    public float CalfHeight { get; }

    public float PartGap { get; }
    public float SectionGap { get; }
    public float LimbGap { get; }
    public float PartRadius { get; }

    public HitHudLayoutMetrics(float scale)
    {
        Scale = HitHudPolicy.SanitizeAndClamp(scale, HitHudConfig.DefaultScale, HitHudConfig.MinScale, HitHudConfig.MaxScale);
        float s = Scale;

        CardWidth = 176f * s;
        MarginRight = 20f;
        MarginBottom = 135f;
        PaddingH = 9f * s;
        PaddingV = 7f * s;
        CardBorderRadius = 6f * s;

        TargetFontSize = 11f * s;
        HitDetailFontSize = 10.5f * s;
        SummaryFontSize = 9.5f * s;

        HeadSize = 24f * s;
        HeadRadius = 12f * s;
        ChestWidth = 40f * s;
        ChestHeight = 28f * s;
        StomachWidth = 36f * s;
        StomachHeight = 24f * s;
        UpperArmWidth = 14f * s;
        UpperArmHeight = 26f * s;
        ForearmWidth = 12f * s;
        ForearmHeight = 26f * s;
        ThighWidth = 16f * s;
        ThighHeight = 28f * s;
        CalfWidth = 14f * s;
        CalfHeight = 28f * s;

        PartGap = 2f * s;
        SectionGap = 3f * s;
        LimbGap = 4f * s;
        PartRadius = 4f * s;
    }
}

/// <summary>单次状态机推进结果。</summary>
public readonly struct HitHudTickResult
{
    public bool OpacityChanged { get; }
    public float Opacity { get; }
    public bool Completed { get; }
    public HitHudPhase Phase { get; }

    public HitHudTickResult(bool opacityChanged, float opacity, bool completed, HitHudPhase phase)
    {
        OpacityChanged = opacityChanged;
        Opacity = opacity;
        Completed = completed;
        Phase = phase;
    }
}

/// <summary>DisplayKit 11 区命中 HUD 纯逻辑策略与格式化辅助方法（零 Unity / LabAPI 依赖）。</summary>
public static class HitHudPolicy
{
    public const int ZoneCount = 11;

    private static readonly HitHudZone[] CoarseHeadZones = { HitHudZone.Head };
    private static readonly HitHudZone[] CoarseBodyZones = { HitHudZone.Chest, HitHudZone.Stomach };
    private static readonly HitHudZone[] CoarseLimbZones =
    {
        HitHudZone.LeftUpperArm,
        HitHudZone.LeftForearm,
        HitHudZone.RightUpperArm,
        HitHudZone.RightForearm,
        HitHudZone.LeftThigh,
        HitHudZone.LeftCalf,
        HitHudZone.RightThigh,
        HitHudZone.RightCalf,
    };

    public static float Clamp(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    public static float SanitizeAndClamp(float value, float fallback, float min, float max)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return Clamp(fallback, min, max);
        return Clamp(value, min, max);
    }

    public static HitHudLayoutMetrics ComputeLayout(float scale) => new HitHudLayoutMetrics(scale);

    /// <summary>EaseOutCubic 缓动曲线：<c>1 - (1 - t)^3</c>。</summary>
    public static float EaseOutCubic(float t)
    {
        float clamped = Clamp(t, 0f, 1f);
        float inv = 1f - clamped;
        return 1f - (inv * inv * inv);
    }

    public static bool TryMapFineZone(string? fineZone, out HitHudZone zone)
    {
        switch (fineZone)
        {
            case HitboxStatsPolicy.FineHead:
                zone = HitHudZone.Head;
                return true;
            case HitboxStatsPolicy.FineChest:
                zone = HitHudZone.Chest;
                return true;
            case HitboxStatsPolicy.FineStomach:
                zone = HitHudZone.Stomach;
                return true;
            case HitboxStatsPolicy.FineLeftUpperArm:
                zone = HitHudZone.LeftUpperArm;
                return true;
            case HitboxStatsPolicy.FineLeftForearm:
                zone = HitHudZone.LeftForearm;
                return true;
            case HitboxStatsPolicy.FineRightUpperArm:
                zone = HitHudZone.RightUpperArm;
                return true;
            case HitboxStatsPolicy.FineRightForearm:
                zone = HitHudZone.RightForearm;
                return true;
            case HitboxStatsPolicy.FineLeftThigh:
                zone = HitHudZone.LeftThigh;
                return true;
            case HitboxStatsPolicy.FineLeftCalf:
                zone = HitHudZone.LeftCalf;
                return true;
            case HitboxStatsPolicy.FineRightThigh:
                zone = HitHudZone.RightThigh;
                return true;
            case HitboxStatsPolicy.FineRightCalf:
                zone = HitHudZone.RightCalf;
                return true;
            default:
                zone = default;
                return false;
        }
    }

    public static void ResolveZonesForHit(
        HitboxClassification classification,
        out HitHudZone[] zones,
        out bool isCoarseFallback)
    {
        if (TryMapFineZone(classification.FineZone, out HitHudZone exact))
        {
            isCoarseFallback = false;
            zones = new[] { exact };
            return;
        }

        isCoarseFallback = true;
        switch (classification.Coarse)
        {
            case HitboxCoarse.Head:
                zones = (HitHudZone[])CoarseHeadZones.Clone();
                break;
            case HitboxCoarse.Limb:
                zones = (HitHudZone[])CoarseLimbZones.Clone();
                break;
            default:
                zones = (HitHudZone[])CoarseBodyZones.Clone();
                break;
        }
    }

    public static string GetZoneLabel(HitHudZone zone)
    {
        switch (zone)
        {
            case HitHudZone.Head: return Hitbox11Localization.T("头部", "Head");
            case HitHudZone.Chest: return Hitbox11Localization.T("胸部", "Chest");
            case HitHudZone.Stomach: return Hitbox11Localization.T("腹部", "Stomach");
            case HitHudZone.LeftUpperArm: return Hitbox11Localization.T("左上臂", "L. Upper Arm");
            case HitHudZone.LeftForearm: return Hitbox11Localization.T("左前臂", "L. Forearm");
            case HitHudZone.RightUpperArm: return Hitbox11Localization.T("右上臂", "R. Upper Arm");
            case HitHudZone.RightForearm: return Hitbox11Localization.T("右前臂", "R. Forearm");
            case HitHudZone.LeftThigh: return Hitbox11Localization.T("左大腿", "L. Thigh");
            case HitHudZone.LeftCalf: return Hitbox11Localization.T("左小腿", "L. Calf");
            case HitHudZone.RightThigh: return Hitbox11Localization.T("右大腿", "R. Thigh");
            case HitHudZone.RightCalf: return Hitbox11Localization.T("右小腿", "R. Calf");
            default: return Hitbox11Localization.T("躯干", "Torso");
        }
    }

    public static string GetHitZoneLabel(HitboxClassification classification)
    {
        if (TryMapFineZone(classification.FineZone, out HitHudZone exact))
            return GetZoneLabel(exact);

        switch (classification.Coarse)
        {
            case HitboxCoarse.Head: return Hitbox11Localization.T("头部", "Head");
            case HitboxCoarse.Limb: return Hitbox11Localization.T("四肢", "Limb");
            default: return Hitbox11Localization.T("躯干", "Torso");
        }
    }

    public static string TruncateNickname(string? nickname, int maxChars = 12)
    {
        int limit = maxChars > 1 ? maxChars : 1;
        string cleaned = (nickname ?? "").Replace("\r", "").Replace("\n", "").Trim();
        if (cleaned.Length == 0)
            return Hitbox11Localization.T("未知目标", "Unknown");

        if (cleaned.Length <= limit)
            return cleaned;

        if (limit == 1)
            return "…";

        return cleaned.Substring(0, limit - 1) + "…";
    }

    public static string FormatDamageValue(double damage)
    {
        if (!HitboxStatsPolicy.IsFinite(damage) || damage <= 0.0)
            return "0";

        if (damage >= 1.0)
            return Math.Round(damage, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

        return damage.ToString("0.0", CultureInfo.InvariantCulture);
    }

    public static string FormatDamageDelta(double damage) => "+" + FormatDamageValue(damage);

    public static string FormatHitDetailLine(HitboxClassification classification, double damage) =>
        GetHitZoneLabel(classification) + "  " + FormatDamageDelta(damage);

    public static string FormatSummaryLine(int hitCount, double totalDamage, bool isCoarseFallback)
    {
        string dmg = FormatDamageValue(totalDamage);
        string core = Hitbox11Localization.F(
            "命中 {0} · 累计 {1}",
            "Hits {0} · Total {1}",
            hitCount,
            dmg);

        if (!isCoarseFallback)
            return core;

        return core + Hitbox11Localization.T(" · 粗分区", " · Coarse");
    }
}

/// <summary>
/// 单个攻击者玩家 DisplayKit 11 区 HUD 的纯逻辑动画与命中累计状态机。
/// 支持：0.7s EaseOutCubic 渐显、5.0s 常亮停留、连续命中顺延不闪烁、切换目标重置部位高亮、
/// 0.5s 到期渐隐，以及渐隐中途命中立即按剩余比例平滑恢复并顺延计时。
/// </summary>
public sealed class HitHudSessionState
{
    private const float FloatTolerance = 1e-6f;
    private const float RecoverySnapEpsilon = 1e-4f;

    private int _hitZonesMask;
    private int _latestZonesMask;
    private float _lastReportedOpacity = -1f;

    public HitHudPhase Phase { get; private set; } = HitHudPhase.Idle;
    public float Opacity { get; private set; }
    public float HoldRemaining { get; private set; }

    public string TargetKey { get; private set; } = "";
    public string TargetNickname { get; private set; } = "";
    public int TargetHitCount { get; private set; }
    public double TargetTotalDamage { get; private set; }
    public double LastHitDamage { get; private set; }
    public HitboxClassification LastClassification { get; private set; }
    public bool LastHitIsCoarseFallback { get; private set; }
    public bool LastWasHeadshot { get; private set; }

    public float TransitionStartOpacity { get; private set; }
    public float TransitionDuration { get; private set; }
    public float TransitionElapsed { get; private set; }

    public bool RecordHit(
        string targetKey,
        string? targetNickname,
        HitboxClassification classification,
        double damage,
        HitHudConfig config)
    {
        if (!HitboxStatsPolicy.IsFinite(damage) || damage <= 0.0)
            return false;

        string normalizedKey = targetKey ?? "";
        string cleanedNickname = (targetNickname ?? "").Replace("\r", "").Replace("\n", "").Trim();

        bool sameActiveTarget =
            Phase != HitHudPhase.Idle &&
            Phase != HitHudPhase.Finished &&
            string.Equals(TargetKey, normalizedKey, StringComparison.Ordinal);

        if (sameActiveTarget)
        {
            TargetHitCount++;
            TargetTotalDamage += damage;
            if (cleanedNickname.Length > 0)
                TargetNickname = cleanedNickname;
        }
        else
        {
            _hitZonesMask = 0;
            TargetKey = normalizedKey;
            TargetNickname = cleanedNickname;
            TargetHitCount = 1;
            TargetTotalDamage = damage;
        }

        HitHudPolicy.ResolveZonesForHit(classification, out HitHudZone[] zones, out bool isCoarseFallback);
        int latestMask = 0;
        for (int i = 0; i < zones.Length; i++)
            latestMask |= 1 << (int)zones[i];

        _latestZonesMask = latestMask;
        _hitZonesMask |= latestMask;

        LastClassification = classification;
        LastHitIsCoarseFallback = isCoarseFallback;
        LastHitDamage = damage;
        LastWasHeadshot = classification.Coarse == HitboxCoarse.Head ||
                          string.Equals(classification.FineZone, HitboxStatsPolicy.FineHead, StringComparison.Ordinal);

        HoldRemaining = config.DurationSeconds;

        switch (Phase)
        {
            case HitHudPhase.Idle:
            case HitHudPhase.Finished:
                if (config.FadeInSeconds <= 0f)
                {
                    Phase = HitHudPhase.Holding;
                    Opacity = 1f;
                    TransitionStartOpacity = 1f;
                    TransitionDuration = 0f;
                    TransitionElapsed = 0f;
                }
                else
                {
                    Phase = HitHudPhase.FadingIn;
                    Opacity = 0f;
                    TransitionStartOpacity = 0f;
                    TransitionDuration = config.FadeInSeconds;
                    TransitionElapsed = 0f;
                }
                _lastReportedOpacity = Opacity;
                break;

            case HitHudPhase.FadingIn:
                // 渐显期间连续命中：绝不归零重播，仅在配置把 FadeInSeconds 改成 0 时立即补满
                if (config.FadeInSeconds <= 0f)
                {
                    Phase = HitHudPhase.Holding;
                    Opacity = 1f;
                    TransitionStartOpacity = 1f;
                    TransitionDuration = 0f;
                    TransitionElapsed = 0f;
                }
                break;

            case HitHudPhase.Holding:
                // 常亮期间连续命中：保持 1.0 不变，仅顺延 HoldRemaining
                Opacity = 1f;
                break;

            case HitHudPhase.FadingOut:
                // 渐隐中途命中：立刻取消渐隐，从当前透明度按剩余比例平滑补回 1.0
                float remaining = HitHudPolicy.Clamp(1f - Opacity, 0f, 1f);
                float recoveryDuration = config.FadeInSeconds * remaining;
                if (remaining <= RecoverySnapEpsilon || recoveryDuration <= RecoverySnapEpsilon)
                {
                    Phase = HitHudPhase.Holding;
                    Opacity = 1f;
                    TransitionStartOpacity = 1f;
                    TransitionDuration = 0f;
                    TransitionElapsed = 0f;
                }
                else
                {
                    Phase = HitHudPhase.FadingIn;
                    TransitionStartOpacity = Opacity;
                    TransitionDuration = recoveryDuration;
                    TransitionElapsed = 0f;
                }
                break;
        }

        return true;
    }

    public HitHudTickResult Tick(float deltaSeconds, HitHudConfig config)
    {
        if (deltaSeconds <= 0f || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
            return new HitHudTickResult(false, Opacity, Phase == HitHudPhase.Finished, Phase);

        float remainingDt = deltaSeconds;
        int guard = 0;

        while (remainingDt > 0f && guard++ < 8)
        {
            switch (Phase)
            {
                case HitHudPhase.FadingIn:
                    TransitionElapsed += remainingDt;
                    if (TransitionDuration <= 0f || TransitionElapsed >= TransitionDuration - FloatTolerance)
                    {
                        float overflow = TransitionElapsed - TransitionDuration;
                        Opacity = 1f;
                        Phase = HitHudPhase.Holding;
                        TransitionStartOpacity = 1f;
                        TransitionDuration = 0f;
                        TransitionElapsed = 0f;
                        remainingDt = overflow > FloatTolerance ? overflow : 0f;
                    }
                    else
                    {
                        float eased = HitHudPolicy.EaseOutCubic(TransitionElapsed / TransitionDuration);
                        Opacity = HitHudPolicy.Clamp(TransitionStartOpacity + ((1f - TransitionStartOpacity) * eased), 0f, 1f);
                        remainingDt = 0f;
                    }
                    break;

                case HitHudPhase.Holding:
                    Opacity = 1f;
                    HoldRemaining -= remainingDt;
                    if (HoldRemaining > FloatTolerance)
                    {
                        remainingDt = 0f;
                    }
                    else
                    {
                        float overflow = -HoldRemaining;
                        HoldRemaining = 0f;
                        if (config.FadeOutSeconds <= 0f)
                        {
                            Opacity = 0f;
                            Phase = HitHudPhase.Finished;
                            TransitionStartOpacity = 0f;
                            TransitionDuration = 0f;
                            TransitionElapsed = 0f;
                            remainingDt = 0f;
                        }
                        else
                        {
                            Phase = HitHudPhase.FadingOut;
                            TransitionStartOpacity = Opacity;
                            TransitionDuration = config.FadeOutSeconds;
                            TransitionElapsed = 0f;
                            remainingDt = overflow > FloatTolerance ? overflow : 0f;
                        }
                    }
                    break;

                case HitHudPhase.FadingOut:
                    TransitionElapsed += remainingDt;
                    if (TransitionDuration <= 0f || TransitionElapsed >= TransitionDuration - FloatTolerance)
                    {
                        Opacity = 0f;
                        Phase = HitHudPhase.Finished;
                        TransitionStartOpacity = 0f;
                        TransitionDuration = 0f;
                        TransitionElapsed = 0f;
                        remainingDt = 0f;
                    }
                    else
                    {
                        float progress = TransitionElapsed / TransitionDuration;
                        Opacity = HitHudPolicy.Clamp(TransitionStartOpacity * (1f - progress), 0f, 1f);
                        remainingDt = 0f;
                    }
                    break;

                default:
                    remainingDt = 0f;
                    break;
            }
        }

        bool opacityChanged =
            _lastReportedOpacity < 0f ||
            Math.Abs(Opacity - _lastReportedOpacity) >= HitHudConfig.OpacityEpsilon ||
            (Opacity == 1f && _lastReportedOpacity != 1f) ||
            (Opacity == 0f && _lastReportedOpacity != 0f);

        if (opacityChanged)
            _lastReportedOpacity = Opacity;

        return new HitHudTickResult(opacityChanged, Opacity, Phase == HitHudPhase.Finished, Phase);
    }

    public HitHudZoneVisualState GetZoneVisualState(HitHudZone zone)
    {
        int bit = 1 << (int)zone;
        if ((_latestZonesMask & bit) != 0)
            return LastWasHeadshot && zone == HitHudZone.Head
                ? HitHudZoneVisualState.LatestHeadshot
                : HitHudZoneVisualState.LatestHit;

        if ((_hitZonesMask & bit) != 0)
            return HitHudZoneVisualState.PreviouslyHit;

        return HitHudZoneVisualState.Unhit;
    }

    public string BuildTargetText() => HitHudPolicy.TruncateNickname(TargetNickname);

    public string BuildHitDetailText() => HitHudPolicy.FormatHitDetailLine(LastClassification, LastHitDamage);

    public string BuildSummaryText() => HitHudPolicy.FormatSummaryLine(TargetHitCount, TargetTotalDamage, LastHitIsCoarseFallback);
}
