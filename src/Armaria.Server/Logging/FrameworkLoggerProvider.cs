using System;
using Microsoft.Extensions.Logging;
using Armaria.Server.Logging.Abstractions;

namespace Armaria.Server.Logging;

// Sends ASP.NET's own ILogger messages (Kestrel, unhandled request exceptions, startup)
// through the LogService, so everything shares one file and format. Our code uses
// ILogService directly. Framework messages are noisy at info (several lines per
// request), so only warn and up come through - except at debug, and except the host's
// "Now listening on…" lifetime messages.
public sealed class FrameworkLoggerProvider : ILoggerProvider
{
    private const string LifetimeCategory = "Microsoft.Hosting.Lifetime";

    private readonly ILogService _log;

    public FrameworkLoggerProvider(ILogService log)
    {
        _log = log;
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new FrameworkLogger(categoryName, _log);
    }

    public void Dispose()
    {
    }

    // Trace is never logged; Critical counts as error.
    public static LogSeverity? ToSeverity(LogLevel level)
    {
        LogSeverity? severity = level switch
        {
            LogLevel.Debug => LogSeverity.Debug,
            LogLevel.Information => LogSeverity.Info,
            LogLevel.Warning => LogSeverity.Warn,
            LogLevel.Error => LogSeverity.Error,
            LogLevel.Critical => LogSeverity.Error,
            _ => null,
        };
        return severity;
    }

    private sealed class FrameworkLogger : ILogger
    {
        private readonly string _category;
        private readonly ILogService _log;

        public FrameworkLogger(string category, ILogService log)
        {
            _category = category;
            _log = log;
        }

        public IDisposable BeginScope<TState>(TState state)
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            LogSeverity? severity = ToSeverity(logLevel);
            return severity != null
                && _log.IsEnabled(severity.Value)
                && (severity.Value >= LogSeverity.Warn || _log.IsEnabled(LogSeverity.Debug) || _category == LifetimeCategory);
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
            Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                _log.Write(ToSeverity(logLevel).Value, $"{_category}: {formatter(state, exception)}", exception);
            }
        }
    }
}
