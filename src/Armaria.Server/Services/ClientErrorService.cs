using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Each report becomes one warning:
//   Web app error from "robert" on "Safari on iPad" (1.2.1, /books/10/read, 1032x1376, installed app, uncaught error): TypeError: ...
//       close@https://.../BookReader-abc.js:1:234
// Everything in a report comes from a browser, so it's cut to size and put on lines that
// can't be taken for the log's own: the first line starts with the server's words, and
// every stack line is indented.
public sealed class ClientErrorService : IClientErrorService
{
    // A user's reports within a minute; the rest are dropped (a page stuck in a loop).
    public const int ReportsPerMinute = 30;
    public const int MaxMessageLength = 500;
    public const int MaxStackLines = 30;
    public const int MaxStackLineLength = 300;
    public const int MaxDetailLength = 120;

    private const long WindowMs = 60_000;
    private const int MaxUsers = 1000;
    // A report older than this says when it happened; older than a month, or from a clock
    // ahead of the server's, the time isn't believed.
    private const long HeldMs = 60_000;
    private const long MaxAgeMs = 30L * 24 * 60 * 60 * 1000;

    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly object _lock = new object();
    private readonly Dictionary<long, Window> _windows = new Dictionary<long, Window>();

    public ClientErrorService(ILogService log, TimeProvider time)
    {
        _log = log;
        _time = time;
    }

    public ClientErrorStatus Report(UserData user, DeviceData device, ClientErrorReport report)
    {
        ClientErrorStatus status;
        string message = OneLine(report.Message, MaxMessageLength);
        if (message.Length == 0)
        {
            status = ClientErrorStatus.Empty;
        }
        else
        {
            long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
            int count = Count(user.Id, now);
            if (count > ReportsPerMinute)
            {
                status = ClientErrorStatus.TooMany;
                // Said once, by the first one dropped.
                if (count == ReportsPerMinute + 1)
                {
                    _log.Warn($"More web app errors from \"{user.Username}\" within a minute are dropped");
                }
            }
            else
            {
                status = ClientErrorStatus.Logged;
                _log.Warn(Format(user, device, report, message, now));
            }
        }
        return status;
    }

    // How many reports this user has sent in the current minute, this one included.
    private int Count(long userId, long now)
    {
        int count;
        lock (_lock)
        {
            if (_windows.Count > MaxUsers)
            {
                _windows.Clear();
            }
            if (!_windows.TryGetValue(userId, out Window window) || now - window.StartedAt >= WindowMs)
            {
                window = new Window { StartedAt = now };
                _windows[userId] = window;
            }
            window.Count++;
            count = window.Count;
        }
        return count;
    }

    private string Format(UserData user, DeviceData device, ClientErrorReport report, string message, long now)
    {
        StringBuilder text = new StringBuilder();
        text.Append("Web app error from \"").Append(user.Username).Append("\" on \"").Append(device.Name).Append('"');

        List<string> details = new List<string>();
        AddDetail(details, report.Version);
        AddDetail(details, report.Page);
        AddDetail(details, report.Screen);
        if (report.Installed)
        {
            details.Add("installed app");
        }
        AddDetail(details, report.Source);
        if (report.At is long at && now - at > HeldMs && now - at < MaxAgeMs)
        {
            DateTimeOffset when = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(at), _time.LocalTimeZone);
            details.Add("at " + when.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
        }
        if (details.Count > 0)
        {
            text.Append(" (").Append(string.Join(", ", details)).Append(')');
        }
        text.Append(": ").Append(message);

        int lines = 0;
        foreach (string raw in (report.Stack ?? "").Split('\n'))
        {
            string line = OneLine(raw, MaxStackLineLength);
            if (line.Length > 0 && lines < MaxStackLines)
            {
                text.Append("\n    ").Append(line);
                lines++;
            }
        }
        return text.ToString();
    }

    private static void AddDetail(List<string> details, string value)
    {
        string detail = OneLine(value, MaxDetailLength);
        if (detail.Length > 0)
        {
            details.Add(detail);
        }
    }

    // The text on one line, at most `max` characters: control characters and line breaks of
    // every kind become spaces, runs of spaces one.
    internal static string OneLine(string value, int max)
    {
        StringBuilder text = new StringBuilder();
        bool space = false;
        foreach (char c in value ?? "")
        {
            bool blank = char.IsControl(c) || char.IsWhiteSpace(c);
            if (blank)
            {
                space = text.Length > 0;
            }
            else if (text.Length < max)
            {
                if (space)
                {
                    text.Append(' ');
                    space = false;
                }
                text.Append(c);
            }
        }
        if (text.Length > max)
        {
            text.Length = max;
        }
        return text.ToString();
    }

    private sealed class Window
    {
        public long StartedAt { get; set; }
        public int Count { get; set; }
    }
}
