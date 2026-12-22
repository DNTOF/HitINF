// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

#if SCPSL15
using System;
using System.Collections.Generic;
using DisplayKit;
using DisplayKit.Elements;
using DisplayKit.Enums;
using HitINF.Services;
using LabApi.Events.Arguments.PlayerEvents;
using MEC;
using Mirror;
using UnityEngine;
using UnityEngine.UIElements;
using Player = LabApi.Features.Wrappers.Player;

namespace HitINF.DisplayKit;

/// <summary>
/// SCP:SL 15.0 DisplayKit 11 区真实人体剪影命中 HUD 运行时渲染服务（仅 15.0 构建编译）。
///
/// 工程约束：
///   - 全部方法均在 Unity 主线程调用；
///   - 仅向造成命中的真实在线攻击者单播显示；
///   - 无黑底卡片、无矩形外框，透明悬浮于右下角，采用 11 区真实人体扫描线切片剪影；
///   - 显式设置所有 DisplayText.Text.Font 规避 15.0 beta TextData 脏位判定缺陷；
///   - DisplayCanvas.Create() 后立即进入 try/catch 并在异常时 SafeDestroy 防泄漏；
///   - 订阅 OnPlayerCanvasConstructed 回调补齐非零 SortOrder；
///   - 仅维护单条共享 MEC 协程，无活跃会话时自动停止，零空转开销。
/// </summary>
public static class HitboxDisplayKitHudService
{
    private sealed class PlayerHudSession
    {
        public int ConnectionId;
        public int PlayerId;
        public DisplayCanvas Canvas = null!;
        public DisplayElement HudRoot = null!;
        public DisplayText HitDetailText = null!;
        public DisplayText FooterText = null!;
        public List<DisplayElement>[] ZoneSlices = new List<DisplayElement>[HitHudPolicy.ZoneCount];
        public HitHudZoneVisualState[] LastAppliedZoneStates = new HitHudZoneVisualState[HitHudPolicy.ZoneCount];
        public bool[] ZoneStateInitialized = new bool[HitHudPolicy.ZoneCount];
        public string LastHitDetailText = "";
        public string LastFooterText = "";
        public bool LastHitDetailHeadshot;
        public bool DetailStyleInitialized;
        public float LastAppliedOpacity = -1f;
        public float BuiltScale;
        public int SortOrder;
        public HitHudSessionState State = new HitHudSessionState();
        public Action<NetworkConnectionToClient>? ConstructedHandler;
        public bool Destroyed;
    }

    // 战术 HUD 文本配色与描边阴影（无黑底卡片，依靠清晰阴影适配亮暗场景）
    private static readonly Color HitDetailNormalColor = new Color(1.00f, 0.56f, 0.34f, 1.00f);
    private static readonly Color HitDetailHeadshotColor = new Color(1.00f, 0.36f, 0.36f, 1.00f);
    private static readonly Color FooterTextColor = new Color(0.89f, 0.92f, 0.96f, 0.90f);

    private static readonly TextShadow TextDropShadow = new TextShadow
    {
        offset = new Vector2(0.8f, 1.0f),
        color = new Color(0f, 0f, 0f, 0.92f),
        blurRadius = 2.0f,
    };

    // 11 区真实人体剪影配色（CS / 战术 HUD 风格）
    private static readonly Color UnhitFillColor = new Color(210f / 255f, 222f / 255f, 238f / 255f, 0.34f);
    private static readonly Color PrevHitFillColor = new Color(249f / 255f, 115f / 255f, 22f / 255f, 0.85f);
    private static readonly Color LatestHitFillColor = new Color(239f / 255f, 68f / 255f, 68f / 255f, 0.98f);
    private static readonly Color LatestHeadshotFillColor = new Color(255f / 255f, 65f / 255f, 65f / 255f, 1.00f);

    private static readonly Dictionary<int, PlayerHudSession> Sessions = new Dictionary<int, PlayerHudSession>();
    private static readonly List<int> ScratchKeys = new List<int>();
    private static readonly List<PlayerHudSession> ScratchDestroy = new List<PlayerHudSession>();

    private static HitHudConfig _config = HitHudConfig.Default;
    private static bool _eventsRegistered;
    private static bool _tickRunning;
    private static CoroutineHandle _tickHandle;

    public static bool IsAvailable
    {
        get
        {
            try
            {
                return DisplayKitManager.Singleton != null && NetworkServer.active;
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Enable(Hitbox11Config? config)
    {
        try
        {
            _config = HitHudConfig.FromConfig(config);

            if (!_eventsRegistered)
            {
                LabApi.Events.Handlers.PlayerEvents.Left += OnPlayerLeft;
                LabApi.Events.Handlers.PlayerEvents.Death += OnPlayerDeath;
                LabApi.Events.Handlers.PlayerEvents.ChangedRole += OnPlayerChangedRole;
                _eventsRegistered = true;
            }

            if (_config.Enabled && !IsAvailable)
                Hitbox11Log.Info("[HitINF] DisplayKit HUD 运行时尚未就绪，命中统计与公开 API 继续独立运行。");
        }
        catch (Exception ex)
        {
            Hitbox11Log.Warn($"[HitINF] DisplayKit HUD 启用失败，11 区统计与公开 API 继续独立运行: {ex.Message}");
        }
    }

    public static void OnConfigReloaded(Hitbox11Config? config)
    {
        try
        {
            HitHudConfig next = HitHudConfig.FromConfig(config);
            HitHudConfig prev = _config;
            _config = next;

            if (!next.Enabled)
            {
                ClearAll();
                return;
            }

            if (Math.Abs(next.Scale - prev.Scale) > 0.001f)
            {
                ClearAll();
                return;
            }

            if (next.SortOrder != prev.SortOrder)
            {
                foreach (var session in Sessions.Values)
                {
                    if (session.Destroyed)
                        continue;
                    session.SortOrder = next.SortOrder;
                    try { session.Canvas.SortOrder = next.SortOrder; }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] DisplayKit HUD 热重载异常（忽略）: {ex.Message}");
        }
    }

    public static void OnWaitingForPlayers() => ClearAll();

    public static void OnRoundEnded() => ClearAll();

    public static void Disable()
    {
        if (_eventsRegistered)
        {
            try { LabApi.Events.Handlers.PlayerEvents.Left -= OnPlayerLeft; } catch { }
            try { LabApi.Events.Handlers.PlayerEvents.Death -= OnPlayerDeath; } catch { }
            try { LabApi.Events.Handlers.PlayerEvents.ChangedRole -= OnPlayerChangedRole; } catch { }
            _eventsRegistered = false;
        }

        ClearAll();
    }

    public static void NotifyHit(
        Player? attacker,
        string targetKey,
        string? targetNickname,
        HitboxClassification classification,
        double damage)
    {
        try
        {
            HitHudConfig cfg = _config;
            if (!cfg.Enabled || !IsAvailable)
                return;

            if (!IsSupportedAttacker(attacker, out int connId))
                return;

            if (!HitboxStatsPolicy.IsFinite(damage) || damage <= 0.0)
                return;

            if (Sessions.TryGetValue(connId, out PlayerHudSession? existing))
            {
                if (existing.Destroyed ||
                    Math.Abs(existing.BuiltScale - cfg.Scale) > 0.001f ||
                    !IsSessionObserved(existing))
                {
                    Sessions.Remove(connId);
                    SafeDestroy(existing);
                    existing = null;
                }
            }

            if (existing != null)
            {
                if (!existing.State.RecordHit(targetKey, targetNickname, classification, damage, cfg))
                    return;

                ApplyVisualDiff(existing, forceOpacity: false);
                EnsureTickLoopRunning();
                return;
            }

            var state = new HitHudSessionState();
            if (!state.RecordHit(targetKey, targetNickname, classification, damage, cfg))
                return;

            int playerId = -1;
            try { playerId = attacker!.PlayerId; } catch { }

            PlayerHudSession? created = CreateAndSpawnSession(connId, playerId, state, cfg);
            if (created == null)
                return;

            Sessions[connId] = created;
            EnsureTickLoopRunning();
        }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] DisplayKit HUD NotifyHit 异常（忽略）: {ex.Message}");
        }
    }

    private static bool IsSupportedAttacker(Player? player, out int connectionId)
    {
        connectionId = -1;
        if (player == null)
            return false;

        try
        {
            if (!player.IsPlayer || player.IsHost || player.IsNpc || player.IsDummy)
                return false;

            var hub = player.ReferenceHub;
            if (hub == null || hub.connectionToClient == null)
                return false;

            int cid = hub.connectionToClient.connectionId;
            if (cid < 0 || !NetworkServer.connections.ContainsKey(cid))
                return false;

            connectionId = cid;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSessionObserved(PlayerHudSession session)
    {
        try
        {
            return !session.Destroyed &&
                   session.ConnectionId >= 0 &&
                   NetworkServer.connections.ContainsKey(session.ConnectionId) &&
                   session.Canvas.Observers.ContainsKey(session.ConnectionId);
        }
        catch
        {
            return false;
        }
    }

    private static PlayerHudSession? CreateAndSpawnSession(
        int connId,
        int playerId,
        HitHudSessionState state,
        HitHudConfig cfg)
    {
        HitHudLayoutMetrics metrics = HitHudPolicy.ComputeLayout(cfg.Scale);
        float s = metrics.Scale;
        DisplayCanvas canvas = DisplayCanvas.Create();
        var session = new PlayerHudSession
        {
            ConnectionId = connId,
            PlayerId = playerId,
            Canvas = canvas,
            BuiltScale = cfg.Scale,
            SortOrder = cfg.SortOrder,
            State = state,
        };

        for (int i = 0; i < HitHudPolicy.ZoneCount; i++)
            session.ZoneSlices[i] = new List<DisplayElement>(14);

        try
        {
            canvas.SortOrder = cfg.SortOrder;
            canvas.DefaultVisibility = CanvasVisibility.Visible;

            // 全屏根容器，右下角锚定
            canvas.Flex.Shrink = 0f;
            canvas.Flex.Grow = 1f;
            canvas.Flex.Direction = FlexDirection.Column;
            canvas.Size.Width = Length.Percent(100f);
            canvas.Size.Height = Length.Percent(100f);
            canvas.Align.JustifyContent = Justify.FlexEnd;
            canvas.Align.AlignItems = Align.FlexEnd;

            // 完全透明的轻量悬浮根容器（无黑底、无外框，避开游戏原生右下角弹药/物品栏）
            DisplayElement hudRoot = canvas.AddElement();
            session.HudRoot = hudRoot;
            hudRoot.Flex.Direction = FlexDirection.Column;
            hudRoot.Flex.Shrink = 0f;
            hudRoot.Align.AlignItems = Align.Center;
            hudRoot.Spacing.MarginRight = new Length(metrics.MarginRight, LengthUnit.Pixel);
            hudRoot.Spacing.MarginBottom = new Length(metrics.MarginBottom, LengthUnit.Pixel);
            hudRoot.Display.Opacity = state.Opacity;
            session.LastAppliedOpacity = state.Opacity;

            // 顶部紧凑命中行：{部位名} +{伤害}
            DisplayText detailLabel = hudRoot.AddText(state.BuildHitDetailText());
            Color initialDetailColor = state.LastWasHeadshot ? HitDetailHeadshotColor : HitDetailNormalColor;
            ConfigureText(detailLabel, FontType.Default, FontStyle.Bold, metrics.HitDetailFontSize, initialDetailColor);
            detailLabel.Spacing.MarginBottom = new Length(metrics.TopTextGap, LengthUnit.Pixel);
            session.HitDetailText = detailLabel;
            session.LastHitDetailText = detailLabel.Content;
            session.LastHitDetailHeadshot = state.LastWasHeadshot;
            session.DetailStyleInitialized = true;

            // 中部：11 区真实人体解剖剪影容器（绝对定位扫描线切片）
            DisplayElement bodyBox = hudRoot.AddElement();
            bodyBox.Flex.Shrink = 0f;
            bodyBox.Position.Position = Position.Relative;
            bodyBox.Size.Width = new Length(metrics.SilhouetteWidth, LengthUnit.Pixel);
            bodyBox.Size.Height = new Length(metrics.SilhouetteHeight, LengthUnit.Pixel);

            HitHudSilhouetteSlice[] slices = HitHudSilhouetteData.Slices;
            for (int i = 0; i < slices.Length; i++)
            {
                HitHudSilhouetteSlice sl = slices[i];
                DisplayElement el = bodyBox.AddElement();
                el.Position.Position = Position.Absolute;
                el.Position.Left = new Length(sl.X * s, LengthUnit.Pixel);
                el.Position.Top = new Length(sl.Y * s, LengthUnit.Pixel);
                el.Size.Width = new Length(sl.Width * s, LengthUnit.Pixel);
                el.Size.Height = new Length(sl.Height * s, LengthUnit.Pixel);

                if (sl.TopRadius > 0f)
                {
                    Length tr = new Length(sl.TopRadius * s, LengthUnit.Pixel);
                    el.Border.TopLeftRadius = tr;
                    el.Border.TopRightRadius = tr;
                }

                if (sl.BottomRadius > 0f)
                {
                    Length br = new Length(sl.BottomRadius * s, LengthUnit.Pixel);
                    el.Border.BottomLeftRadius = br;
                    el.Border.BottomRightRadius = br;
                }

                el.Background.Color = UnhitFillColor;
                session.ZoneSlices[(int)sl.Zone].Add(el);
            }

            // 底部极紧凑摘要行：{目标昵称} · {命中数}发 共{总伤害}
            DisplayText footerLabel = hudRoot.AddText(state.BuildCompactFooterText());
            ConfigureText(footerLabel, FontType.Default, FontStyle.Normal, metrics.SummaryFontSize, FooterTextColor);
            footerLabel.Spacing.MarginTop = new Length(metrics.BottomTextGap, LengthUnit.Pixel);
            session.FooterText = footerLabel;
            session.LastFooterText = footerLabel.Content;

            // 先写入初始 11 区部位高亮颜色，再下发 Spawn
            ApplyZoneColors(session);

            // 客户端构造握手后补齐非零 SortOrder（规避 15.0 beta 初次 ConstructCanvasMessage 未写入 sortingOrder）
            session.ConstructedHandler = conn =>
            {
                try
                {
                    if (session.Destroyed || conn == null)
                        return;
                    if (session.SortOrder != 0)
                        session.Canvas.SortOrder = session.SortOrder;
                }
                catch { }
            };
            canvas.OnPlayerCanvasConstructed += session.ConstructedHandler;

            canvas.Spawn(connId);
            if (!canvas.Observers.ContainsKey(connId))
            {
                SafeDestroy(session);
                return null;
            }

            return session;
        }
        catch
        {
            SafeDestroy(session);
            throw;
        }
    }

    private static void ConfigureText(DisplayText label, FontType font, FontStyle style, float sizePx, Color color)
    {
        // 显式写入 Font 以规避 15.0 beta TextData 的脏位反转缺陷
        label.Text.Font = font;
        label.Text.FontStyle = style;
        label.Text.FontSize = new Length(sizePx, LengthUnit.Pixel);
        label.Text.Color = color;
        label.Text.Align = TextAnchor.MiddleCenter;
        label.Text.Wrap = WhiteSpace.NoWrap;
        label.Text.TextShadow = TextDropShadow;
        label.Display.Overflow = Overflow.Hidden;
    }

    private static void ApplyVisualDiff(PlayerHudSession session, bool forceOpacity)
    {
        HitHudSessionState state = session.State;

        string detailText = state.BuildHitDetailText();
        if (!string.Equals(session.LastHitDetailText, detailText, StringComparison.Ordinal))
        {
            session.HitDetailText.Content = detailText;
            session.LastHitDetailText = detailText;
        }

        if (!session.DetailStyleInitialized || session.LastHitDetailHeadshot != state.LastWasHeadshot)
        {
            session.HitDetailText.Text.Color = state.LastWasHeadshot ? HitDetailHeadshotColor : HitDetailNormalColor;
            session.LastHitDetailHeadshot = state.LastWasHeadshot;
            session.DetailStyleInitialized = true;
        }

        string footerText = state.BuildCompactFooterText();
        if (!string.Equals(session.LastFooterText, footerText, StringComparison.Ordinal))
        {
            session.FooterText.Content = footerText;
            session.LastFooterText = footerText;
        }

        ApplyZoneColors(session);

        if (forceOpacity || ShouldSyncOpacity(session.LastAppliedOpacity, state.Opacity))
        {
            session.HudRoot.Display.Opacity = state.Opacity;
            session.LastAppliedOpacity = state.Opacity;
        }
    }

    private static void ApplyZoneColors(PlayerHudSession session)
    {
        for (int i = 0; i < HitHudPolicy.ZoneCount; i++)
        {
            var zone = (HitHudZone)i;
            HitHudZoneVisualState nextState = session.State.GetZoneVisualState(zone);
            if (session.ZoneStateInitialized[i] && session.LastAppliedZoneStates[i] == nextState)
                continue;

            Color fill = GetZoneColor(nextState);
            List<DisplayElement> slices = session.ZoneSlices[i];
            for (int j = 0; j < slices.Count; j++)
                slices[j].Background.Color = fill;

            session.LastAppliedZoneStates[i] = nextState;
            session.ZoneStateInitialized[i] = true;
        }
    }

    private static Color GetZoneColor(HitHudZoneVisualState visualState)
    {
        switch (visualState)
        {
            case HitHudZoneVisualState.LatestHeadshot:
                return LatestHeadshotFillColor;
            case HitHudZoneVisualState.LatestHit:
                return LatestHitFillColor;
            case HitHudZoneVisualState.PreviouslyHit:
                return PrevHitFillColor;
            default:
                return UnhitFillColor;
        }
    }

    private static bool ShouldSyncOpacity(float lastApplied, float nextOpacity)
    {
        if (lastApplied < 0f)
            return true;
        if (nextOpacity == 0f && lastApplied != 0f)
            return true;
        if (nextOpacity == 1f && lastApplied != 1f)
            return true;
        return Math.Abs(nextOpacity - lastApplied) >= HitHudConfig.OpacityEpsilon;
    }

    private static void EnsureTickLoopRunning()
    {
        if (_tickRunning || Sessions.Count == 0)
            return;

        _tickRunning = true;
        _tickHandle = Timing.RunCoroutine(TickLoop());
    }

    private static void StopTickLoop()
    {
        if (_tickRunning)
        {
            try { Timing.KillCoroutines(_tickHandle); } catch { }
            _tickRunning = false;
        }
    }

    private static IEnumerator<float> TickLoop()
    {
        float lastTime = Time.unscaledTime;
        try
        {
            while (Sessions.Count > 0)
            {
                yield return Timing.WaitForSeconds(HitHudConfig.TickIntervalSeconds);

                if (Sessions.Count == 0)
                    break;

                float now = Time.unscaledTime;
                float dt = now - lastTime;
                lastTime = now;
                if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                    dt = HitHudConfig.TickIntervalSeconds;
                else if (dt > 0.5f)
                    dt = 0.5f;

                StepAllSessions(dt);
            }
        }
        finally
        {
            _tickRunning = false;
        }
    }

    private static void StepAllSessions(float dt)
    {
        ScratchKeys.Clear();
        ScratchDestroy.Clear();

        foreach (var kv in Sessions)
            ScratchKeys.Add(kv.Key);

        HitHudConfig cfg = _config;
        for (int i = 0; i < ScratchKeys.Count; i++)
        {
            int cid = ScratchKeys[i];
            if (!Sessions.TryGetValue(cid, out PlayerHudSession? session))
                continue;

            if (session.Destroyed || !IsSessionObserved(session))
            {
                Sessions.Remove(cid);
                ScratchDestroy.Add(session);
                continue;
            }

            HitHudTickResult tick = session.State.Tick(dt, cfg);
            if (tick.Completed)
            {
                if (session.LastAppliedOpacity != 0f)
                {
                    try
                    {
                        session.HudRoot.Display.Opacity = 0f;
                        session.LastAppliedOpacity = 0f;
                    }
                    catch { }
                }
                Sessions.Remove(cid);
                ScratchDestroy.Add(session);
                continue;
            }

            if (tick.OpacityChanged && ShouldSyncOpacity(session.LastAppliedOpacity, tick.Opacity))
            {
                try
                {
                    session.HudRoot.Display.Opacity = tick.Opacity;
                    session.LastAppliedOpacity = tick.Opacity;
                }
                catch
                {
                    Sessions.Remove(cid);
                    ScratchDestroy.Add(session);
                }
            }
        }

        for (int i = 0; i < ScratchDestroy.Count; i++)
            SafeDestroy(ScratchDestroy[i]);

        ScratchKeys.Clear();
        ScratchDestroy.Clear();
    }

    private static void OnPlayerLeft(PlayerLeftEventArgs ev)
    {
        try { ClearForPlayer(ev?.Player); }
        catch { }
    }

    private static void OnPlayerDeath(PlayerDeathEventArgs ev)
    {
        try { ClearForPlayer(ev?.Player); }
        catch { }
    }

    private static void OnPlayerChangedRole(PlayerChangedRoleEventArgs ev)
    {
        try { ClearForPlayer(ev?.Player); }
        catch { }
    }

    private static void ClearForPlayer(Player? player)
    {
        if (player == null || Sessions.Count == 0)
            return;

        int? targetPid = null;
        int? targetConnId = null;
        try { targetPid = player.PlayerId; } catch { }
        try { targetConnId = player.ReferenceHub?.connectionToClient?.connectionId; } catch { }

        ScratchKeys.Clear();
        ScratchDestroy.Clear();

        foreach (var kv in Sessions)
        {
            PlayerHudSession s = kv.Value;
            bool match =
                (targetConnId.HasValue && s.ConnectionId == targetConnId.Value) ||
                (targetPid.HasValue && s.PlayerId >= 0 && s.PlayerId == targetPid.Value);
            if (match)
            {
                ScratchKeys.Add(kv.Key);
                ScratchDestroy.Add(s);
            }
        }

        for (int i = 0; i < ScratchKeys.Count; i++)
            Sessions.Remove(ScratchKeys[i]);

        for (int i = 0; i < ScratchDestroy.Count; i++)
            SafeDestroy(ScratchDestroy[i]);

        ScratchKeys.Clear();
        ScratchDestroy.Clear();

        if (Sessions.Count == 0)
            StopTickLoop();
    }

    private static void ClearAll()
    {
        StopTickLoop();

        if (Sessions.Count == 0)
            return;

        ScratchDestroy.Clear();
        foreach (var session in Sessions.Values)
            ScratchDestroy.Add(session);
        Sessions.Clear();

        for (int i = 0; i < ScratchDestroy.Count; i++)
            SafeDestroy(ScratchDestroy[i]);

        ScratchDestroy.Clear();
    }

    private static void SafeDestroy(PlayerHudSession session)
    {
        if (session.Destroyed)
            return;
        session.Destroyed = true;

        try
        {
            if (session.ConstructedHandler != null)
            {
                session.Canvas.OnPlayerCanvasConstructed -= session.ConstructedHandler;
                session.ConstructedHandler = null;
            }
        }
        catch { }

        try { session.Canvas.Destroy(); }
        catch (Exception ex)
        {
            Hitbox11Log.Debug($"[HitINF] DisplayKit HUD 销毁异常（忽略）: {ex.Message}");
        }
    }
}
#endif
