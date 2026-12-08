using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ListBookGroupsResponse
{
    // Book rows across all groups (not counting the group headers).
    public int Total { get; set; }
    public List<BookGroupResponse> Groups { get; set; }
}
