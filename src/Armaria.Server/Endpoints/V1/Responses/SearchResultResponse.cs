using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One search result: kind "book" (opens /books/{id}), "author" (/authors/{id}) or
// "series" (/series/{id}).
[GaldrJsonSerializable]
public sealed class SearchResultResponse
{
    public string Kind { get; set; }
    public long Id { get; set; }
    // The book's title, or the author's or series' name.
    public string Name { get; set; }
    // The match, for highlighting: in "name", "subtitle" (books) or "sortName" (authors),
    // as a start and length in that text's characters.
    public string MatchField { get; set; }
    public int MatchStart { get; set; }
    public int MatchLength { get; set; }
    // Books: the subtitle when the match is in it; the 300 px cover; the authors.
    public string Subtitle { get; set; }
    public string CoverUrl { get; set; }
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    // Authors: the sort name when the match is in it.
    public string SortName { get; set; }
    // Authors and series: how many of their books the user can see.
    public int? BookCount { get; set; }
    // Books and series: who wrote them (series: most books first).
    public List<string> Authors { get; set; }
}
