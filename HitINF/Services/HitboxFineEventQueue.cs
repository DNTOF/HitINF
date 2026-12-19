// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace HitINF.Services;

/// <summary>
/// 命中细分区 LabAPI 1.2 事件备选路径的短时 FIFO 队列（纯逻辑，无 Unity / LabAPI 依赖，可单测）。
/// </summary>
public sealed class HitboxFineEventQueue
{
    public const long DefaultTtlMs = 250;
    public const int DefaultMaxPerPair = 32;
    public const int DefaultMaxTotalEntries = 512;

    private readonly struct PairKey : IEquatable<PairKey>
    {
        public readonly uint AttackerNetId;
        public readonly uint VictimNetId;

        public PairKey(uint attackerNetId, uint victimNetId)
        {
            AttackerNetId = attackerNetId;
            VictimNetId = victimNetId;
        }

        public bool Equals(PairKey other) =>
            AttackerNetId == other.AttackerNetId && VictimNetId == other.VictimNetId;

        public override bool Equals(object? obj) => obj is PairKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)AttackerNetId * 397) ^ (int)VictimNetId;
            }
        }
    }

    private readonly struct TimedHint
    {
        public readonly HitboxFineHint Hint;
        public readonly HitboxCoarse? ExpectedCoarse;
        public readonly long EnqueuedMs;

        public TimedHint(HitboxFineHint hint, HitboxCoarse? expectedCoarse, long enqueuedMs)
        {
            Hint = hint;
            ExpectedCoarse = expectedCoarse;
            EnqueuedMs = enqueuedMs;
        }
    }

    private readonly object _lock = new object();
    private readonly Dictionary<PairKey, Queue<TimedHint>> _queues = new Dictionary<PairKey, Queue<TimedHint>>();
    private readonly Func<long> _clockMs;
    private readonly long _ttlMs;
    private readonly int _maxPerPair;
    private readonly int _maxTotalEntries;
    private int _totalCount;

    public HitboxFineEventQueue(
        long ttlMs = DefaultTtlMs,
        int maxPerPair = DefaultMaxPerPair,
        int maxTotalEntries = DefaultMaxTotalEntries,
        Func<long>? clockMs = null)
    {
        _ttlMs = ttlMs > 0 ? ttlMs : DefaultTtlMs;
        _maxPerPair = maxPerPair > 0 ? maxPerPair : DefaultMaxPerPair;
        _maxTotalEntries = maxTotalEntries > 0 ? maxTotalEntries : DefaultMaxTotalEntries;
        _clockMs = clockMs ?? DefaultClockMs;
    }

    public int Count
    {
        get
        {
            lock (_lock)
                return _totalCount;
        }
    }

    public void Enqueue(uint attackerNetId, uint victimNetId, HitboxFineHint? hint) =>
        Enqueue(attackerNetId, victimNetId, hint, expectedCoarse: null);

    public void Enqueue(uint attackerNetId, uint victimNetId, HitboxFineHint? hint, HitboxCoarse? expectedCoarse)
    {
        if (hint == null)
            return;

        long now = _clockMs();
        var key = new PairKey(attackerNetId, victimNetId);

        lock (_lock)
        {
            if (_totalCount >= _maxTotalEntries)
                PruneExpiredLocked(now);

            if (_totalCount >= _maxTotalEntries)
            {
                _queues.Clear();
                _totalCount = 0;
            }

            if (!_queues.TryGetValue(key, out Queue<TimedHint>? q))
            {
                q = new Queue<TimedHint>(4);
                _queues[key] = q;
            }

            while (q.Count > 0 && IsExpired(q.Peek().EnqueuedMs, now))
            {
                q.Dequeue();
                _totalCount--;
            }

            while (q.Count >= _maxPerPair)
            {
                q.Dequeue();
                _totalCount--;
            }

            q.Enqueue(new TimedHint(hint, expectedCoarse, now));
            _totalCount++;
        }
    }

    public bool TryDequeue(uint attackerNetId, uint victimNetId, out HitboxFineHint? hint) =>
        TryDequeueInternal(attackerNetId, victimNetId, expectedCoarse: null, out hint);

    public bool TryDequeue(uint attackerNetId, uint victimNetId, HitboxCoarse expectedCoarse, out HitboxFineHint? hint) =>
        TryDequeueInternal(attackerNetId, victimNetId, expectedCoarse, out hint);

    private bool TryDequeueInternal(
        uint attackerNetId,
        uint victimNetId,
        HitboxCoarse? expectedCoarse,
        out HitboxFineHint? hint)
    {
        hint = null;
        long now = _clockMs();
        var key = new PairKey(attackerNetId, victimNetId);

        lock (_lock)
        {
            if (!_queues.TryGetValue(key, out Queue<TimedHint>? q))
                return false;

            while (q.Count > 0)
            {
                TimedHint item = q.Dequeue();
                _totalCount--;
                if (IsExpired(item.EnqueuedMs, now))
                    continue;
                if (expectedCoarse.HasValue && item.ExpectedCoarse.HasValue &&
                    item.ExpectedCoarse.Value != expectedCoarse.Value)
                    continue;

                if (q.Count == 0)
                    _queues.Remove(key);
                hint = item.Hint;
                return true;
            }

            _queues.Remove(key);
            return false;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _queues.Clear();
            _totalCount = 0;
        }
    }

    private bool IsExpired(long enqueuedMs, long nowMs)
    {
        long elapsed = nowMs - enqueuedMs;
        return elapsed < 0 || elapsed > _ttlMs;
    }

    private void PruneExpiredLocked(long nowMs)
    {
        List<PairKey>? emptyKeys = null;
        foreach (var kv in _queues)
        {
            Queue<TimedHint> q = kv.Value;
            while (q.Count > 0 && IsExpired(q.Peek().EnqueuedMs, nowMs))
            {
                q.Dequeue();
                _totalCount--;
            }

            if (q.Count == 0)
                (emptyKeys ??= new List<PairKey>()).Add(kv.Key);
        }

        if (emptyKeys != null)
        {
            for (int i = 0; i < emptyKeys.Count; i++)
                _queues.Remove(emptyKeys[i]);
        }
    }

    private static long DefaultClockMs() =>
        (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
}
