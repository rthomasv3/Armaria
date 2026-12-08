using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class LibraryFacetsResponse
{
    public List<FacetResponse> Genres { get; set; }
    public List<FacetResponse> Tags { get; set; }
}
