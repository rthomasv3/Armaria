#nullable enable
namespace Armaria.Server.Endpoints.V1.Requests;

// Query string for Home's rows (GET /api/books/v1/discover, continue-reading,
// next-in-series, read-again): ?limit=20 (default 20, at most 100).
public sealed class DiscoverRequest
{
    public int? Limit { get; set; }
}
