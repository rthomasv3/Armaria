using Armaria.Server.Storage;

namespace Armaria.Server.Services.Models;

// Whether files can be added to a library's folder right now.
public sealed class UploadCheck
{
    // False when there's no such library.
    public bool Found { get; set; }
    public bool Writable { get; set; }
    // Why not, when it isn't writable.
    public WriteProblem Problem { get; set; }
    // The system's own words for it, for the log.
    public string Detail { get; set; }
}
