using System;
using System.Globalization;

namespace Armaria.Server.Logging;

// One file per local day: armaria-2026-11-27.log. Only names of exactly this shape are
// ever read, listed or deleted, which also keeps paths from the API inside /data/logs.
public static class LogFileNames
{
    private const string Prefix = "armaria-";
    private const string Suffix = ".log";
    private const string DateFormat = "yyyy-MM-dd";

    public static string For(DateOnly date)
    {
        return Prefix + date.ToString(DateFormat, CultureInfo.InvariantCulture) + Suffix;
    }

    public static bool TryParse(string name, out DateOnly date)
    {
        date = default;
        bool parsed = false;
        if (name != null
            && name.Length == Prefix.Length + DateFormat.Length + Suffix.Length
            && name.StartsWith(Prefix, StringComparison.Ordinal)
            && name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            string datePart = name.Substring(Prefix.Length, DateFormat.Length);
            parsed = DateOnly.TryParseExact(datePart, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }
        return parsed;
    }
}
