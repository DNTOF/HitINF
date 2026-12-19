// Copyright (C) 2026 DNT_OF
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using HitINF.Bridge;

namespace HitINF;

public enum Hitbox11LogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
    None = 4,
}

public interface IHitbox11LogSink
{
    void Debug(string message);
    void Info(string message);
    void Warn(string message);
    void Error(string message);
}

/// <summary>
/// HitINF 独立日志门面：支持日志级别门控、控制字符转义与单元测试 sink 注入。
/// </summary>
public static class Hitbox11Log
{
    private static readonly object Gate = new object();
    private static IHitbox11LogSink? _sink;
    private static Hitbox11LogLevel _minLevel = Hitbox11LogLevel.Info;

    public static Hitbox11LogLevel MinLevel
    {
        get
        {
            lock (Gate)
                return _minLevel;
        }
    }

    public static void Configure(string? levelText, bool debugFlag)
    {
        Hitbox11LogLevel parsed = ParseLevel(levelText, debugFlag);
        lock (Gate)
            _minLevel = parsed;
    }

    public static void SetSink(IHitbox11LogSink? sink)
    {
        lock (Gate)
            _sink = sink;
    }

    public static Hitbox11LogLevel ParseLevel(string? levelText, bool debugFlag)
    {
        if (debugFlag)
            return Hitbox11LogLevel.Debug;
        if (string.IsNullOrWhiteSpace(levelText))
            return Hitbox11LogLevel.Info;

        switch (levelText!.Trim().ToLowerInvariant())
        {
            case "debug":
            case "verbose":
            case "trace":
                return Hitbox11LogLevel.Debug;
            case "info":
            case "information":
                return Hitbox11LogLevel.Info;
            case "warn":
            case "warning":
                return Hitbox11LogLevel.Warn;
            case "error":
            case "err":
                return Hitbox11LogLevel.Error;
            case "none":
            case "off":
                return Hitbox11LogLevel.None;
            default:
                return Hitbox11LogLevel.Info;
        }
    }

    public static void Debug(string message)
    {
        IHitbox11LogSink? sink;
        lock (Gate)
        {
            if (_minLevel > Hitbox11LogLevel.Debug) return;
            sink = _sink;
        }
        sink?.Debug(SanitizeLine(message));
    }

    public static void Info(string message)
    {
        IHitbox11LogSink? sink;
        lock (Gate)
        {
            if (_minLevel > Hitbox11LogLevel.Info) return;
            sink = _sink;
        }
        sink?.Info(SanitizeLine(message));
    }

    public static void Warn(string message)
    {
        IHitbox11LogSink? sink;
        lock (Gate)
        {
            if (_minLevel > Hitbox11LogLevel.Warn) return;
            sink = _sink;
        }
        sink?.Warn(SanitizeLine(message));
    }

    public static void Error(string message)
    {
        IHitbox11LogSink? sink;
        lock (Gate)
        {
            if (_minLevel > Hitbox11LogLevel.Error) return;
            sink = _sink;
        }
        sink?.Error(SanitizeLine(message));
    }

    public static IBridgeLogger AsBridgeLogger() => HitboxBridgeLogger.Instance;

    internal static string SanitizeLine(string? message)
    {
        if (string.IsNullOrEmpty(message))
            return "";

        string s = message!;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r') sb.Append("\\r");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\t') sb.Append("\\t");
            else if (c == '\0') sb.Append("\\0");
            else if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
                sb.Append("\\u").Append(((int)c).ToString("X4"));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private sealed class HitboxBridgeLogger : IBridgeLogger
    {
        public static readonly HitboxBridgeLogger Instance = new HitboxBridgeLogger();
        private HitboxBridgeLogger() { }

        public void Info(string message) => Hitbox11Log.Info(message);
        public void Warn(string message) => Hitbox11Log.Warn(message);
        public void Error(string message) => Hitbox11Log.Error(message);
    }
}
