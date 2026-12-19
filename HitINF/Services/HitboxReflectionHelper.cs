// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Reflection;

namespace HitINF.Services;

/// <summary>
/// Harmony 目标方法安全解析辅助（精确签名优先，次选唯一含可选尾参的非抽象重载，防误补丁与歧义）。
/// </summary>
public static class HitboxReflectionHelper
{
    public static MethodInfo? FindConcreteMethod(
        Type? type,
        string methodName,
        Type[]? exactParamTypes,
        Type[]? requiredPrefixParamTypes = null,
        bool? isStatic = null)
    {
        if (type == null || string.IsNullOrEmpty(methodName))
            return null;

        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                             (isStatic.HasValue
                                 ? (isStatic.Value ? BindingFlags.Static : BindingFlags.Instance)
                                 : (BindingFlags.Static | BindingFlags.Instance));

        try
        {
            if (exactParamTypes != null)
            {
                MethodInfo? exact = type.GetMethod(methodName, flags, null, exactParamTypes, null);
                if (exact != null && !exact.IsAbstract && (!isStatic.HasValue || exact.IsStatic == isStatic.Value))
                    return exact;
            }

            if (requiredPrefixParamTypes == null)
                return null;

            MethodInfo? matched = null;
            MethodInfo[] all = type.GetMethods(flags);
            for (int i = 0; i < all.Length; i++)
            {
                MethodInfo candidate = all[i];
                if (!string.Equals(candidate.Name, methodName, StringComparison.Ordinal))
                    continue;
                if (candidate.IsAbstract)
                    continue;
                if (isStatic.HasValue && candidate.IsStatic != isStatic.Value)
                    continue;

                ParameterInfo[] pars = candidate.GetParameters();
                if (pars.Length < requiredPrefixParamTypes.Length)
                    continue;

                bool ok = true;
                for (int p = 0; p < requiredPrefixParamTypes.Length; p++)
                {
                    if (pars[p].ParameterType != requiredPrefixParamTypes[p])
                    {
                        ok = false;
                        break;
                    }
                }
                if (!ok)
                    continue;

                for (int p = requiredPrefixParamTypes.Length; p < pars.Length; p++)
                {
                    if (!pars[p].IsOptional)
                    {
                        ok = false;
                        break;
                    }
                }
                if (!ok)
                    continue;

                if (matched != null)
                    return null;
                matched = candidate;
            }

            return matched;
        }
        catch
        {
            return null;
        }
    }
}
