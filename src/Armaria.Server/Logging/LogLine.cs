using System;
using System.Globalization;
using System.Text;

namespace Armaria.Server.Logging;

// [2026-11-27 15:15:03.123 -06:00] [info] message
// Local time (TZ) with its offset, so lines stay unambiguous across DST changes. An
// exception's full text goes on the lines after its message.
public static class LogLine
{
    public static string Format(DateTimeOffset timestamp, LogSeverity severity, string message, Exception exception)
    {
        StringBuilder builder = new StringBuilder(64 + (message?.Length ?? 0));
        builder.Append('[');
        builder.Append(timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
        builder.Append("] [");
        builder.Append(Name(severity));
        builder.Append("] ");
        builder.Append(message);
        if (exception != null)
        {
            builder.Append('\n');
            builder.Append(exception.ToString());
        }
        builder.Append('\n');
        return builder.ToString();
    }

    public static string Name(LogSeverity severity)
    {
        string name = severity switch
        {
            LogSeverity.Debug => "debug",
            LogSeverity.Warn => "warn",
            LogSeverity.Error => "error",
            LogSeverity.Setup => "setup",
            _ => "info",
        };
        return name;
    }

    // A minimum level: "debug", "info", "warn" or "error" (any case); null for anything
    // else, "setup" included.
    public static LogSeverity? Parse(string name)
    {
        LogSeverity? severity = (name ?? "").Trim().ToLowerInvariant() switch
        {
            "debug" => LogSeverity.Debug,
            "info" => LogSeverity.Info,
            "warn" => LogSeverity.Warn,
            "error" => LogSeverity.Error,
            _ => null,
        };
        return severity;
    }
}
