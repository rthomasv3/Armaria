using System;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// E-readers signing in to the device protocols (OPDS, KOReader sync) with a username and a
// device password. They send it on every request, so a
// verified one is remembered for a few minutes; failures are counted per client address,
// and too many lock that address out for a while.
public interface IDeviceSignInService
{
    // How long a failed check waits before answering (the slowdown before the lockout).
    TimeSpan FailureDelay { get; }

    // key: KOReader's x-auth-key, the lowercase hex MD5 of the password (DevicePasswords.Key).
    DeviceSignIn Verify(string username, string key, string clientAddress);

    // Drops remembered sign-ins: one device's (renamed, new password, removed) or all of a
    // user's (renamed, deleted).
    void ForgetDevice(long deviceId);
    void ForgetUser(long userId);
}
