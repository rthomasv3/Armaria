using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class AddUserRequest
{
    public string Username { get; set; }
    public string Password { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
}
