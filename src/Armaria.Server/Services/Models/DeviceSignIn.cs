using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public enum DeviceSignInStatus
{
    Success,
    // Unknown username, or no e-reader of theirs has this password.
    Failed,
    // Too many failures from this address lately: not checked at all.
    LockedOut,
}

// What checking an e-reader's username and password came to; User and Device on success.
public sealed class DeviceSignIn
{
    public DeviceSignInStatus Status { get; set; }
    public UserData User { get; set; }
    public DeviceData Device { get; set; }
}
