#nullable enable
namespace Armaria.Server.Endpoints.V1.Requests;

// Query string for GET /api/books/v1 (a page of books) and, without offset/limit,
// GET /api/books/v1/groups. Every value is optional:
//   libraryId | authorId | seriesId   scope (none = every library)
//   q, genre, tag, includeMissing      filters
//   sort   title (default), author, published, added, series, read (when this user last
//          read it; never-read books last)
//   order  asc (default), desc
//   group  none (default), series, author, genre
//   offset (default 0), limit (default 100, at most 500); the total comes with offset 0 only
//   ids    comma-separated book ids (at most 500): just those books, in that order, and
//          every other value is ignored (cards a live-updates hint named)
public sealed class ListBooksRequest
{
    public long? LibraryId { get; set; }
    public long? AuthorId { get; set; }
    public long? SeriesId { get; set; }
    public string? Q { get; set; }
    public string? Genre { get; set; }
    public string? Tag { get; set; }
    public bool? IncludeMissing { get; set; }
    public string? Sort { get; set; }
    public string? Order { get; set; }
    public string? Group { get; set; }
    public int? Offset { get; set; }
    public int? Limit { get; set; }
    public string? Ids { get; set; }
}
