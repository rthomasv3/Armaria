// Minimal APIs treat a query-string property as required unless it's nullable, and with
// Nullable off a plain string counts as required: a search without an author (or ISBN)
// would be a 400. So this one request turns nullable annotations on.
#nullable enable

namespace Armaria.Server.Endpoints.V1.Requests;

// GET /api/books/v1/{id}/identify?title=...&author=...&isbn=... - the UI pre-fills these
// from the book. An ISBN wins over the title and author.
public sealed class IdentifySearchRequest
{
    public long Id { get; set; }
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Isbn { get; set; }
}
