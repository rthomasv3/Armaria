using System.Collections.Generic;

namespace Armaria.Server.Scanning.Models;

public sealed class WalkResult
{
    public WalkStatus Status { get; set; }
    // For Failed: what went wrong, for the log.
    public string Error { get; set; }
    // Book and unsupported files, sorted by path. Empty unless Complete.
    public List<FoundFile> Files { get; set; } = new List<FoundFile>();
}
