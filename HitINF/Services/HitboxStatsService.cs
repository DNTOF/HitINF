// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HitINF.Api;
using Newtonsoft.Json.Linq;

namespace HitINF.Services;

/// <summary>参与命中统计的玩家标识快照（纯数据，无游戏类型依赖）。</summary>
public readonly struct HitboxPlayerKey
{
    public int PlayerId { get; }
    public string UserId { get; }
    public string Nickname { get; }

    public HitboxPlayerKey(int playerId, string? userId, string? nickname)
    {
        PlayerId = playerId;
        UserId = string.IsNullOrWhiteSpace(userId) ? "" : userId!.Trim();
        Nickname = nickname ?? "";
    }

    public string ResolveStorageKey() =>
        UserId.Length > 0 ? UserId : "pid:" + PlayerId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>命中统计查询参数解析结果（纯逻辑，便于单元测试与桥接路由复用）。</summary>
public readonly struct HitboxStatsQuery
{
    public int? PlayerId { get; }
    public string? UserId { get; }
    public bool IncludeRecent { get; }

    public HitboxStatsQuery(int? playerId, string? userId, bool includeRecent)
    {
        PlayerId = playerId;
        UserId = userId;
        IncludeRecent = includeRecent;
    }

    public static bool TryParse(
        string? playerIdRaw,
        string? userIdRaw,
        string? userIdAltRaw,
        string? recentRaw,
        out HitboxStatsQuery query,
        out string? errorMessage)
    {
        query = default;
        errorMessage = null;

        int? parsedPlayerId = null;
        if (!string.IsNullOrWhiteSpace(playerIdRaw))
        {
            if (!int.TryParse(playerIdRaw!.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid))
            {
                errorMessage = Hitbox11Localization.T(
                    "无效的 player_id 参数（需为整数）",
                    "Invalid player_id parameter (must be an integer)");
                return false;
            }
            parsedPlayerId = pid;
        }

        string? parsedUserId = null;
        if (!string.IsNullOrWhiteSpace(userIdRaw))
            parsedUserId = userIdRaw!.Trim();
        else if (!string.IsNullOrWhiteSpace(userIdAltRaw))
            parsedUserId = userIdAltRaw!.Trim();

        bool includeRecent = false;
        if (!string.IsNullOrWhiteSpace(recentRaw))
        {
            string r = recentRaw!.Trim();
            includeRecent = string.Equals(r, "1", StringComparison.Ordinal) ||
                            string.Equals(r, "true", StringComparison.OrdinalIgnoreCase);
        }

        query = new HitboxStatsQuery(parsedPlayerId, parsedUserId, includeRecent);
        return true;
    }

    /// <summary>从查询串（如 <c>player_id=5&amp;recent=1</c> 或 <c>?userid=abc</c>）解析参数；纯路由名（无 '='）视为默认空查询。</summary>
    public static bool TryParseQueryString(
        string? queryOrPath,
        out HitboxStatsQuery query,
        out string? errorMessage)
    {
        string? playerIdRaw = null;
        string? userIdRaw = null;
        string? userIdAltRaw = null;
        string? recentRaw = null;

        if (!string.IsNullOrWhiteSpace(queryOrPath))
        {
            string raw = queryOrPath!.Trim();
            int q = raw.IndexOf('?');
            if (q >= 0)
                raw = raw.Substring(q + 1);

            if (raw.IndexOf('=') >= 0)
            {
                foreach (string pair in raw.Split('&'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0)
                        continue;
                    if (!TrySafeUnescape(pair.Substring(0, eq), out string k) ||
                        !TrySafeUnescape(pair.Substring(eq + 1), out string v))
                    {
                        query = default;
                        errorMessage = Hitbox11Localization.T(
                            "查询参数包含非法百分号编码",
                            "Query parameter contains malformed percent-encoding");
                        return false;
                    }
                    if (k.Equals("player_id", StringComparison.OrdinalIgnoreCase))
                        playerIdRaw = v;
                    else if (k.Equals("userid", StringComparison.OrdinalIgnoreCase))
                        userIdRaw = v;
                    else if (k.Equals("user_id", StringComparison.OrdinalIgnoreCase))
                        userIdAltRaw = v;
                    else if (k.Equals("recent", StringComparison.OrdinalIgnoreCase))
                        recentRaw = v;
                }
            }
        }

        return TryParse(playerIdRaw, userIdRaw, userIdAltRaw, recentRaw, out query, out errorMessage);
    }

    private static bool TrySafeUnescape(string raw, out string decoded)
    {
        decoded = "";
        if (string.IsNullOrEmpty(raw))
            return true;

        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] == '%')
            {
                if (i + 2 >= raw.Length || !IsHexDigit(raw[i + 1]) || !IsHexDigit(raw[i + 2]))
                    return false;
                i += 2;
            }
        }

        try
        {
            decoded = Uri.UnescapeDataString(raw).Trim();
            return true;
        }
        catch (UriFormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsHexDigit(char c) =>
        (c >= '0' && c <= '9') ||
        (c >= 'a' && c <= 'f') ||
        (c >= 'A' && c <= 'F');
}

/// <summary>
/// 每局枪械人体 11 区命中部位统计服务（线程安全、可注入时钟与容量上限、支持历史回合快照归档）。
/// </summary>
public sealed class HitboxStatsService
{
    public const int DefaultMaxPlayers = 200;
    public const int DefaultMaxWeapons = 64;
    public const int DefaultMaxRecent = 50;
    public const int DefaultMaxHistoryRounds = 5;

    private readonly object _lock = new object();
    private readonly Func<DateTime> _utcNow;
    private readonly int _maxPlayers;
    private readonly int _maxWeapons;
    private readonly int _maxRecent;
    private readonly int _maxHistoryRounds;

    private readonly ZoneStatsBucket _summary = new ZoneStatsBucket();
    private readonly Dictionary<string, PlayerRecord> _players = new Dictionary<string, PlayerRecord>(StringComparer.Ordinal);
    private readonly Dictionary<string, WeaponRecord> _weapons = new Dictionary<string, WeaponRecord>(StringComparer.Ordinal);
    private readonly RecentHitRecord[] _recentRing;
    private readonly List<JObject> _history = new List<JObject>();
    private int _recentHead;
    private int _recentCount;
    private int _playersOverflow;

    public HitboxStatsService(
        Func<DateTime>? utcNow = null,
        int maxPlayers = DefaultMaxPlayers,
        int maxWeapons = DefaultMaxWeapons,
        int maxRecent = DefaultMaxRecent,
        int maxHistoryRounds = DefaultMaxHistoryRounds)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _maxPlayers = maxPlayers > 0 ? maxPlayers : DefaultMaxPlayers;
        _maxWeapons = maxWeapons > 0 ? maxWeapons : DefaultMaxWeapons;
        _maxRecent = maxRecent > 0 ? maxRecent : DefaultMaxRecent;
        _maxHistoryRounds = maxHistoryRounds >= 0 ? maxHistoryRounds : DefaultMaxHistoryRounds;
        _recentRing = new RecentHitRecord[_maxRecent];
    }

    public int PlayersOverflow
    {
        get
        {
            lock (_lock)
                return _playersOverflow;
        }
    }

    public int HistoryCount
    {
        get
        {
            lock (_lock)
                return _history.Count;
        }
    }

    public event Action<HitRecordedEventArgs>? HitRecorded;
    public event Action<RoundStatsArchivedEventArgs>? RoundStatsArchived;
    public event Action<StatsResetEventArgs>? StatsReset;

    public HitboxClassification RecordHit(
        HitboxPlayerKey attackerKey,
        HitboxPlayerKey victimKey,
        string? weapon,
        double damage,
        HitboxCoarse coarse,
        HitboxFineHint? hint = null)
    {
        if (!HitboxStatsPolicy.IsFinite(damage) || damage <= 0.0)
            return new HitboxClassification(coarse, null, HitboxStatsPolicy.SourceNative);

        HitboxClassification classified = HitboxStatsPolicy.Classify(coarse, hint);
        string weaponName = string.IsNullOrWhiteSpace(weapon) ? "Unknown" : weapon!.Trim();
        DateTime nowUtc = _utcNow().ToUniversalTime();

        lock (_lock)
        {
            _summary.Add(classified.Coarse, classified.FineZone, damage);

            if (_weapons.TryGetValue(weaponName, out WeaponRecord? wRec))
            {
                wRec.Hits++;
                wRec.Damage += damage;
                if (classified.Coarse == HitboxCoarse.Head)
                    wRec.Headshots++;
            }
            else if (_weapons.Count < _maxWeapons)
            {
                _weapons[weaponName] = new WeaponRecord
                {
                    Weapon = weaponName,
                    Hits = 1,
                    Damage = damage,
                    Headshots = classified.Coarse == HitboxCoarse.Head ? 1 : 0,
                };
            }

            PlayerRecord? attackerRec = GetOrCreatePlayerLocked(attackerKey);
            attackerRec?.Dealt.Add(classified.Coarse, classified.FineZone, damage);

            PlayerRecord? victimRec = GetOrCreatePlayerLocked(victimKey);
            victimRec?.Taken.Add(classified.Coarse, classified.FineZone, damage);

            var recent = new RecentHitRecord(
                nowUtc,
                weaponName,
                HitboxStatsPolicy.CoarseToString(classified.Coarse),
                classified.FineZone,
                classified.Source,
                hint?.HitboxName,
                hint != null ? hint.HitboxIndex : (int?)null,
                hint != null && HitboxStatsPolicy.IsFinite(hint.HeightRatio) ? hint.HeightRatio : (double?)null,
                hint != null && HitboxStatsPolicy.IsFinite(hint.LateralMeters) ? hint.LateralMeters : (double?)null,
                damage,
                attackerKey.PlayerId,
                attackerKey.UserId,
                victimKey.PlayerId,
                victimKey.UserId);

            int writePos = (_recentHead + _recentCount) % _maxRecent;
            if (_recentCount == _maxRecent)
            {
                _recentRing[_recentHead] = recent;
                _recentHead = (_recentHead + 1) % _maxRecent;
            }
            else
            {
                _recentRing[writePos] = recent;
                _recentCount++;
            }
        }

        SafeInvokeEvent(
            HitRecorded,
            new HitRecordedEventArgs(
                attackerKey,
                victimKey,
                weaponName,
                damage,
                classified,
                hint,
                nowUtc),
            nameof(HitRecorded));

        return classified;
    }

    /// <summary>归档当前回合非空统计快照至有界历史队列（受 MaxHistoryRounds 约束）。</summary>
    public void ArchiveCurrentRound(string? fineCaptureStatus = null)
    {
        if (_maxHistoryRounds <= 0)
            return;

        int countAfter;
        HitZoneSummarySnapshot typedSummary;
        DateTime archivedAtUtc;
        lock (_lock)
        {
            if (_summary.TotalHits <= 0)
                return;

            archivedAtUtc = _utcNow().ToUniversalTime();
            JObject snapshot = BuildSnapshotLocked(
                filterPlayerId: null,
                normalizedUserFilter: null,
                includeRecent: false,
                effectiveFineCapture: string.IsNullOrWhiteSpace(fineCaptureStatus) ? "unavailable" : fineCaptureStatus!,
                roundStarted: false);
            snapshot["archived_at_utc"] = archivedAtUtc.ToString("o", CultureInfo.InvariantCulture);

            _history.Add(snapshot);
            while (_history.Count > _maxHistoryRounds)
                _history.RemoveAt(0);
            countAfter = _history.Count;
            typedSummary = BuildTypedZoneSummaryLocked(_summary);
        }

        SafeInvokeEvent(
            RoundStatsArchived,
            new RoundStatsArchivedEventArgs(typedSummary, countAfter, archivedAtUtc),
            nameof(RoundStatsArchived));
    }

    public JArray GetHistorySnapshot()
    {
        lock (_lock)
        {
            var arr = new JArray();
            for (int i = 0; i < _history.Count; i++)
                arr.Add(_history[i].DeepClone());
            return arr;
        }
    }

    public void Reset(bool clearHistory = false)
    {
        lock (_lock)
        {
            _summary.Reset();
            _players.Clear();
            _weapons.Clear();
            Array.Clear(_recentRing, 0, _recentRing.Length);
            _recentHead = 0;
            _recentCount = 0;
            _playersOverflow = 0;
            if (clearHistory)
                _history.Clear();
        }

        SafeInvokeEvent(
            StatsReset,
            new StatsResetEventArgs(clearHistory, _utcNow().ToUniversalTime()),
            nameof(StatsReset));
    }

    private static void SafeInvokeEvent<T>(Action<T>? handler, T args, string eventName)
    {
        if (handler == null) return;
        foreach (Delegate d in handler.GetInvocationList())
        {
            try
            {
                ((Action<T>)d)(args);
            }
            catch (Exception ex)
            {
                Hitbox11Log.Warn($"[HitINF] 统计事件 {eventName} 订阅方抛出异常（已隔离）: {ex.Message}");
            }
        }
    }

    public HitZoneSummarySnapshot GetTypedSummarySnapshot()
    {
        lock (_lock)
            return BuildTypedZoneSummaryLocked(_summary);
    }

    public PlayerHitStatsSnapshot? GetTypedPlayerSnapshot(int? playerId = null, string? userId = null)
    {
        string? normalizedUser = string.IsNullOrWhiteSpace(userId) ? null : userId!.Trim();
        if (!playerId.HasValue && normalizedUser == null)
            return null;

        lock (_lock)
        {
            foreach (PlayerRecord rec in _players.Values)
            {
                if (playerId.HasValue && rec.PlayerId != playerId.Value)
                    continue;
                if (normalizedUser != null &&
                    !string.Equals(rec.UserId, normalizedUser, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(rec.StorageKey, normalizedUser, StringComparison.OrdinalIgnoreCase))
                    continue;

                return new PlayerHitStatsSnapshot(
                    rec.PlayerId,
                    rec.UserId,
                    rec.Nickname,
                    BuildTypedZoneSummaryLocked(rec.Dealt),
                    BuildTypedZoneSummaryLocked(rec.Taken));
            }
        }
        return null;
    }

    public IReadOnlyList<PlayerHitStatsSnapshot> GetTypedAllPlayersSnapshot()
    {
        lock (_lock)
        {
            var list = new List<PlayerHitStatsSnapshot>(_players.Count);
            foreach (PlayerRecord rec in _players.Values
                .OrderByDescending(p => p.Dealt.TotalHits + p.Taken.TotalHits)
                .ThenBy(p => p.PlayerId)
                .ThenBy(p => p.StorageKey, StringComparer.Ordinal))
            {
                list.Add(new PlayerHitStatsSnapshot(
                    rec.PlayerId,
                    rec.UserId,
                    rec.Nickname,
                    BuildTypedZoneSummaryLocked(rec.Dealt),
                    BuildTypedZoneSummaryLocked(rec.Taken)));
            }
            return list;
        }
    }

    public IReadOnlyList<WeaponHitStatsSnapshot> GetTypedWeaponsSnapshot()
    {
        lock (_lock)
        {
            var list = new List<WeaponHitStatsSnapshot>(_weapons.Count);
            foreach (WeaponRecord w in _weapons.Values
                .OrderByDescending(x => x.Hits)
                .ThenByDescending(x => x.Damage)
                .ThenBy(x => x.Weapon, StringComparer.Ordinal))
            {
                list.Add(new WeaponHitStatsSnapshot(
                    w.Weapon,
                    w.Hits,
                    Round1(w.Damage),
                    w.Headshots,
                    Percent(w.Headshots, w.Hits)));
            }
            return list;
        }
    }

    public IReadOnlyList<HitRecordSnapshot> GetTypedRecentHits(int maxCount = DefaultMaxRecent)
    {
        if (maxCount <= 0)
            return Array.Empty<HitRecordSnapshot>();

        lock (_lock)
        {
            int take = Math.Min(_recentCount, maxCount);
            if (take <= 0)
                return Array.Empty<HitRecordSnapshot>();

            var list = new List<HitRecordSnapshot>(take);
            int startOffset = _recentCount - take;
            for (int i = startOffset; i < _recentCount; i++)
            {
                RecentHitRecord r = _recentRing[(_recentHead + i) % _maxRecent];
                HitboxCoarse coarse = r.Coarse == HitboxStatsPolicy.CoarseHead
                    ? HitboxCoarse.Head
                    : r.Coarse == HitboxStatsPolicy.CoarseLimb
                        ? HitboxCoarse.Limb
                        : HitboxCoarse.Body;
                list.Add(new HitRecordSnapshot(
                    r.TimeUtc,
                    r.Weapon,
                    coarse,
                    r.Fine,
                    r.Source,
                    r.HitboxName,
                    r.HitboxIndex,
                    r.HeightRatio,
                    r.LateralMeters,
                    Round1(r.Damage),
                    r.AttackerPlayerId,
                    r.AttackerUserId,
                    r.VictimPlayerId,
                    r.VictimUserId));
            }
            return list;
        }
    }

    private static HitZoneSummarySnapshot BuildTypedZoneSummaryLocked(ZoneStatsBucket bucket)
    {
        var coarseDict = new Dictionary<string, HitZoneMetric>(3, StringComparer.Ordinal)
        {
            [HitboxStatsPolicy.CoarseHead] = new HitZoneMetric(
                HitboxStatsPolicy.CoarseHead,
                bucket.CoarseHits[0],
                Round1(bucket.CoarseDamage[0]),
                Percent(bucket.CoarseHits[0], bucket.TotalHits)),
            [HitboxStatsPolicy.CoarseBody] = new HitZoneMetric(
                HitboxStatsPolicy.CoarseBody,
                bucket.CoarseHits[1],
                Round1(bucket.CoarseDamage[1]),
                Percent(bucket.CoarseHits[1], bucket.TotalHits)),
            [HitboxStatsPolicy.CoarseLimb] = new HitZoneMetric(
                HitboxStatsPolicy.CoarseLimb,
                bucket.CoarseHits[2],
                Round1(bucket.CoarseDamage[2]),
                Percent(bucket.CoarseHits[2], bucket.TotalHits)),
        };

        var fineDict = new Dictionary<string, HitZoneMetric>(HitboxStatsPolicy.AllFineZones.Length, StringComparer.Ordinal);
        for (int i = 0; i < HitboxStatsPolicy.AllFineZones.Length; i++)
        {
            string zone = HitboxStatsPolicy.AllFineZones[i];
            fineDict[zone] = new HitZoneMetric(
                zone,
                bucket.FineZoneHits[i],
                Round1(bucket.FineZoneDamage[i]),
                Percent(bucket.FineZoneHits[i], bucket.FineHits));
        }

        return new HitZoneSummarySnapshot(
            totalHits: bucket.TotalHits,
            totalDamage: Round1(bucket.TotalDamage),
            fineHits: bucket.FineHits,
            fineDamage: Round1(bucket.FineDamage),
            coarseOnlyHits: bucket.CoarseOnlyHits,
            headshotRatePercent: Percent(bucket.CoarseHits[0], bucket.TotalHits),
            granularity: ResolveGranularity(bucket.TotalHits, bucket.FineHits, bucket.CoarseOnlyHits),
            coarseZones: coarseDict,
            fineZones: fineDict);
    }

    public JObject BuildSnapshot(
        int? filterPlayerId = null,
        string? filterUserId = null,
        bool includeRecent = false,
        bool enabled = true,
        string? fineCaptureStatus = null,
        bool roundStarted = false)
    {
        string effectiveFineCapture = !enabled
            ? "disabled"
            : string.IsNullOrWhiteSpace(fineCaptureStatus)
                ? "unavailable"
                : fineCaptureStatus!;

        if (!enabled)
        {
            var emptySummary = BuildEmptySummaryObject();
            var disabledRoot = new JObject
            {
                ["success"] = true,
                ["lang"] = Hitbox11Localization.Language,
                ["enabled"] = false,
                ["fine_capture"] = "disabled",
                ["round_started"] = roundStarted,
                ["summary"] = emptySummary,
                ["players"] = new JArray(),
                ["players_truncated"] = false,
            };
            if (includeRecent)
                disabledRoot["recent"] = new JArray();
            return disabledRoot;
        }

        string? normalizedUserFilter = string.IsNullOrWhiteSpace(filterUserId) ? null : filterUserId!.Trim();

        lock (_lock)
        {
            return BuildSnapshotLocked(filterPlayerId, normalizedUserFilter, includeRecent, effectiveFineCapture, roundStarted);
        }
    }

    private JObject BuildSnapshotLocked(
        int? filterPlayerId,
        string? normalizedUserFilter,
        bool includeRecent,
        string effectiveFineCapture,
        bool roundStarted)
    {
        JObject summaryObj = BuildZoneBlockObject(_summary);
        var weaponArr = new JArray();
        foreach (WeaponRecord w in _weapons.Values
            .OrderByDescending(x => x.Hits)
            .ThenByDescending(x => x.Damage)
            .ThenBy(x => x.Weapon, StringComparer.Ordinal))
        {
            weaponArr.Add(new JObject
            {
                ["weapon"] = w.Weapon,
                ["hits"] = w.Hits,
                ["damage"] = Round1(w.Damage),
                ["headshots"] = w.Headshots,
                ["headshot_rate"] = Percent(w.Headshots, w.Hits),
            });
        }
        summaryObj["by_weapon"] = weaponArr;

        var playersArr = new JArray();
        foreach (PlayerRecord rec in _players.Values
            .OrderByDescending(p => p.Dealt.TotalHits + p.Taken.TotalHits)
            .ThenBy(p => p.PlayerId)
            .ThenBy(p => p.StorageKey, StringComparer.Ordinal))
        {
            if (filterPlayerId.HasValue && rec.PlayerId != filterPlayerId.Value)
                continue;
            if (normalizedUserFilter != null &&
                !string.Equals(rec.UserId, normalizedUserFilter, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(rec.StorageKey, normalizedUserFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            playersArr.Add(new JObject
            {
                ["player_id"] = rec.PlayerId,
                ["user_id"] = rec.UserId,
                ["nickname"] = rec.Nickname,
                ["dealt"] = BuildZoneBlockObject(rec.Dealt),
                ["taken"] = BuildZoneBlockObject(rec.Taken),
            });
        }

        var root = new JObject
        {
            ["success"] = true,
            ["lang"] = Hitbox11Localization.Language,
            ["enabled"] = true,
            ["fine_capture"] = effectiveFineCapture,
            ["round_started"] = roundStarted,
            ["summary"] = summaryObj,
            ["players"] = playersArr,
            ["players_truncated"] = _playersOverflow > 0,
        };

        if (includeRecent)
        {
            var recentArr = new JArray();
            for (int i = 0; i < _recentCount; i++)
            {
                int idx = (_recentHead + i) % _maxRecent;
                RecentHitRecord r = _recentRing[idx];
                recentArr.Add(new JObject
                {
                    ["time_utc"] = r.TimeUtc.ToString("o", CultureInfo.InvariantCulture),
                    ["weapon"] = r.Weapon,
                    ["coarse"] = r.Coarse,
                    ["fine"] = r.Fine != null ? new JValue(r.Fine) : JValue.CreateNull(),
                    ["source"] = r.Source,
                    ["hitbox_name"] = r.HitboxName != null ? new JValue(r.HitboxName) : JValue.CreateNull(),
                    ["hitbox_index"] = r.HitboxIndex.HasValue ? new JValue(r.HitboxIndex.Value) : JValue.CreateNull(),
                    ["height_ratio"] = r.HeightRatio.HasValue ? new JValue(Math.Round(r.HeightRatio.Value, 4, MidpointRounding.AwayFromZero)) : JValue.CreateNull(),
                    ["lateral_m"] = r.LateralMeters.HasValue ? new JValue(Math.Round(r.LateralMeters.Value, 4, MidpointRounding.AwayFromZero)) : JValue.CreateNull(),
                    ["damage"] = Round1(r.Damage),
                    ["attacker_player_id"] = r.AttackerPlayerId,
                    ["attacker_user_id"] = r.AttackerUserId,
                    ["victim_player_id"] = r.VictimPlayerId,
                    ["victim_user_id"] = r.VictimUserId,
                });
            }
            root["recent"] = recentArr;
        }

        return root;
    }

    public JObject BuildCompactSummary(bool enabled = true)
    {
        if (!enabled)
        {
            return new JObject
            {
                ["enabled"] = false,
                ["total_hits"] = 0,
                ["headshot_rate"] = 0.0,
                ["granularity"] = "none",
                ["coarse"] = new JObject
                {
                    [HitboxStatsPolicy.CoarseHead] = new JObject { ["hits"] = 0, ["hit_percent"] = 0.0 },
                    [HitboxStatsPolicy.CoarseBody] = new JObject { ["hits"] = 0, ["hit_percent"] = 0.0 },
                    [HitboxStatsPolicy.CoarseLimb] = new JObject { ["hits"] = 0, ["hit_percent"] = 0.0 },
                },
            };
        }

        lock (_lock)
        {
            int totalHits = _summary.TotalHits;
            int headHits = _summary.CoarseHits[0];
            int bodyHits = _summary.CoarseHits[1];
            int limbHits = _summary.CoarseHits[2];

            return new JObject
            {
                ["enabled"] = true,
                ["total_hits"] = totalHits,
                ["headshot_rate"] = Percent(headHits, totalHits),
                ["granularity"] = ResolveGranularity(_summary.TotalHits, _summary.FineHits, _summary.CoarseOnlyHits),
                ["coarse"] = new JObject
                {
                    [HitboxStatsPolicy.CoarseHead] = new JObject
                    {
                        ["hits"] = headHits,
                        ["hit_percent"] = Percent(headHits, totalHits),
                    },
                    [HitboxStatsPolicy.CoarseBody] = new JObject
                    {
                        ["hits"] = bodyHits,
                        ["hit_percent"] = Percent(bodyHits, totalHits),
                    },
                    [HitboxStatsPolicy.CoarseLimb] = new JObject
                    {
                        ["hits"] = limbHits,
                        ["hit_percent"] = Percent(limbHits, totalHits),
                    },
                },
            };
        }
    }

    internal (int TotalHits, int FineHits, int CoarseOnlyHits, double HeadshotRate, string Granularity, int TrackedPlayers) GetOverviewMetrics()
    {
        lock (_lock)
        {
            int total = _summary.TotalHits;
            int head = _summary.CoarseHits[0];
            return (
                total,
                _summary.FineHits,
                _summary.CoarseOnlyHits,
                Percent(head, total),
                ResolveGranularity(total, _summary.FineHits, _summary.CoarseOnlyHits),
                _players.Count);
        }
    }

    private PlayerRecord? GetOrCreatePlayerLocked(HitboxPlayerKey key)
    {
        string storageKey = key.ResolveStorageKey();
        if (_players.TryGetValue(storageKey, out PlayerRecord? existing))
        {
            existing.PlayerId = key.PlayerId;
            if (!string.IsNullOrEmpty(key.Nickname))
                existing.Nickname = key.Nickname;
            if (!string.IsNullOrEmpty(key.UserId))
                existing.UserId = key.UserId;
            return existing;
        }

        if (_players.Count >= _maxPlayers)
        {
            _playersOverflow++;
            return null;
        }

        var created = new PlayerRecord(storageKey, key.PlayerId, key.UserId, key.Nickname);
        _players[storageKey] = created;
        return created;
    }

    private static JObject BuildEmptySummaryObject()
    {
        var empty = new ZoneStatsBucket();
        JObject obj = BuildZoneBlockObject(empty);
        obj["by_weapon"] = new JArray();
        return obj;
    }

    private static JObject BuildZoneBlockObject(ZoneStatsBucket bucket)
    {
        int totalHits = bucket.TotalHits;
        double totalDamage = bucket.TotalDamage;
        int fineHits = bucket.FineHits;
        double fineDamage = bucket.FineDamage;

        var coarseObj = new JObject
        {
            [HitboxStatsPolicy.CoarseHead] = BuildZoneEntry(bucket.CoarseHits[0], bucket.CoarseDamage[0], totalHits, totalDamage),
            [HitboxStatsPolicy.CoarseBody] = BuildZoneEntry(bucket.CoarseHits[1], bucket.CoarseDamage[1], totalHits, totalDamage),
            [HitboxStatsPolicy.CoarseLimb] = BuildZoneEntry(bucket.CoarseHits[2], bucket.CoarseDamage[2], totalHits, totalDamage),
        };

        var fineObj = new JObject();
        for (int i = 0; i < HitboxStatsPolicy.AllFineZones.Length; i++)
        {
            string zoneName = HitboxStatsPolicy.AllFineZones[i];
            fineObj[zoneName] = BuildZoneEntry(bucket.FineZoneHits[i], bucket.FineZoneDamage[i], fineHits, fineDamage);
        }

        return new JObject
        {
            ["total_hits"] = totalHits,
            ["total_damage"] = Round1(totalDamage),
            ["headshot_rate"] = Percent(bucket.CoarseHits[0], totalHits),
            ["granularity"] = ResolveGranularity(totalHits, fineHits, bucket.CoarseOnlyHits),
            ["fine_hits"] = fineHits,
            ["coarse_only_hits"] = bucket.CoarseOnlyHits,
            ["coarse"] = coarseObj,
            ["fine"] = fineObj,
        };
    }

    private static JObject BuildZoneEntry(int hits, double damage, int denomHits, double denomDamage)
    {
        return new JObject
        {
            ["hits"] = hits,
            ["damage"] = Round1(damage),
            ["hit_percent"] = Percent(hits, denomHits),
            ["damage_percent"] = Percent(damage, denomDamage),
        };
    }

    private static string ResolveGranularity(int totalHits, int fineHits, int coarseOnlyHits)
    {
        if (totalHits <= 0) return "none";
        if (fineHits > 0 && coarseOnlyHits == 0) return "fine";
        if (fineHits == 0) return "coarse";
        return "mixed";
    }

    private static double Round1(double value)
    {
        if (!HitboxStatsPolicy.IsFinite(value) || value <= 0.0)
            return 0.0;
        return Math.Round(value, 1, MidpointRounding.AwayFromZero);
    }

    private static double Percent(double numerator, double denominator)
    {
        if (!HitboxStatsPolicy.IsFinite(numerator) || !HitboxStatsPolicy.IsFinite(denominator) ||
            numerator <= 0.0 || denominator <= 0.0)
            return 0.0;
        double pct = Math.Round(numerator * 100.0 / denominator, 1, MidpointRounding.AwayFromZero);
        if (pct < 0.0) return 0.0;
        if (pct > 100.0) return 100.0;
        return pct;
    }

    private sealed class ZoneStatsBucket
    {
        public readonly int[] CoarseHits = new int[3];
        public readonly double[] CoarseDamage = new double[3];
        public readonly int[] FineZoneHits = new int[HitboxStatsPolicy.AllFineZones.Length];
        public readonly double[] FineZoneDamage = new double[HitboxStatsPolicy.AllFineZones.Length];

        public int TotalHits;
        public double TotalDamage;
        public int FineHits;
        public double FineDamage;
        public int CoarseOnlyHits;

        public void Add(HitboxCoarse coarse, string? fineZone, double damage)
        {
            TotalHits++;
            TotalDamage += damage;

            int coarseIdx = coarse == HitboxCoarse.Head ? 0 : coarse == HitboxCoarse.Limb ? 2 : 1;
            CoarseHits[coarseIdx]++;
            CoarseDamage[coarseIdx] += damage;

            if (fineZone != null)
            {
                FineHits++;
                FineDamage += damage;
                int fineIdx = ResolveFineIndex(fineZone);
                FineZoneHits[fineIdx]++;
                FineZoneDamage[fineIdx] += damage;
            }
            else
            {
                CoarseOnlyHits++;
            }
        }

        public void Reset()
        {
            Array.Clear(CoarseHits, 0, CoarseHits.Length);
            Array.Clear(CoarseDamage, 0, CoarseDamage.Length);
            Array.Clear(FineZoneHits, 0, FineZoneHits.Length);
            Array.Clear(FineZoneDamage, 0, FineZoneDamage.Length);
            TotalHits = 0;
            TotalDamage = 0.0;
            FineHits = 0;
            FineDamage = 0.0;
            CoarseOnlyHits = 0;
        }

        private static int ResolveFineIndex(string fineZone)
        {
            int idx = Array.IndexOf(HitboxStatsPolicy.AllFineZones, fineZone);
            return idx >= 0 ? idx : HitboxStatsPolicy.AllFineZones.Length - 1;
        }
    }

    private sealed class PlayerRecord
    {
        public string StorageKey { get; }
        public int PlayerId { get; set; }
        public string UserId { get; set; }
        public string Nickname { get; set; }
        public ZoneStatsBucket Dealt { get; } = new ZoneStatsBucket();
        public ZoneStatsBucket Taken { get; } = new ZoneStatsBucket();

        public PlayerRecord(string storageKey, int playerId, string userId, string nickname)
        {
            StorageKey = storageKey;
            PlayerId = playerId;
            UserId = userId;
            Nickname = nickname;
        }
    }

    private sealed class WeaponRecord
    {
        public string Weapon { get; set; } = "";
        public int Hits { get; set; }
        public double Damage { get; set; }
        public int Headshots { get; set; }
    }

    private readonly struct RecentHitRecord
    {
        public DateTime TimeUtc { get; }
        public string Weapon { get; }
        public string Coarse { get; }
        public string? Fine { get; }
        public string Source { get; }
        public string? HitboxName { get; }
        public int? HitboxIndex { get; }
        public double? HeightRatio { get; }
        public double? LateralMeters { get; }
        public double Damage { get; }
        public int AttackerPlayerId { get; }
        public string AttackerUserId { get; }
        public int VictimPlayerId { get; }
        public string VictimUserId { get; }

        public RecentHitRecord(
            DateTime timeUtc,
            string weapon,
            string coarse,
            string? fine,
            string source,
            string? hitboxName,
            int? hitboxIndex,
            double? heightRatio,
            double? lateralMeters,
            double damage,
            int attackerPlayerId,
            string attackerUserId,
            int victimPlayerId,
            string victimUserId)
        {
            TimeUtc = timeUtc;
            Weapon = weapon;
            Coarse = coarse;
            Fine = fine;
            Source = source;
            HitboxName = hitboxName;
            HitboxIndex = hitboxIndex;
            HeightRatio = heightRatio;
            LateralMeters = lateralMeters;
            Damage = damage;
            AttackerPlayerId = attackerPlayerId;
            AttackerUserId = attackerUserId;
            VictimPlayerId = victimPlayerId;
            VictimUserId = victimUserId;
        }
    }
}
