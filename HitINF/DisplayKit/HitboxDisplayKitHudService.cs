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
/// SCP:SL 15.0 DisplayKit 11 区人形解剖命中 HUD 运行时渲染服务（仅 15.0 构建编译）。
///
/// 工程约束：
///   - 全部方法均在 Unity 主线程调用；
///   - 仅向造成命中的真实在线攻击者单播显示；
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
        public DisplayElement Card = null!;
        public DisplayText TargetText = null!;
        public DisplayText HitDetailText = null!;
        public DisplayText SummaryText = null!;
        public DisplayElement[] ZoneElements = new DisplayElement[HitHudPolicy.ZoneCount];
        public HitHudZoneVisualState[] LastAppliedZoneStates = new HitHudZoneVisualState[HitHudPolicy.ZoneCount];
        public bool[] ZoneStateInitialized = new bool[HitHudPolicy.ZoneCount];
        public string LastTargetText = "";
        public string LastHitDetailText = "";
        public string LastSummaryText = "";
        public bool LastHitDetailHeadshot;
        public bool DetailStyleInitialized;
        public float LastAppliedOpacity = -1f;
        public float BuiltScale;
        public int SortOrder;
        public HitHudSessionState State = new HitHudSessionState();
        public Action<NetworkConnectionToClient>? ConstructedHandler;
        public bool Destroyed;
    }

    // 卡片与文本配色
    private static readonly Color CardBgColor = new Color(0.055f, 0.068f, 0.090f, 0.80f);
    private static readonly Color CardBorderColor = new Color(0.32f, 0.38f, 0.48f, 0.55f);
    private static readonly Color HeaderTargetColor = new Color(0.95f, 0.96f, 0.98f, 0.96f);
    private static readonly Color HitDetailNormalColor = new Color(1.00f, 0.66f, 0.28f, 1.00f);
    private static readonly Color HitDetailHeadshotColor = new Color(1.00f, 0.86f, 0.36f, 1.00f);
    private static readonly Color SummaryTextColor = new Color(0.76f, 0.81f, 0.88f, 0.92f);

    // 11 区部位状态配色
    private static readonly Color UnhitFillColor = new Color(0.18f, 0.21f, 0.26f, 0.72f);
    private static readonly Color UnhitBorderColor = new Color(0.34f, 0.39f, 0.47f, 0.65f);

    private static readonly Color PrevHitFillColor = new Color(0.88f, 0.49f, 0.16f, 0.88f);
    private static readonly Color PrevHitBorderColor = new Color(0.98f, 0.70f, 0.36f, 0.90f);

    private static readonly Color LatestHitFillColor = new Color(0.98f, 0.28f, 0.16f, 0.96f);
    private static readonly Color LatestHitBorderColor = new Color(1.00f, 0.78f, 0.52f, 1.00f);

    private static readonly Color LatestHeadshotFillColor = new Color(1.00f, 0.14f, 0.18f, 1.00f);
    private static readonly Color LatestHeadshotBorderColor = new Color(1.00f, 0.93f, 0.62f, 1.00f);

    private static readonly Dictionary<int, PlayerHudSession> Sessions = new Dictionary<int, PlayerHudSession>();
    private static readonly List<int> ScratchKeys = new List<int>();
    private static readonly List<PlayerHudSession> ScratchDestroy = new List<PlayerHudSession>();

    private static HitHudConfig _config = HitHudConfig.Default;
    private static bool _eventsRegistered;
    private static bool _tickRunning;
    private static CoroutineHandle _tickHandle;

    public static bool IsAvailable => DisplayKitManager.Singleton != null && NetworkServer.active;

    public static void Enable(Hitbox11Config? config)
    {
        _config = HitHudConfig.FromConfig(config);

        if (!_eventsRegistered)
        {
            LabApi.Events.Handlers.PlayerEvents.Left += OnPlayerLeft;
            LabApi.Events.Handlers.PlayerEvents.Death += OnPlayerDeath;
            LabApi.Events.Handlers.PlayerEvents.ChangedRole += OnPlayerChangedRole;
            _eventsRegistered = true;
        }
    }

    public static void OnConfigReloaded(Hitbox11Config? config)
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

            // 紧凑卡片容器（避开游戏原生右下角弹药/物品栏）
            DisplayElement card = canvas.AddElement();
            session.Card = card;
            card.Flex.Direction = FlexDirection.Column;
            card.Flex.Shrink = 0f;
            card.Size.Width = new Length(metrics.CardWidth, LengthUnit.Pixel);
            card.Spacing.MarginRight = new Length(metrics.MarginRight, LengthUnit.Pixel);
            card.Spacing.MarginBottom = new Length(metrics.MarginBottom, LengthUnit.Pixel);
            card.Spacing.PaddingLeft = new Length(metrics.PaddingH, LengthUnit.Pixel);
            card.Spacing.PaddingRight = new Length(metrics.PaddingH, LengthUnit.Pixel);
            card.Spacing.PaddingTop = new Length(metrics.PaddingV, LengthUnit.Pixel);
            card.Spacing.PaddingBottom = new Length(metrics.PaddingV, LengthUnit.Pixel);
            card.Background.Color = CardBgColor;
            card.Border.Width = 1f;
            card.Border.Color = CardBorderColor;
            card.Border.Radius = new Length(metrics.CardBorderRadius, LengthUnit.Pixel);
            card.Display.Opacity = state.Opacity;
            session.LastAppliedOpacity = state.Opacity;

            // 顶部紧凑标题行：目标昵称 + 命中部位与伤害增量
            DisplayElement header = card.AddElement();
            header.Flex.Direction = FlexDirection.Column;
            header.Align.AlignItems = Align.Center;
            header.Spacing.MarginBottom = new Length(metrics.SectionGap * 2f, LengthUnit.Pixel);

            DisplayText targetLabel = header.AddText(state.BuildTargetText());
            ConfigureText(targetLabel, FontType.Default, FontStyle.Bold, metrics.TargetFontSize, HeaderTargetColor);
            targetLabel.Spacing.MarginBottom = new Length(1f * metrics.Scale, LengthUnit.Pixel);
            session.TargetText = targetLabel;
            session.LastTargetText = targetLabel.Content;

            DisplayText detailLabel = header.AddText(state.BuildHitDetailText());
            Color initialDetailColor = state.LastWasHeadshot ? HitDetailHeadshotColor : HitDetailNormalColor;
            ConfigureText(detailLabel, FontType.Default, FontStyle.Bold, metrics.HitDetailFontSize, initialDetailColor);
            session.HitDetailText = detailLabel;
            session.LastHitDetailText = detailLabel.Content;
            session.LastHitDetailHeadshot = state.LastWasHeadshot;
            session.DetailStyleInitialized = true;

            // 中部：正面朝向 11 区人形解剖部位示意图
            DisplayElement bodyRoot = card.AddElement();
            bodyRoot.Flex.Direction = FlexDirection.Column;
            bodyRoot.Align.AlignItems = Align.Center;
            bodyRoot.Spacing.MarginBottom = new Length(metrics.SectionGap * 2f, LengthUnit.Pixel);

            // 第 1 行：头部
            DisplayElement headEl = CreateZoneBlock(bodyRoot, metrics.HeadSize, metrics.HeadSize, metrics.HeadRadius);
            headEl.Spacing.MarginBottom = new Length(metrics.SectionGap, LengthUnit.Pixel);
            session.ZoneElements[(int)HitHudZone.Head] = headEl;

            // 第 2 行：目标右臂（观察者左侧）+ 躯干（胸/腹）+ 目标左臂（观察者右侧）
            DisplayElement upperRow = bodyRoot.AddElement();
            upperRow.Flex.Direction = FlexDirection.Row;
            upperRow.Align.JustifyContent = Justify.Center;
            upperRow.Align.AlignItems = Align.FlexStart;
            upperRow.Spacing.MarginBottom = new Length(metrics.SectionGap, LengthUnit.Pixel);

            // 目标右臂（屏幕左侧）
            DisplayElement rightArmCol = upperRow.AddElement();
            rightArmCol.Flex.Direction = FlexDirection.Column;
            rightArmCol.Align.AlignItems = Align.Center;
            rightArmCol.Spacing.MarginRight = new Length(metrics.LimbGap, LengthUnit.Pixel);
            DisplayElement rUpperArm = CreateZoneBlock(rightArmCol, metrics.UpperArmWidth, metrics.UpperArmHeight, metrics.PartRadius);
            rUpperArm.Spacing.MarginBottom = new Length(metrics.PartGap, LengthUnit.Pixel);
            DisplayElement rForearm = CreateZoneBlock(rightArmCol, metrics.ForearmWidth, metrics.ForearmHeight, metrics.PartRadius);
            session.ZoneElements[(int)HitHudZone.RightUpperArm] = rUpperArm;
            session.ZoneElements[(int)HitHudZone.RightForearm] = rForearm;

            // 躯干（胸 / 腹）
            DisplayElement torsoCol = upperRow.AddElement();
            torsoCol.Flex.Direction = FlexDirection.Column;
            torsoCol.Align.AlignItems = Align.Center;
            DisplayElement chest = CreateZoneBlock(torsoCol, metrics.ChestWidth, metrics.ChestHeight, metrics.PartRadius);
            chest.Spacing.MarginBottom = new Length(metrics.PartGap, LengthUnit.Pixel);
            DisplayElement stomach = CreateZoneBlock(torsoCol, metrics.StomachWidth, metrics.StomachHeight, metrics.PartRadius);
            session.ZoneElements[(int)HitHudZone.Chest] = chest;
            session.ZoneElements[(int)HitHudZone.Stomach] = stomach;

            // 目标左臂（屏幕右侧）
            DisplayElement leftArmCol = upperRow.AddElement();
            leftArmCol.Flex.Direction = FlexDirection.Column;
            leftArmCol.Align.AlignItems = Align.Center;
            leftArmCol.Spacing.MarginLeft = new Length(metrics.LimbGap, LengthUnit.Pixel);
            DisplayElement lUpperArm = CreateZoneBlock(leftArmCol, metrics.UpperArmWidth, metrics.UpperArmHeight, metrics.PartRadius);
            lUpperArm.Spacing.MarginBottom = new Length(metrics.PartGap, LengthUnit.Pixel);
            DisplayElement lForearm = CreateZoneBlock(leftArmCol, metrics.ForearmWidth, metrics.ForearmHeight, metrics.PartRadius);
            session.ZoneElements[(int)HitHudZone.LeftUpperArm] = lUpperArm;
            session.ZoneElements[(int)HitHudZone.LeftForearm] = lForearm;

            // 第 3 行：目标右腿（观察者左侧）+ 目标左腿（观察者右侧）
            DisplayElement legRow = bodyRoot.AddElement();
            legRow.Flex.Direction = FlexDirection.Row;
            legRow.Align.JustifyContent = Justify.Center;
            legRow.Align.AlignItems = Align.FlexStart;

            // 目标右腿（屏幕左侧）
            DisplayElement rightLegCol = legRow.AddElement();
            rightLegCol.Flex.Direction = FlexDirection.Column;
            rightLegCol.Align.AlignItems = Align.Center;
            rightLegCol.Spacing.MarginRight = new Length(metrics.LimbGap, LengthUnit.Pixel);
            DisplayElement rThigh = CreateZoneBlock(rightLegCol, metrics.ThighWidth, metrics.ThighHeight, metrics.PartRadius);
            rThigh.Spacing.MarginBottom = new Length(metrics.PartGap, LengthUnit.Pixel);
            DisplayElement rCalf = CreateZoneBlock(rightLegCol, metrics.CalfWidth, metrics.CalfHeight, metrics.PartRadius);
            session.ZoneElements[(int)HitHudZone.RightThigh] = rThigh;
            session.ZoneElements[(int)HitHudZone.RightCalf] = rCalf;

            // 目标左腿（屏幕右侧）
            DisplayElement leftLegCol = legRow.AddElement();
            leftLegCol.Flex.Direction = FlexDirection.Column;
            leftLegCol.Align.AlignItems = Align.Center;
            DisplayElement lThigh = CreateZoneBlock(leftLegCol, metrics.ThighWidth, metrics.ThighHeight, metrics.PartRadius);
            lThigh.Spacing.MarginBottom = new Length(metrics.PartGap, LengthUnit.Pixel);
            DisplayElement lCalf = CreateZoneBlock(leftLegCol, metrics.CalfWidth, metrics.CalfHeight, metrics.PartRadius);
            session.ZoneElements[(int)HitHudZone.LeftThigh] = lThigh;
            session.ZoneElements[(int)HitHudZone.LeftCalf] = lCalf;

            // 底部紧凑摘要行
            DisplayText summaryLabel = card.AddText(state.BuildSummaryText());
            ConfigureText(summaryLabel, FontType.Default, FontStyle.Normal, metrics.SummaryFontSize, SummaryTextColor);
            session.SummaryText = summaryLabel;
            session.LastSummaryText = summaryLabel.Content;

            // 先写入初始部位配色与边框，再下发 Spawn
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

    private static DisplayElement CreateZoneBlock(DisplayElement parent, float width, float height, float radius)
    {
        DisplayElement block = parent.AddElement();
        block.Size.Width = new Length(width, LengthUnit.Pixel);
        block.Size.Height = new Length(height, LengthUnit.Pixel);
        block.Border.Radius = new Length(radius, LengthUnit.Pixel);
        block.Border.Width = 1f;
        block.Background.Color = UnhitFillColor;
        block.Border.Color = UnhitBorderColor;
        return block;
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
        label.Display.Overflow = Overflow.Hidden;
    }

    private static void ApplyVisualDiff(PlayerHudSession session, bool forceOpacity)
    {
        HitHudSessionState state = session.State;

        string targetText = state.BuildTargetText();
        if (!string.Equals(session.LastTargetText, targetText, StringComparison.Ordinal))
        {
            session.TargetText.Content = targetText;
            session.LastTargetText = targetText;
        }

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

        string summaryText = state.BuildSummaryText();
        if (!string.Equals(session.LastSummaryText, summaryText, StringComparison.Ordinal))
        {
            session.SummaryText.Content = summaryText;
            session.LastSummaryText = summaryText;
        }

        ApplyZoneColors(session);

        if (forceOpacity || ShouldSyncOpacity(session.LastAppliedOpacity, state.Opacity))
        {
            session.Card.Display.Opacity = state.Opacity;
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

            DisplayElement block = session.ZoneElements[i];
            GetZoneColors(nextState, out Color fill, out Color border, out float borderWidth);
            block.Background.Color = fill;
            block.Border.Color = border;
            block.Border.Width = borderWidth;

            session.LastAppliedZoneStates[i] = nextState;
            session.ZoneStateInitialized[i] = true;
        }
    }

    private static void GetZoneColors(
        HitHudZoneVisualState visualState,
        out Color fill,
        out Color border,
        out float borderWidth)
    {
        switch (visualState)
        {
            case HitHudZoneVisualState.LatestHeadshot:
                fill = LatestHeadshotFillColor;
                border = LatestHeadshotBorderColor;
                borderWidth = 2f;
                break;
            case HitHudZoneVisualState.LatestHit:
                fill = LatestHitFillColor;
                border = LatestHitBorderColor;
                borderWidth = 1.6f;
                break;
            case HitHudZoneVisualState.PreviouslyHit:
                fill = PrevHitFillColor;
                border = PrevHitBorderColor;
                borderWidth = 1.1f;
                break;
            default:
                fill = UnhitFillColor;
                border = UnhitBorderColor;
                borderWidth = 1f;
                break;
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
                        session.Card.Display.Opacity = 0f;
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
                    session.Card.Display.Opacity = tick.Opacity;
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
