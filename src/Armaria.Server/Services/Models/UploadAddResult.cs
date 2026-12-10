using Armaria.Server.Storage;

namespace Armaria.Server.Services.Models;

public sealed class UploadAddResult
{
    public UploadAddStatus Status { get; set; }
    // The plan that was (or wasn't) carried out.
    public UploadPreview Preview { get; set; }
    // Set when Added: the book the file is now part of, and where the file is.
    public long BookId { get; set; }
    public long EditionId { get; set; }
    public string Title { get; set; }
    public string RelativePath { get; set; }
    // Set when NotWritable.
    public WriteProblem Problem { get; set; }
}
