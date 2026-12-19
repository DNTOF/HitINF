// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Concurrent;

namespace HitINF.Services;

/// <summary>
/// HitINF 独立双语本地化与稳定错误码推断（零 SLDataAPI 依赖）。
/// </summary>
public static class Hitbox11Localization
{
    public const string ChineseSimplified = "zh-CN";
    public const string English = "en";
    public const string DefaultLanguage = ChineseSimplified;

    public const string CodeInvalidArgument = "invalid_argument";
    public const string CodeBadRequest = "bad_request";
    public const string CodeNotFound = "not_found";
    public const string CodeInternalError = "internal_error";
    public const string CodeOperationFailed = "operation_failed";

    private const int TranslationCacheLimit = 1024;
    private static readonly ConcurrentDictionary<string, string> EnglishToChinese =
        new(StringComparer.Ordinal);

    private static volatile string _language = DefaultLanguage;

    public static string Language => _language;
    public static bool IsEnglish => string.Equals(_language, English, StringComparison.Ordinal);

    public static bool SetLanguage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _language = DefaultLanguage;
            return true;
        }

        string v = value!.Trim();
        if (string.Equals(v, ChineseSimplified, StringComparison.OrdinalIgnoreCase))
        {
            _language = ChineseSimplified;
            return true;
        }
        if (string.Equals(v, English, StringComparison.OrdinalIgnoreCase))
        {
            _language = English;
            return true;
        }

        _language = DefaultLanguage;
        return false;
    }

    public static string T(string zh, string en)
    {
        if (!IsEnglish) return zh;
        if (!string.Equals(zh, en, StringComparison.Ordinal))
        {
            if (EnglishToChinese.Count >= TranslationCacheLimit)
                EnglishToChinese.Clear();
            EnglishToChinese[en] = zh;
        }
        return en;
    }

    public static string F(string zh, string en, params object?[] args)
    {
        if (!IsEnglish) return string.Format(zh, args);
        string enText = string.Format(en, args);
        if (!string.Equals(zh, en, StringComparison.Ordinal))
        {
            if (EnglishToChinese.Count >= TranslationCacheLimit)
                EnglishToChinese.Clear();
            EnglishToChinese[enText] = string.Format(zh, args);
        }
        return enText;
    }

    public static string ErrorCodeFor(int status, string? message)
    {
        string m = message ?? "";
        if (IsEnglish && EnglishToChinese.TryGetValue(m, out string? zh))
            m = zh;

        if (Contains(m, "找不到", "未找到", "不存在", "not found")) return CodeNotFound;
        if (Contains(m, "内部错误", "internal error")) return CodeInternalError;
        if (Contains(m, "缺少", "missing", "无效", "invalid", "非法", "必须", "must be", "需要", "required"))
            return CodeInvalidArgument;
        if (Contains(m, "失败", "failed")) return CodeOperationFailed;

        return status switch
        {
            400 => CodeInvalidArgument,
            404 => CodeNotFound,
            500 => CodeInternalError,
            _ => CodeOperationFailed,
        };
    }

    private static bool Contains(string text, params string[] needles)
    {
        foreach (string n in needles)
        {
            if (text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }
}
