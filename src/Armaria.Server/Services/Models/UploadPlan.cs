using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// Where an upload would go with its fields as they are, and what the library makes of it:
// the one line the upload dialog shows, and everything Add needs to do it.
public sealed class UploadPlan
{
    public UploadOutcome Outcome { get; set; }
    // Which case this is, for the app: new-book, another-format, another-edition,
    // separate-book, new-series, new-in-series, one-shot, special (Add); needs-title,
    // needs-series, needs-number, needs-edition, name-taken, name-unusable (Ask);
    // duplicate, cant-add, loose-book, another-book (Stop).
    public string Code { get; set; }
    // The line itself ("Another format of Dune") and an optional second sentence.
    public string Title { get; set; }
    public string Detail { get; set; }
    // Where the file would be saved, relative to the library's folder. Null until the
    // fields can name it.
    public string RelativePath { get; set; }
    // An edition name would let this file be added (it's asked for, or was given).
    public bool NeedsEdition { get; set; }
    // The book it joins, or the one that already has this very file.
    public long? BookId { get; set; }
    public string BookTitle { get; set; }

    // For Add. Another format of this edition...
    public long? ExistingEditionId { get; set; }
    // ...or a new edition of this book; neither: a new book.
    public long? ExistingBookId { get; set; }
    public string EditionName { get; set; } = "Standard";
    // Comics: the series, series edition and numbers the file's path gives.
    public ComicPlacementData Comic { get; set; }
}
