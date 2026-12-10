using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class UpdateUserRequest
{
    public string Username { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
    // May add files to libraries from the app; left out keeps it as it is.
    public bool? CanUpload { get; set; }
    // Sees every library; left out keeps it as it is.
    public bool? AllLibraries { get; set; }
    // The libraries they see when AllLibraries is off: replaces the ones ticked; left out
    // keeps them as they are.
    public List<long> LibraryIds { get; set; }
}
