using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// Everything one import writes, in one transaction: Book + Edition (a new book),
// ExistingBookId + Edition (a new edition of a book), or ExistingEditionId (another
// format for an edition that already exists).
public sealed class ImportData
{
    public StoredFileData StoredFile { get; set; }
    public List<StoredFileResourceData> Resources { get; } = new List<StoredFileResourceData>();
    public FileFormat Format { get; set; }

    public BookData Book { get; set; }
    public EditionData Edition { get; set; }
    // New editions only: the edition's cover, already written to disk. Null = no cover.
    public CoverData Cover { get; set; }
    public long? ExistingEditionId { get; set; }
    public long? ExistingBookId { get; set; }
    // New books in Comics libraries: their series edition and numbers. Null otherwise.
    public ComicPlacementData Comic { get; set; }

    // New books only. Contributors in display order.
    public List<ContributorData> Contributors { get; } = new List<ContributorData>();
    public List<SeriesEntryData> Series { get; } = new List<SeriesEntryData>();
    public List<string> Genres { get; } = new List<string>();
    public List<string> Tags { get; } = new List<string>();
}
