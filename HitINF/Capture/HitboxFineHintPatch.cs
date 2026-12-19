// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HitINF.Services;
using HarmonyLib;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.Thirdperson;
using PlayerStatsSystem;
using UnityEngine;

namespace HitINF.Capture;

/// <summary>
/// 人体 11 区命中细分区采集 Harmony 前置补丁（独立 Harmony 实例 <c>com.hitinf</c>）。
/// </summary>
public static class HitboxFineHintPatch
{
    public const string HarmonyId = "com.hitinf";

    private static readonly object StateLock = new object();
    private static readonly object HintLock = new object();

    private static ConditionalWeakTable<DamageHandlerBase, HitboxFineHint> _hints =
        new ConditionalWeakTable<DamageHandlerBase, HitboxFineHint>();

    private static Harmony? _harmony;
    private static volatile bool _initialized;
    private static volatile bool _patched;

    public static bool IsPatched => _patched;

    public static string GetStatus(bool enabled, bool fineHarmonyEnabled = true)
    {
        if (!enabled || !fineHarmonyEnabled)
            return "disabled";
        return _patched ? "active" : "unavailable";
    }

    public static void Init()
    {
        lock (StateLock)
        {
            if (_initialized)
                return;
            _initialized = true;

            try
            {
                Type[] damageArgs = { typeof(float), typeof(DamageHandlerBase), typeof(Vector3) };
                MethodInfo? target = HitboxReflectionHelper.FindConcreteMethod(
                    typeof(HitboxIdentity),
                    "Damage",
                    damageArgs,
                    requiredPrefixParamTypes: damageArgs,
                    isStatic: false);

                if (target == null)
                {
                    Hitbox11Log.Warn("[HitINF] 未找到 HitboxIdentity.Damage(float, DamageHandlerBase, Vector3)，11 区细分区采集降级为原生粗分区。");
                    _patched = false;
                    return;
                }

                MethodInfo? prefix = typeof(HitboxFineHintPatch).GetMethod(
                    nameof(OnDamagePrefix),
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null)
                {
                    Hitbox11Log.Warn("[HitINF] 未找到细分区前置方法，11 区细分区采集不可用。");
                    _patched = false;
                    return;
                }

                _harmony = new Harmony(HarmonyId);
                _harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                _patched = true;
                Hitbox11Log.Debug("[HitINF] 11 区细分区 Harmony 前置补丁已安装。");
            }
            catch (Exception ex)
            {
                Hitbox11Log.Warn($"[HitINF] 11 区细分区 Harmony 初始化失败，降级为原生粗分区: {ex.Message}");
                if (_harmony != null)
                {
                    try { _harmony.UnpatchAll(HarmonyId); } catch { }
                    _harmony = null;
                }
                _patched = false;
            }
        }
    }

    public static void Shutdown()
    {
        lock (StateLock)
        {
            if (_harmony != null)
            {
                try { _harmony.UnpatchAll(HarmonyId); }
                catch { }
                _harmony = null;
            }
            _patched = false;
            _initialized = false;
        }

        lock (HintLock)
        {
            _hints = new ConditionalWeakTable<DamageHandlerBase, HitboxFineHint>();
        }
    }

    public static bool TryTakeHint(DamageHandlerBase? handler, out HitboxFineHint? hint)
    {
        hint = null;
        if (handler == null)
            return false;

        lock (HintLock)
        {
            if (_hints.TryGetValue(handler, out hint))
            {
                _hints.Remove(handler);
                return true;
            }
        }

        return false;
    }

    internal static HitboxFineHint? TryBuildHint(HitboxIdentity? hitbox, Vector3 exactPos)
    {
        if (hitbox == null)
            return null;

        CharacterModel? model = hitbox.CharacterModel;
        if (model == null)
            return null;

        ReferenceHub? victimHub = model.OwnerHub;
        if (victimHub == null || !victimHub.IsHuman())
            return null;
        if (HitboxStatsPolicy.IsExcludedVictimRole(victimHub.GetRoleId().ToString()))
            return null;

        string hitboxName = hitbox.name ?? "";
        int hitboxIndex = -1;
        try { hitboxIndex = hitbox.Index; }
        catch { hitboxIndex = -1; }

        double heightRatio = double.NaN;
        try { heightRatio = ComputeHeightRatio(model, exactPos); }
        catch { heightRatio = double.NaN; }

        double lateralMeters = double.NaN;
        try { lateralMeters = ComputeLateralMeters(model, exactPos); }
        catch { lateralMeters = double.NaN; }

        return new HitboxFineHint(hitboxName, hitboxIndex, heightRatio, lateralMeters);
    }

    private static bool OnDamagePrefix(HitboxIdentity __instance, DamageHandlerBase __1, Vector3 __2)
    {
        try
        {
            if (!HitboxStatsBridge.IsEnabled || !HitboxStatsBridge.IsFineHarmonyEnabled)
                return true;
#if SCPSL15
            if (HitboxStatsBridge.IsHitregEventActive)
                return true;
#endif

            if (__instance == null || __1 is not FirearmDamageHandler)
                return true;

            HitboxFineHint? hint = TryBuildHint(__instance, __2);
            if (hint == null)
                return true;

            lock (HintLock)
            {
                _hints.Remove(__1);
                _hints.Add(__1, hint);
            }
        }
        catch
        {
            // 前置补丁绝不可向游戏主流程抛出异常
        }

        return true;
    }

    private static double ComputeHeightRatio(CharacterModel model, Vector3 exactPos)
    {
        if (!IsFinite(exactPos.y))
            return double.NaN;

        HitboxIdentity[]? hitboxes = model.Hitboxes;
        if (hitboxes == null || hitboxes.Length == 0)
            return double.NaN;

        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;
        bool anyBounds = false;

        for (int i = 0; i < hitboxes.Length; i++)
        {
            HitboxIdentity? hb = hitboxes[i];
            if (hb == null)
                continue;

            Collider[]? colliders = hb.TargetColliders;
            if (colliders == null)
                continue;

            for (int j = 0; j < colliders.Length; j++)
            {
                Collider? col = colliders[j];
                if (col == null || !col.enabled)
                    continue;

                Bounds b = col.bounds;
                if (b.size.sqrMagnitude <= 1e-8f)
                    continue;

                if (b.min.y < minY) minY = b.min.y;
                if (b.max.y > maxY) maxY = b.max.y;
                anyBounds = true;
            }
        }

        if (!anyBounds || !IsFinite(minY) || !IsFinite(maxY))
            return double.NaN;

        double span = (double)maxY - minY;
        if (span <= 0.05)
            return double.NaN;

        double ratio = ((double)exactPos.y - minY) / span;
        if (!HitboxStatsPolicy.IsFinite(ratio))
            return double.NaN;

        if (ratio < 0.0) return 0.0;
        if (ratio > 1.0) return 1.0;
        return ratio;
    }

    private static double ComputeLateralMeters(CharacterModel model, Vector3 exactPos)
    {
        if (!IsFinite(exactPos.x) || !IsFinite(exactPos.y) || !IsFinite(exactPos.z))
            return double.NaN;

        Transform? tr = model.CachedTransform;
        if (tr == null)
            tr = model.transform;
        if (tr == null)
            return double.NaN;

        Vector3 local = tr.InverseTransformPoint(exactPos);
        return IsFinite(local.x) ? (double)local.x : double.NaN;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
