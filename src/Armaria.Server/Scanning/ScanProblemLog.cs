using System.Collections.Concurrent;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;

namespace Armaria.Server.Scanning;

// Files that can't be imported go to the log, not a table. This remembers what's been
// reported (by path, size and modified time), so each file logs one warning when first
// seen and again when it changes - not every scan - and isn't re-read meanwhile. A
// restart forgets everything, so each is logged once more.
public sealed class ScanProblemLog
{
    private readonly ConcurrentDictionary<(long LibraryId, string Path), (long Size, long ModifiedAt)> _reported =
        new ConcurrentDictionary<(long, string), (long, long)>();
    private readonly ILogService _log;

    public ScanProblemLog(ILogService log)
    {
        _log = log;
    }

    public bool IsReported(long libraryId, string path, long size, long modifiedAt)
    {
        return _reported.TryGetValue((libraryId, path), out (long Size, long ModifiedAt) seen)
            && seen.Size == size && seen.ModifiedAt == modifiedAt;
    }

    // Logs a warning unless this exact version of the file was already reported. True when
    // it logged.
    public bool Report(LibraryData library, string path, long size, long modifiedAt, string problem)
    {
        bool logged = false;
        if (!IsReported(library.Id, path, size, modifiedAt))
        {
            _reported[(library.Id, path)] = (size, modifiedAt);
            _log.Warn($"Can't import \"{path}\" in library \"{library.Name}\": {problem}");
            logged = true;
        }
        return logged;
    }

    // The file is fine now, or gone.
    public void Forget(long libraryId, string path)
    {
        _reported.TryRemove((libraryId, path), out _);
    }
}
