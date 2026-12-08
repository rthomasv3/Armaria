using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class BookDetailsResponse
{
    public long Id { get; set; }
    public long LibraryId { get; set; }
    public string Title { get; set; }
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    public string Description { get; set; }
    public List<ContributorResponse> Contributors { get; set; }
    public List<BookSeriesResponse> Series { get; set; }
    public List<string> Genres { get; set; }
    public List<string> Tags { get; set; }
    // Only the editions the signed-in user can see.
    public List<EditionResponse> Editions { get; set; }
    public long UpdatedAt { get; set; }
    // A comic's series, series edition, numbers and neighbours; null for other books.
    public ComicPlaceResponse Comic { get; set; }
}
