#nullable enable
namespace Armaria.Server.Endpoints.V1.Requests;

// Query string for GET /api/search/v1:
//   q       the text typed (up to 200 characters)
//   kinds   books, authors and/or series, comma-separated (default all)
//   offset  (default 0), limit (default 50, at most 100): the slice of results
public sealed class SearchRequest
{
    public string? Q { get; set; }
    public string? Kinds { get; set; }
    public int? Offset { get; set; }
    public int? Limit { get; set; }
}
