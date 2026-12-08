using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A series page's header. Its books: GET /api/books/v1?seriesId=&sort=series.
[GaldrJsonSerializable]
public sealed class SeriesResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // Books the signed-in user can see, here or in a same-named series in another library.
    public int BookCount { get; set; }
    // Most books first.
    public List<PersonResponse> Authors { get; set; }
    // A series in a Comics library: its series editions and books (the page shows these
    // instead of the book grid). Null for a book series.
    public ComicSeriesResponse Comic { get; set; }
}
