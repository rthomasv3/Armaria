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
}
