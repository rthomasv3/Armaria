using System.Collections.Generic;
using Armaria.Server.Storage;

namespace Armaria.Server.Services.Abstractions;

// The daily log files, for the admin Logs page.
public interface ILogFileService
{
    // Newest day first.
    List<FileDetails> ListLogFiles();

    // The full path of a log file, with everything logged so far written to it; null when
    // the name isn't a log file name (armaria-2026-11-27.log) or the file doesn't exist.
    string GetLogFile(string name);
}
