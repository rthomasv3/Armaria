using System.Collections.Generic;
using System.IO;
using Armaria.Server.Logging;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class LogFileService : ILogFileService
{
    private readonly string _directory;
    private readonly IFileSystem _files;
    private readonly ILogService _log;

    public LogFileService(ServerConfig config, IFileSystem files, ILogService log)
    {
        _directory = config.LogsDirectory;
        _files = files;
        _log = log;
    }

    public List<FileDetails> ListLogFiles()
    {
        List<FileDetails> logs = new List<FileDetails>();
        foreach (FileDetails file in _files.ListFiles(_directory))
        {
            if (LogFileNames.TryParse(file.Name, out _))
            {
                logs.Add(file);
            }
        }
        // The names sort by date.
        logs.Sort((a, b) => string.CompareOrdinal(b.Name, a.Name));
        return logs;
    }

    public string GetLogFile(string name)
    {
        string path = null;
        // Only exact log file names, so nothing outside the logs folder can be reached.
        if (LogFileNames.TryParse(name, out _))
        {
            string candidate = Path.Combine(_directory, name);
            if (_files.FileExists(candidate))
            {
                _log.Flush();
                path = candidate;
            }
        }
        return path;
    }
}
