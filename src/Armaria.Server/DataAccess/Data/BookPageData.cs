using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// One slice of a listing. Total counts every row (grouped, a book in two groups is two
// rows); it's only counted for the first slice (offset 0), null for the rest.
public sealed class BookPageData
{
    public int? Total { get; set; }
    public List<BookSummaryData> Books { get; } = new List<BookSummaryData>();
}
