// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
#if SCPSL15
using System.Collections.Generic;
using System.Reflection;
using HitINF.DisplayKit;
#endif
using HitINF.Services;
using LabApi.Events.Arguments.PlayerEvents;
using Newtonsoft.Json.Linq;
using PlayerRoles;
using PlayerStatsSystem;
using Player = LabApi.Features.Wrappers.Player;

namespace HitINF.Capture;

/// <summary>
/// 命中部位统计游戏层桥接：订阅 LabAPI <c>PlayerEvents.Hurt</c>、协调
/// <see cref="HitboxFineHintPatch"/>（及 15.0 可选 <c>PlayerEvents.HitregApplyingDamage</c>）与 <see cref="HitboxStatsService"/>。
/// </summary>
public static class HitboxStatsBridge
{
    private static HitboxStatsService _service = new HitboxStatsService();
    public static HitboxStatsService Service => _service;

    private static volatile bool _enabled;
    private static volatile bool _fineHarmonyEnabled = true;
    private static volatile bool _roundStarted;
    private static bool _registered;

#if SCPSL15
    private static HitboxFineEventQueue _hitregHintQueue = new HitboxFineEventQueue();
    private static volatile bool _hitregEventRegistered;
    private static readonly PropertyInfo? BuckshotActivePatternProp =
        typeof(InventorySystem.Items.Firearms.Modules.BuckshotHitreg)
            .GetProperty("ActivePattern", BindingFlags.NonPublic | BindingFlags.Instance);

    internal static bool IsHitregEventActive => _hitregEventRegistered;
#else
    internal static bool IsHitregEventActive => false;
#endif

    public static bool IsEnabled => _enabled;
    public static bool IsFineHarmonyEnabled => _fineHarmonyEnabled;
    public static bool RoundStarted => _roundStarted;

    public static void Enable(Hitbox11Config config)
    {
        Hitbox11Config cfg = config ?? new Hitbox11Config();
        _service = new HitboxStatsService(
            maxPlayers: cfg.MaxPlayers,
            maxWeapons: cfg.MaxWeapons,
            maxRecent: cfg.MaxRecent,
            maxHistoryRounds: cfg.MaxHistoryRounds);

#if SCPSL15
        _hitregHintQueue = new HitboxFineEventQueue(
            ttlMs: cfg.FineEventPairWindowMs,
            maxPerPair: cfg.FineEventMaxPerPair,
            maxTotalEntries: cfg.FineEventQueueLimit);
#endif

        ApplyConfig(cfg);

        if (!_registered)
        {
            LabApi.Events.Handlers.PlayerEvents.Hurt += OnPlayerHurt;
            _registered = true;
        }
    }

    public static void OnConfigReloaded(Hitbox11Config config)
    {
        if (config == null) return;
        ApplyConfig(config);
    }

    public static void Disable()
    {
        if (_registered)
        {
            try { LabApi.Events.Handlers.PlayerEvents.Hurt -= OnPlayerHurt; }
            catch { }
            _registered = false;
        }

#if SCPSL15
        DisableHitregEventCapture();
#endif

        HitboxFineHintPatch.Shutdown();
        _enabled = false;
        _roundStarted = false;
        _service.Reset(clearHistory: true);
    }

    public static void OnWaitingForPlayers()
    {
        _roundStarted = false;
        Reset(archivePrevious: false);
    }

    public static void OnRoundStarted()
    {
        Reset(archivePrevious: false);
        _roundStarted = true;
    }

    public static void OnRoundEnded()
    {
        _roundStarted = false;
        _service.ArchiveCurrentRound(ResolveFineCaptureStatus());
    }

    public static void Reset(bool archivePrevious = false, bool clearHistory = false)
    {
        if (archivePrevious)
            _service.ArchiveCurrentRound(ResolveFineCaptureStatus());
#if SCPSL15
        _hitregHintQueue.Clear();
#endif
        _service.Reset(clearHistory);
    }

    public static string ResolveFineCaptureStatus()
    {
        if (!_enabled)
            return "disabled";
#if SCPSL15
        if (_hitregEventRegistered)
            return "active";
#endif
        return HitboxFineHintPatch.GetStatus(_enabled, _fineHarmonyEnabled);
    }

    public static JObject BuildSnapshot(int? filterPlayerId, string? filterUserId, bool includeRecent)
    {
        bool enabled = _enabled;
        return _service.BuildSnapshot(
            filterPlayerId: filterPlayerId,
            filterUserId: filterUserId,
            includeRecent: includeRecent,
            enabled: enabled,
            fineCaptureStatus: ResolveFineCaptureStatus(),
            roundStarted: _roundStarted);
    }

    public static JObject BuildCompactSummary() => _service.BuildCompactSummary(_enabled);

    private static void ApplyConfig(Hitbox11Config cfg)
    {
        _enabled = cfg.HitboxStatsEnabled;
        _fineHarmonyEnabled = cfg.EnableFineHarmonyPatch;

        if (!_enabled)
        {
#if SCPSL15
            DisableHitregEventCapture();
#endif
            if (HitboxFineHintPatch.IsPatched)
                HitboxFineHintPatch.Shutdown();
            return;
        }

#if SCPSL15
        if (cfg.HitboxFineUseHitregEvent)
        {
            if (!_hitregEventRegistered)
            {
                try
                {
                    LabApi.Events.Handlers.PlayerEvents.HitregApplyingDamage += OnHitregApplyingDamage;
                    _hitregEventRegistered = true;
                    if (HitboxFineHintPatch.IsPatched)
                        HitboxFineHintPatch.Shutdown();
                    Hitbox11Log.Info("[HitINF] 11 区细分区已切换至 LabAPI 1.2 原生事件路径（PlayerEvents.HitregApplyingDamage）。");
                    return;
                }
                catch (Exception ex)
                {
                    _hitregEventRegistered = false;
                    Hitbox11Log.Warn($"[HitINF] 订阅 PlayerEvents.HitregApplyingDamage 失败，回退至 Harmony 路径: {ex.Message}");
                }
            }
            else
            {
                if (HitboxFineHintPatch.IsPatched)
                    HitboxFineHintPatch.Shutdown();
                return;
            }
        }

        DisableHitregEventCapture();
#endif

        if (_fineHarmonyEnabled)
            HitboxFineHintPatch.Init();
        else if (HitboxFineHintPatch.IsPatched)
            HitboxFineHintPatch.Shutdown();
    }

#if SCPSL15
    private static void DisableHitregEventCapture()
    {
        if (_hitregEventRegistered)
        {
            try { LabApi.Events.Handlers.PlayerEvents.HitregApplyingDamage -= OnHitregApplyingDamage; }
            catch { }
            _hitregEventRegistered = false;
        }
        _hitregHintQueue.Clear();
    }

    private static void OnHitregApplyingDamage(PlayerHitregApplyingDamageEventArgs ev)
    {
        try
        {
            if (!_enabled || ev == null || !ev.IsAllowed)
                return;

            if (ev.HitregModuleBase is InventorySystem.Items.Firearms.Modules.DisruptorHitregModule)
                return;

            ReferenceHub? attackerHub = ev.Player?.ReferenceHub;
            if (attackerHub == null)
                return;

            if (attackerHub.interCoordinator != null &&
                attackerHub.interCoordinator.AnyBlocker(Interactables.BlockedInteraction.ItemConsumption))
                return;

            var destructibles = ev.HitscanResult?.Destructibles;
            if (destructibles == null || destructibles.Count == 0)
                return;

            int buckshotMaxHits = 0;
            Dictionary<uint, int>? buckshotCounter = null;
            if (ev.HitregModuleBase is InventorySystem.Items.Firearms.Modules.BuckshotHitreg buckshot)
            {
                buckshotMaxHits = ReadBuckshotMaxHits(buckshot);
                if (buckshotMaxHits > 0)
                    buckshotCounter = new Dictionary<uint, int>();
            }

            uint attackerNetId = attackerHub.netId;
            for (int i = 0; i < destructibles.Count; i++)
            {
                var pair = destructibles[i];
                if (pair.Destructible is not HitboxIdentity hitbox)
                    continue;

                ReferenceHub? victimHub = hitbox.CharacterModel?.OwnerHub;
                if (victimHub == null || ReferenceEquals(attackerHub, victimHub))
                    continue;

                uint victimNetId = victimHub.netId;
                if (buckshotCounter != null)
                {
                    int used = buckshotCounter.TryGetValue(victimNetId, out int cur) ? cur : 0;
                    if (used >= buckshotMaxHits)
                        continue;
                    buckshotCounter[victimNetId] = used + 1;
                }

                if (!victimHub.IsAlive())
                    continue;
                if (victimHub.characterClassManager != null && victimHub.characterClassManager.GodMode)
                    continue;
                if (victimHub.playerEffectsController != null &&
                    victimHub.playerEffectsController.TryGetEffect<CustomPlayerEffects.SpawnProtected>(out var sp) &&
                    sp != null && sp.IsEnabled)
                    continue;

                HitboxFineHint? hint = HitboxFineHintPatch.TryBuildHint(hitbox, pair.Hit.point);
                if (hint != null)
                    _hitregHintQueue.Enqueue(attackerNetId, victimNetId, hint, MapCoarse(hitbox.HitboxType));
            }
        }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] HitregApplyingDamage 事件处理异常（忽略）: {ex.Message}");
        }
    }

    private static int ReadBuckshotMaxHits(InventorySystem.Items.Firearms.Modules.BuckshotHitreg buckshot)
    {
        try
        {
            if (BuckshotActivePatternProp?.GetValue(buckshot, null) is InventorySystem.Items.Firearms.Modules.Misc.BuckshotSettings active &&
                active.MaxHits > 0)
                return active.MaxHits;
        }
        catch { }

        try { return buckshot.BasePattern.MaxHits; }
        catch { return 0; }
    }
#endif

    private static void OnPlayerHurt(PlayerHurtEventArgs ev)
    {
        try
        {
            if (!_enabled || ev == null)
                return;

            Player? victim = ev.Player;
            Player? attacker = ev.Attacker;
            if (victim == null || attacker == null)
                return;

            if (ReferenceEquals(attacker, victim) || ReferenceEquals(attacker.ReferenceHub, victim.ReferenceHub))
                return;

            if (ev.DamageHandler is not FirearmDamageHandler firearmHandler)
                return;

            if (!victim.IsHuman)
                return;
            if (victim.ReferenceHub != null && !victim.ReferenceHub.IsHuman())
                return;
            if (HitboxStatsPolicy.IsExcludedVictimRole(victim.Role.ToString()))
                return;

            HitboxCoarse coarse = MapCoarse(firearmHandler.Hitbox);
            HitboxFineHint? hint = null;
#if SCPSL15
            if (_hitregEventRegistered && attacker.ReferenceHub != null && victim.ReferenceHub != null)
                _hitregHintQueue.TryDequeue(attacker.ReferenceHub.netId, victim.ReferenceHub.netId, coarse, out hint);
#endif

            double damage = firearmHandler.TotalDamageDealt;
            if (!HitboxStatsPolicy.IsFinite(damage) || damage <= 0.0)
                return;

            if (hint == null)
                HitboxFineHintPatch.TryTakeHint(firearmHandler, out hint);

            var attackerKey = new HitboxPlayerKey(
                attacker.PlayerId,
                attacker.UserId,
                SanitizeNickname(attacker.Nickname));
            var victimKey = new HitboxPlayerKey(
                victim.PlayerId,
                victim.UserId,
                SanitizeNickname(victim.Nickname));

            HitboxClassification classification = _service.RecordHit(
                attackerKey,
                victimKey,
                firearmHandler.WeaponType.ToString(),
                damage,
                coarse,
                hint);

#if SCPSL15
            try
            {
                HitboxDisplayKitHudService.NotifyHit(
                    attacker,
                    victimKey.ResolveStorageKey(),
                    victimKey.Nickname,
                    classification,
                    damage);
            }
            catch (Exception hudEx)
            {
                Hitbox11Log.Debug($"[HitINF] DisplayKit HUD 通知失败（统计已记录）: {hudEx.Message}");
            }
#endif
        }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] Hurt 事件处理异常（忽略）: {ex.Message}");
        }
    }

    private static HitboxCoarse MapCoarse(HitboxType nativeType)
    {
        switch (nativeType)
        {
            case HitboxType.Headshot: return HitboxCoarse.Head;
            case HitboxType.Limb: return HitboxCoarse.Limb;
            default: return HitboxCoarse.Body;
        }
    }

    private static string SanitizeNickname(string? nickname) =>
        (nickname ?? "").Replace("\n", "").Replace("\r", "").Trim();
}
