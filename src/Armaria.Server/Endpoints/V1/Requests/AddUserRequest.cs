using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class AddUserRequest
{
    public string Username { get; set; }
    public string Password { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
    // May add files to libraries from the app; left out means no. Admins always may.
    public bool? CanUpload { get; set; }
    // Sees every library; left out means yes. Admins always do.
    public bool? AllLibraries { get; set; }
    // The libraries they see when AllLibraries is off; left out means none.
    public List<long> LibraryIds { get; set; }
}
