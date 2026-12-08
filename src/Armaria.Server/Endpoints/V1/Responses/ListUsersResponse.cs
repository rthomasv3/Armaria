using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ListUsersResponse
{
    // By username, ignoring case.
    public List<UserDetailsResponse> Users { get; set; }
}
