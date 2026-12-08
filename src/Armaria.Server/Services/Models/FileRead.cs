using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Models;
using Armaria.Server.Storage;

namespace Armaria.Server.Services.Models;

// A file read and hashed, ready to import (or the reason it can't be). Split from the
// import itself so the scanner can check the hash for a move before importing.
public sealed class FileRead
{
    // Imported here means "readable, ready to import"; anything else is why it isn't.
    public ImportStatus Status { get; set; }
    public string Problem { get; set; }
    // Relative to the library root, '/'-separated.
    public string RelativePath { get; set; }
    public FileDetails Details { get; set; }
    // Also set for Protected, which still reports its title.
    public BookFileInfo Info { get; set; }
    // Only set when readable.
    public FileHashes Hashes { get; set; }
    // Set by IImportService.StoreCover: the embedded cover, already written to disk, after
    // which Info.Cover's bytes are let go. Null = not stored yet, or no usable cover.
    public CoverData StoredCover { get; set; }
    public bool CoverStored { get; set; }
}
