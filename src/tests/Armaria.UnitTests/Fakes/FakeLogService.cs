using System;
using System.Collections.Generic;
using Armaria.Server.Logging;
using Armaria.Server.Logging.Abstractions;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeLogService : ILogService
{
    public LogSeverity Minimum { get; set; } = LogSeverity.Debug;
    public List<(LogSeverity Severity, string Message, Exception Exception)> Entries { get; } =
        new List<(LogSeverity, string, Exception)>();
    public int FlushCount { get; private set; }

    public string LastMessage => Entries.Count == 0 ? null : Entries[Entries.Count - 1].Message;

    public bool IsEnabled(LogSeverity severity)
    {
        return severity >= Minimum;
    }

    public void Write(LogSeverity severity, string message, Exception exception = null)
    {
        if (IsEnabled(severity))
        {
            Entries.Add((severity, message, exception));
        }
    }

    public void Debug(string message)
    {
        Write(LogSeverity.Debug, message);
    }

    public void Info(string message)
    {
        Write(LogSeverity.Info, message);
    }

    public void Warn(string message, Exception exception = null)
    {
        Write(LogSeverity.Warn, message, exception);
    }

    public void Error(string message, Exception exception = null)
    {
        Write(LogSeverity.Error, message, exception);
    }

    public void Flush()
    {
        FlushCount++;
    }
}
