using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One slice of a library search: the total number of results (visible ones only) and
// these results, best first, across every library the user can see.
[GaldrJsonSerializable]
public sealed class SearchResponse
{
    public int Total { get; set; }
    public List<SearchResultResponse> Results { get; set; }
}
