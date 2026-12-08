using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class UpdateUserRequest
{
    public string Username { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
}
