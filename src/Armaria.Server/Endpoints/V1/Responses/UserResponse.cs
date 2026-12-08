using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class UserResponse
{
    public long Id { get; set; }
    public string Username { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
}
