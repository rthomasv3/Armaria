using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class ResetPasswordRequest
{
    public string Password { get; set; }
}
