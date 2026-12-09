using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Armaria.Server.Logging;

namespace Armaria.Server;

public sealed class ServerConfig
{
    public const int DefaultLogRetentionDays = 30;
    public const int DefaultScanIntervalMinutes = 60;

    // Where the database, covers and logs live. Must be local disk.
    public string DataDirectory { get; set; }

    public string DatabasePath => Path.Combine(DataDirectory, "armaria.db");

    // Cover images: <public id>.jpg, -600.jpg and -300.jpg.
    public string CoversDirectory => Path.Combine(DataDirectory, "covers");

    // One file per day: armaria-2026-11-27.log.
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    // ARMARIA_SETUP_CODE: the code the first-run setup page asks for. When unset, the
    // server generates one on each start and logs it, until an admin exists.
    public string SetupCode { get; set; }

    // ARMARIA_LOG_LEVEL: debug, info (default), warn or error.
    public LogSeverity LogLevel { get; set; } = LogSeverity.Info;

    // ARMARIA_LOG_RETENTION_DAYS: daily log files older than this are deleted.
    public int LogRetentionDays { get; set; } = DefaultLogRetentionDays;

    // ARMARIA_SCAN_INTERVAL: minutes between scheduled scans of every library; 0 = off.
    public int ScanIntervalMinutes { get; set; } = DefaultScanIntervalMinutes;

    // ARMARIA_CONTACT_EMAIL: the server operator's email, sent in the User-Agent so Open
    // Library allows 3 requests a second instead of 1. Null when unset (anonymous).
    public string ContactEmail { get; set; }

    // ARMARIA_UPDATE_CHECK: on (default) or off. On, the server asks GitHub once a day
    // whether a newer release of Armaria is out, and tells admins in Settings -> About.
    // true / false, yes / no and 1 / 0 mean the same: an unquoted off in a compose file
    // reaches the server as "false" or "False" with some compose tools.
    public bool UpdateCheck { get; set; } = true;

    // The reader's dictionary (WordNet 3.1), read-only, shipped beside the server binary.
    public string DictionaryPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "Dictionary", "wordnet.sqlite");

    // The third-party notices Settings -> About shows, shipped beside the server binary.
    public string NoticesPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

    // Settings that were set but invalid (and fell back to their defaults), for logging
    // once the log exists.
    public List<string> Warnings { get; } = new List<string>();

    public static ServerConfig FromEnvironment()
    {
        return FromVariables(Environment.GetEnvironmentVariable);
    }

    // ARMARIA_DATA_DIR overrides; otherwise /data in a container (the documented volume)
    // and ./dev-data when run directly during development.
    public static ServerConfig FromVariables(Func<string, string> variable)
    {
        string dataDirectory = variable("ARMARIA_DATA_DIR");
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            bool inContainer = variable("DOTNET_RUNNING_IN_CONTAINER") == "true";
            dataDirectory = inContainer ? "/data" : Path.Combine(Directory.GetCurrentDirectory(), "dev-data");
        }

        ServerConfig config = new ServerConfig
        {
            DataDirectory = Path.GetFullPath(dataDirectory),
            SetupCode = variable("ARMARIA_SETUP_CODE"),
        };

        string level = variable("ARMARIA_LOG_LEVEL");
        if (!string.IsNullOrWhiteSpace(level))
        {
            LogSeverity? parsed = LogLine.Parse(level);
            if (parsed == null)
            {
                config.Warnings.Add($"ARMARIA_LOG_LEVEL \"{level}\" isn't debug, info, warn or error; using info.");
            }
            else
            {
                config.LogLevel = parsed.Value;
            }
        }

        string retention = variable("ARMARIA_LOG_RETENTION_DAYS");
        if (!string.IsNullOrWhiteSpace(retention))
        {
            if (int.TryParse(retention.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int days) && days >= 1)
            {
                config.LogRetentionDays = days;
            }
            else
            {
                config.Warnings.Add($"ARMARIA_LOG_RETENTION_DAYS \"{retention}\" isn't a whole number of days (1 or more); using {DefaultLogRetentionDays}.");
            }
        }

        string interval = variable("ARMARIA_SCAN_INTERVAL");
        if (!string.IsNullOrWhiteSpace(interval))
        {
            if (int.TryParse(interval.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
            {
                config.ScanIntervalMinutes = minutes;
            }
            else
            {
                config.Warnings.Add($"ARMARIA_SCAN_INTERVAL \"{interval}\" isn't a whole number of minutes (0 turns scheduled scans off); using {DefaultScanIntervalMinutes}.");
            }
        }

        string email = variable("ARMARIA_CONTACT_EMAIL");
        if (!string.IsNullOrWhiteSpace(email))
        {
            string trimmed = email.Trim();
            if (IsUsableEmail(trimmed))
            {
                config.ContactEmail = trimmed;
            }
            else
            {
                config.Warnings.Add("ARMARIA_CONTACT_EMAIL doesn't look like an email address; metadata lookups stay anonymous (1 request a second).");
            }
        }

        string updateCheck = variable("ARMARIA_UPDATE_CHECK");
        if (!string.IsNullOrWhiteSpace(updateCheck))
        {
            string choice = updateCheck.Trim().ToLowerInvariant();
            bool on = choice == "on" || choice == "true" || choice == "yes" || choice == "1";
            if (on || choice == "off" || choice == "false" || choice == "no" || choice == "0")
            {
                config.UpdateCheck = on;
            }
            else
            {
                config.Warnings.Add($"ARMARIA_UPDATE_CHECK \"{updateCheck}\" isn't on or off; using on.");
            }
        }

        return config;
    }

    // Loose on purpose: one @ with something either side, and nothing that could break the
    // User-Agent header it's sent in (spaces, control characters, parentheses).
    private static bool IsUsableEmail(string email)
    {
        int at = email.IndexOf('@');
        bool usable = email.Length <= 254 && at > 0 && at < email.Length - 1 && email.IndexOf('@', at + 1) < 0;
        foreach (char c in email)
        {
            if (c <= ' ' || c >= (char)127 || c == '(' || c == ')' || c == '\\')
            {
                usable = false;
            }
        }
        return usable;
    }
}
