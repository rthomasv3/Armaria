#nullable enable
namespace Armaria.Server.Endpoints.V1.Requests;

// Query string for GET /api/books/v1/groups: the same scope, filters, sort and group as
// ListBooksRequest, without paging.
public sealed class ListBookGroupsRequest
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
}
