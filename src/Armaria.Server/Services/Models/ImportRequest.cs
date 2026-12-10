using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// Where an imported file goes. The caller (scanner, upload) decides the grouping.
public sealed class ImportRequest
{
    public LibraryData Library { get; set; }
    // Relative to the library root, '/'-separated; must stay inside the root.
    public string RelativePath { get; set; }

    // Set: add the file as another format of this edition (its metadata is left alone).
    // Null: create a new edition, on ExistingBookId or else on a new book.
    public long? ExistingEditionId { get; set; }
    // Set (and ExistingEditionId null): a new edition, named EditionName, on this book; the
    // file's metadata fills the edition but leaves the book alone. Null: a new book.
    public long? ExistingBookId { get; set; }
    public string EditionName { get; set; } = "Standard";
    // Null = shared.
    public long? PrivateToUserId { get; set; }
    // Comics libraries, new books only: the series, series edition and numbers the naming
    // convention gives. Null in Books libraries.
    public ComicPlacementData Comic { get; set; }
    // New books only: the title, authors and series to use in place of the file's own.
    // Null (every scan): the file's own.
    public ImportDetails Details { get; set; }
    // Who added the file from the app; null for a file a scan found.
    public long? UploadedByUserId { get; set; }
}
