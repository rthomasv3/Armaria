using System;
using Armaria.Server.Logging;

namespace Armaria.Server.Logging.Abstractions;

// The app's one log: the console (docker logs) and a file per day in /data/logs. Writes
// are queued and done on a background task, so callers never wait on disk.
// Never pass passwords, tokens, cookies, Authorization headers or device keys.
public interface ILogService
{
    // False when the level is below ARMARIA_LOG_LEVEL - check before building costly
    // debug messages.
    bool IsEnabled(LogSeverity severity);

    void Write(LogSeverity severity, string message, Exception exception = null);

    void Debug(string message);

    void Info(string message);

    void Warn(string message, Exception exception = null);

    void Error(string message, Exception exception = null);

    // Waits (up to a few seconds) until everything logged so far is written.
    void Flush();
}
