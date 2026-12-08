namespace Armaria.Server.Services.Models;

public enum DeviceStatus
{
    Success,
    // Not one of this user's devices (another user's is the same as none).
    NotFound,
    // Empty after trimming, over 64 characters, or with control characters.
    InvalidName,
    // Only e-readers have device passwords.
    NotAnEReader,
}
