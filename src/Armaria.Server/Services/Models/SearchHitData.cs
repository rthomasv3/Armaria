using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// One library search result: a book, an author or a series.
public sealed class SearchHitData
{
    public SearchHitKind Kind { get; set; }
    public long Id { get; set; }
    // The book's title, or the author's or series' name.
    public string Name { get; set; }

    // Where the match is, in the original text of MatchField, for highlighting.
    public SearchMatchField MatchField { get; set; }
    public int MatchStart { get; set; }
    public int MatchLength { get; set; }

    // Books: the summary (cover, authors), and the subtitle when the match is in it.
    public BookSummaryData Book { get; set; }
    public string Subtitle { get; set; }

    // Authors: the sort name when the match is in it.
    public string SortName { get; set; }

    // Authors and series: books the user can see. Series: who wrote them, most books first.
    public int BookCount { get; set; }
    public List<PersonRefData> Authors { get; } = new List<PersonRefData>();
}
