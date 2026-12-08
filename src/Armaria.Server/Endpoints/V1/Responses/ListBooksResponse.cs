using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ListBooksResponse
{
    // Rows in the whole listing (grouped: a book in two groups counts twice), so the grid
    // can size itself before the rest loads. Only on the first page (offset 0); null after.
    public int? Total { get; set; }
    public List<BookSummaryResponse> Books { get; set; }
}
