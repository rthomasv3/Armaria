using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A session never includes its token: the web app's cookie is HttpOnly.
[GaldrJsonSerializable]
public sealed class SessionResponse
{
    public long Id { get; set; }
    public UserResponse User { get; set; }
    public DeviceResponse Device { get; set; }
    // Unix milliseconds UTC; slides forward with use.
    public long ExpiresAt { get; set; }
}
