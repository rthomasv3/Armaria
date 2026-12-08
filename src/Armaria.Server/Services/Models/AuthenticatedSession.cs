using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// A valid session with its user and device, as attached to a request.
public sealed class AuthenticatedSession
{
    public SessionData Session { get; set; }
    public UserData User { get; set; }
    public DeviceData Device { get; set; }
    // True when this check slid the expiry forward, so a cookie should be re-issued.
    public bool Renewed { get; set; }
}
