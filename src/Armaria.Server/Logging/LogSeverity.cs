namespace Armaria.Server.Logging;

// Ordered: a minimum level lets through itself and everything after it.
public enum LogSeverity
{
    Debug,
    Info,
    Warn,
    Error,
}
