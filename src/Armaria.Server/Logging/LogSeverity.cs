namespace Armaria.Server.Logging;

// Ordered: a minimum level lets through itself and everything after it.
public enum LogSeverity
{
    Debug,
    Info,
    Warn,
    Error,
    // The first-run setup message, which says how to get in: above every minimum level,
    // so no ARMARIA_LOG_LEVEL hides it. Not a level the log can be set to.
    Setup,
}
