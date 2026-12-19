// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace HitINF.Services;

/// <summary>原生粗命中分区（对应游戏 HitboxType 的 Body / Limb / Headshot）。</summary>
public enum HitboxCoarse
{
    Body,
    Limb,
    Head,
}

/// <summary>由游戏层在受击瞬间采集的细分区几何与名称提示（纯数据对象，无 Unity / LabAPI 依赖）。</summary>
public sealed class HitboxFineHint
{
    public string? HitboxName { get; }
    public int HitboxIndex { get; }
    public double HeightRatio { get; }
    public double LateralMeters { get; }

    public HitboxFineHint(
        string? hitboxName,
        int hitboxIndex = -1,
        double heightRatio = double.NaN,
        double lateralMeters = double.NaN)
    {
        HitboxName = hitboxName;
        HitboxIndex = hitboxIndex;
        HeightRatio = heightRatio;
        LateralMeters = lateralMeters;
    }
}

/// <summary>单次命中的分类结果（原生粗分区 + 可选 11 区细分区 + 细分区判定来源）。</summary>
public readonly struct HitboxClassification
{
    public HitboxCoarse Coarse { get; }
    public string? FineZone { get; }
    public string Source { get; }

    public HitboxClassification(HitboxCoarse coarse, string? fineZone, string source)
    {
        Coarse = coarse;
        FineZone = fineZone;
        Source = source;
    }

    public void Deconstruct(out HitboxCoarse coarse, out string? fineZone, out string source)
    {
        coarse = Coarse;
        fineZone = FineZone;
        source = Source;
    }
}

/// <summary>
/// 人体 11 区细分命中部位分类策略（纯逻辑，零 SLDataAPI / Unity / LabAPI 依赖）。
/// </summary>
public static class HitboxStatsPolicy
{
    public const double ChestHeightThreshold = 0.62;
    public const double LimbLegHeightThreshold = 0.50;
    public const double LimbUpperArmHeightThreshold = 0.64;
    public const double LimbThighHeightThreshold = 0.28;
    public const double BodyArmLateralThreshold = 0.18;
    public const double BodyArmHeightMin = 0.45;
    public const double BodyArmHeightMax = 0.85;
    public const double BodyUpperArmHeightThreshold = 0.60;

    private const int MaxNameScanLength = 256;

    public const string CoarseHead = "head";
    public const string CoarseBody = "body";
    public const string CoarseLimb = "limb";

    public const string FineHead = "head";
    public const string FineChest = "chest";
    public const string FineStomach = "stomach";
    public const string FineLeftUpperArm = "left_upper_arm";
    public const string FineLeftForearm = "left_forearm";
    public const string FineRightUpperArm = "right_upper_arm";
    public const string FineRightForearm = "right_forearm";
    public const string FineLeftThigh = "left_thigh";
    public const string FineLeftCalf = "left_calf";
    public const string FineRightThigh = "right_thigh";
    public const string FineRightCalf = "right_calf";
    public const string FineUnknown = "unknown";

    public const string SourceName = "name";
    public const string SourceGeometry = "geometry";
    public const string SourceNative = "native";

    public static readonly string[] AllCoarseZones =
    {
        CoarseHead,
        CoarseBody,
        CoarseLimb,
    };

    public static readonly string[] AllFineZones =
    {
        FineHead,
        FineChest,
        FineStomach,
        FineLeftUpperArm,
        FineLeftForearm,
        FineRightUpperArm,
        FineRightForearm,
        FineLeftThigh,
        FineLeftCalf,
        FineRightThigh,
        FineRightCalf,
        FineUnknown,
    };

    private enum NameZoneClass
    {
        Head,
        Chest,
        Stomach,
        UpperArm,
        Forearm,
        Thigh,
        Calf,
    }

    private enum NameSide
    {
        Left,
        Right,
    }

    private static readonly Dictionary<string, NameZoneClass> WordZones = BuildWordZones();

    private static Dictionary<string, NameZoneClass> BuildWordZones()
    {
        var map = new Dictionary<string, NameZoneClass>(StringComparer.Ordinal);

        void Add(NameZoneClass zone, params string[] words)
        {
            foreach (string w in words)
                map[w] = zone;
        }

        Add(NameZoneClass.Head, "head", "skull", "neck", "cranium", "face");
        Add(NameZoneClass.Chest, "chest", "upperchest", "torso", "ribs", "rib", "ribcage", "upperbody", "thorax", "pectoral");
        Add(NameZoneClass.Stomach, "stomach", "belly", "abdomen", "abdominal", "hips", "hip", "pelvis", "pelvic", "lowerbody", "waist", "groin", "gut");
        Add(NameZoneClass.Forearm, "forearm", "lowerarm", "hand", "hands", "wrist", "elbow");
        Add(NameZoneClass.UpperArm, "arm", "arms", "upperarm", "shoulder", "bicep", "clavicle");
        Add(NameZoneClass.Thigh, "thigh", "upperleg", "upleg");
        Add(NameZoneClass.Calf, "calf", "shin", "lowerleg", "foot", "feet", "ankle", "knee", "leg", "legs");
        return map;
    }

    public static string CoarseToString(HitboxCoarse coarse)
    {
        switch (coarse)
        {
            case HitboxCoarse.Head: return CoarseHead;
            case HitboxCoarse.Limb: return CoarseLimb;
            default: return CoarseBody;
        }
    }

    public static bool IsCanonicalFineZone(string? fineZone)
    {
        if (fineZone == null || fineZone == FineUnknown)
            return false;
        return Array.IndexOf(AllFineZones, fineZone) >= 0;
    }

    public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>排除非人类载具角色（如 15.0 DrivableChaosCar）与全部 Scp* 角色（含 15.0 Scp953）。</summary>
    public static bool IsExcludedVictimRole(string? roleCode)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
            return false;
        string trimmed = roleCode!.Trim();
        if (string.Equals(trimmed, "DrivableChaosCar", StringComparison.OrdinalIgnoreCase))
            return true;
        return trimmed.Length > 3 &&
               trimmed.StartsWith("Scp", StringComparison.OrdinalIgnoreCase);
    }

    public static List<string> TokenizeName(string? name)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(name))
            return tokens;

        string s = name!;
        int limit = Math.Min(s.Length, MaxNameScanLength);
        int start = -1;

        for (int i = 0; i < limit; i++)
        {
            char c = s[i];
            if (!char.IsLetterOrDigit(c))
            {
                if (start >= 0)
                {
                    tokens.Add(s.Substring(start, i - start).ToLowerInvariant());
                    start = -1;
                }
                continue;
            }

            if (start < 0)
            {
                start = i;
                continue;
            }

            char prev = s[i - 1];
            bool split =
                (char.IsLetter(prev) && char.IsDigit(c)) ||
                (char.IsDigit(prev) && char.IsLetter(c)) ||
                (char.IsLower(prev) && char.IsUpper(c)) ||
                (char.IsUpper(prev) && char.IsUpper(c) && i + 1 < limit && char.IsLower(s[i + 1]));

            if (split)
            {
                tokens.Add(s.Substring(start, i - start).ToLowerInvariant());
                start = i;
            }
        }

        if (start >= 0)
            tokens.Add(s.Substring(start, limit - start).ToLowerInvariant());

        return tokens;
    }

    public static HitboxClassification Classify(HitboxCoarse nativeCoarse, HitboxFineHint? hint)
    {
        if (nativeCoarse != HitboxCoarse.Body &&
            nativeCoarse != HitboxCoarse.Limb &&
            nativeCoarse != HitboxCoarse.Head)
        {
            return new HitboxClassification(HitboxCoarse.Body, null, SourceNative);
        }

        if (hint == null)
            return new HitboxClassification(nativeCoarse, null, SourceNative);

        ParseNameHints(hint.HitboxName, out NameZoneClass? nameZone, out NameSide? nameSide);
        NameSide? lateralSide = DeriveSideFromLateral(hint.LateralMeters);

        if (nativeCoarse == HitboxCoarse.Head)
        {
            return nameZone == NameZoneClass.Head
                ? new HitboxClassification(HitboxCoarse.Head, FineHead, SourceName)
                : new HitboxClassification(HitboxCoarse.Head, FineHead, SourceNative);
        }

        if (nameZone.HasValue)
        {
            switch (nameZone.Value)
            {
                case NameZoneClass.Head:
                    return new HitboxClassification(nativeCoarse, FineHead, SourceName);
                case NameZoneClass.Chest:
                    return new HitboxClassification(nativeCoarse, FineChest, SourceName);
                case NameZoneClass.Stomach:
                    return new HitboxClassification(nativeCoarse, FineStomach, SourceName);
                default:
                    if (nameSide.HasValue)
                        return new HitboxClassification(nativeCoarse, CombineLimb(nameSide.Value, nameZone.Value), SourceName);
                    if (lateralSide.HasValue)
                        return new HitboxClassification(nativeCoarse, CombineLimb(lateralSide.Value, nameZone.Value), SourceGeometry);
                    return new HitboxClassification(nativeCoarse, null, SourceNative);
            }
        }

        if (!IsFinite(hint.HeightRatio))
            return new HitboxClassification(nativeCoarse, null, SourceNative);

        double h = hint.HeightRatio;

        if (nativeCoarse == HitboxCoarse.Body)
        {
            if (lateralSide.HasValue &&
                Math.Abs(hint.LateralMeters) >= BodyArmLateralThreshold &&
                h >= BodyArmHeightMin && h <= BodyArmHeightMax)
            {
                NameZoneClass arm = h >= BodyUpperArmHeightThreshold ? NameZoneClass.UpperArm : NameZoneClass.Forearm;
                return new HitboxClassification(HitboxCoarse.Body, CombineLimb(lateralSide.Value, arm), SourceGeometry);
            }

            string zone = h >= ChestHeightThreshold ? FineChest : FineStomach;
            return new HitboxClassification(HitboxCoarse.Body, zone, SourceGeometry);
        }

        if (!lateralSide.HasValue)
            return new HitboxClassification(HitboxCoarse.Limb, null, SourceNative);

        NameZoneClass limbZone;
        if (h >= LimbLegHeightThreshold)
            limbZone = h >= LimbUpperArmHeightThreshold ? NameZoneClass.UpperArm : NameZoneClass.Forearm;
        else
            limbZone = h >= LimbThighHeightThreshold ? NameZoneClass.Thigh : NameZoneClass.Calf;
        return new HitboxClassification(HitboxCoarse.Limb, CombineLimb(lateralSide.Value, limbZone), SourceGeometry);
    }

    private static NameSide? DeriveSideFromLateral(double lateralMeters)
    {
        if (!IsFinite(lateralMeters))
            return null;
        return lateralMeters >= 0.0 ? NameSide.Right : NameSide.Left;
    }

    private static string CombineLimb(NameSide side, NameZoneClass limbClass)
    {
        bool left = side == NameSide.Left;
        switch (limbClass)
        {
            case NameZoneClass.UpperArm: return left ? FineLeftUpperArm : FineRightUpperArm;
            case NameZoneClass.Forearm: return left ? FineLeftForearm : FineRightForearm;
            case NameZoneClass.Thigh: return left ? FineLeftThigh : FineRightThigh;
            default: return left ? FineLeftCalf : FineRightCalf;
        }
    }

    private static bool TryClassifyWord(string word, out NameZoneClass zone) => WordZones.TryGetValue(word, out zone);

    private static void ParseNameHints(string? hitboxName, out NameZoneClass? zoneClass, out NameSide? side)
    {
        zoneClass = null;
        side = null;

        List<string> tokens = TokenizeName(hitboxName);
        if (tokens.Count == 0)
            return;

        bool[] consumedZone = new bool[tokens.Count];
        NameZoneClass? foundZone = null;
        bool zoneAmbiguous = false;
        bool hasLeft = false;
        bool hasRight = false;

        void RecordZone(NameZoneClass z)
        {
            if (zoneAmbiguous) return;
            if (!foundZone.HasValue)
            {
                foundZone = z;
            }
            else if (foundZone.Value != z)
            {
                zoneAmbiguous = true;
                foundZone = null;
            }
        }

        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            string a = tokens[i];
            string b = tokens[i + 1];
            NameZoneClass? pair = null;

            if (a == "upper" && (b == "body" || b == "torso" || b == "chest" || b == "spine"))
                pair = NameZoneClass.Chest;
            else if (a == "lower" && (b == "body" || b == "torso" || b == "spine"))
                pair = NameZoneClass.Stomach;
            else if ((a == "fore" || a == "lower") && (b == "arm" || b == "arms"))
                pair = NameZoneClass.Forearm;
            else if (a == "upper" && (b == "arm" || b == "arms"))
                pair = NameZoneClass.UpperArm;
            else if ((a == "upper" || a == "up") && (b == "leg" || b == "legs"))
                pair = NameZoneClass.Thigh;
            else if (a == "lower" && (b == "leg" || b == "legs"))
                pair = NameZoneClass.Calf;

            if (pair.HasValue)
            {
                RecordZone(pair.Value);
                consumedZone[i] = true;
                consumedZone[i + 1] = true;
                i++;
            }
        }

        for (int i = 0; i < tokens.Count; i++)
        {
            string t = tokens[i];

            if (t == "left" || t == "l")
            {
                hasLeft = true;
                continue;
            }
            if (t == "right" || t == "r")
            {
                hasRight = true;
                continue;
            }

            if (consumedZone[i])
                continue;

            if (t == "spine")
            {
                bool upperSpine = false;
                if (i + 1 < tokens.Count && int.TryParse(tokens[i + 1], out int spineIndex) && spineIndex >= 2)
                    upperSpine = true;
                RecordZone(upperSpine ? NameZoneClass.Chest : NameZoneClass.Stomach);
                continue;
            }

            if (t.Length > 4 && t.StartsWith("left", StringComparison.Ordinal) && TryClassifyWord(t.Substring(4), out NameZoneClass leftZone))
            {
                hasLeft = true;
                RecordZone(leftZone);
                continue;
            }
            if (t.Length > 5 && t.StartsWith("right", StringComparison.Ordinal) && TryClassifyWord(t.Substring(5), out NameZoneClass rightZone))
            {
                hasRight = true;
                RecordZone(rightZone);
                continue;
            }

            if (TryClassifyWord(t, out NameZoneClass z))
                RecordZone(z);
        }

        zoneClass = zoneAmbiguous ? null : foundZone;
        if (hasLeft && !hasRight)
            side = NameSide.Left;
        else if (hasRight && !hasLeft)
            side = NameSide.Right;
    }
}
