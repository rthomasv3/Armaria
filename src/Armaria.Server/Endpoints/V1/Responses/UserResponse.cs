using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class UserResponse
{
    public long Id { get; set; }
    public string Username { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
    // Whether this user may add files to libraries: an admin, or a user with the switch on.
    public bool CanUpload { get; set; }
}
