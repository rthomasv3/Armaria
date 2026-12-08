namespace Armaria.Server.Scanning.Models;

// A file the walk found, classified by its extension (the content decides the real
// format later).
public sealed class FoundFile
{
    // Relative to the library root, '/'-separated.
    public string RelativePath { get; set; }
    public long SizeBytes { get; set; }
    // Unix milliseconds UTC.
    public long ModifiedAt { get; set; }
    public FoundFileKind Kind { get; set; }
    // Why it can't be read; set for Unsupported.
    public string Problem { get; set; }

    public string Name => RelativePath.Substring(RelativePath.LastIndexOf('/') + 1);

    // "" for the library root.
    public string Folder => RelativePath.LastIndexOf('/') < 0 ? "" : RelativePath.Substring(0, RelativePath.LastIndexOf('/'));
}
