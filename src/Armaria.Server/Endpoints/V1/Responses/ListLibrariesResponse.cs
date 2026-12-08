using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// Wrapped in an object rather than a bare array so fields (paging, totals) can be
// added later without breaking v1 clients.
[GaldrJsonSerializable]
public sealed class ListLibrariesResponse
{
    public List<LibraryResponse> Libraries { get; set; }
}
