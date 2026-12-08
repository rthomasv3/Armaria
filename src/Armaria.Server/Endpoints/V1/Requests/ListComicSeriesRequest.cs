#nullable enable
namespace Armaria.Server.Endpoints.V1.Requests;

// Query string for GET /api/libraries/v1/{id}/series: filters, order and the slice.
public sealed class ListComicSeriesRequest
{
    public long Id { get; set; }
    public string? Q { get; set; }
    public string? Genre { get; set; }
    public string? Tag { get; set; }
    // name (default), added or read.
    public string? Sort { get; set; }
    public string? Order { get; set; }
    public int? Offset { get; set; }
    public int? Limit { get; set; }
}
