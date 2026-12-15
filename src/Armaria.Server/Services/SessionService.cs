using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// App sessions: random opaque tokens (not JWTs - revocation needs a lookup anyway),
// stored only as SHA-256, carried by cookie or Authorization header.
public sealed class SessionService : ISessionService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    // Renewal writes to the database, so it happens at most this often per session.
    public static readonly TimeSpan RenewInterval = TimeSpan.FromDays(1);

    private const int TokenBytes = 32;

    private readonly IUserRepository _users;
    private readonly IDeviceRepository _devices;
    private readonly ISessionRepository _sessions;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _time;
    // Checked against when the username doesn't exist, so a wrong username takes as long
    // as a wrong password and can't be used to find out which usernames exist.
    private readonly Lazy<string> _dummyHash;

    public SessionService(IUserRepository users, IDeviceRepository devices, ISessionRepository sessions,
        IPasswordHasher hasher, TimeProvider time)
    {
        _users = users;
        _devices = devices;
        _sessions = sessions;
        _hasher = hasher;
        _time = time;
        _dummyHash = new Lazy<string>(() => _hasher.Hash("not-a-real-password"));
    }

    public SignInResult SignIn(string username, string password, string installId, string deviceName)
    {
        SignInResult result;
        string normalized = AccountRules.NormalizeUsername(username);
        UserData user = normalized == null ? null : _users.GetByUsername(normalized);
        bool passwordUsable = password != null && password.Length <= AccountRules.MaxPasswordLength;

        PasswordVerification verification = PasswordVerification.Failed;
        if (passwordUsable)
        {
            verification = _hasher.Verify(password, user != null ? user.PasswordHash : _dummyHash.Value);
        }

        if (user == null || verification == PasswordVerification.Failed)
        {
            result = new SignInResult { Status = SignInStatus.InvalidCredentials };
        }
        else
        {
            if (verification == PasswordVerification.SuccessRehashNeeded)
            {
                user.PasswordHash = _hasher.Hash(password);
                _users.UpdatePasswordHash(user.Id, user.PasswordHash);
            }
            result = StartSession(user, installId, deviceName);
        }
        return result;
    }

    public SignInResult StartSession(UserData user, string installId, string deviceName)
    {
        SignInResult result;
        if (!AccountRules.IsValidInstallId(installId))
        {
            result = new SignInResult { Status = SignInStatus.InvalidInstallId };
        }
        else
        {
            long now = Now();
            _sessions.DeleteExpired(now);

            // The install's device keeps its name after the first sign-in: the user may have
            // renamed it on the Devices screen since.
            DeviceData device = _devices.GetAppDevice(user.Id, installId);
            if (device == null)
            {
                device = new DeviceData
                {
                    UserId = user.Id,
                    Name = AccountRules.NormalizeDeviceName(deviceName),
                    Type = DeviceType.App,
                    InstallId = installId,
                    CreatedAt = now,
                    LastUsedAt = now,
                };
                _devices.Add(device);
            }
            else
            {
                // One session per app install: signing in again replaces the old one.
                _sessions.DeleteForDevice(device.Id);
                _devices.UpdateLastUsed(device.Id, now);
                device.LastUsedAt = now;
            }

            string token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
            SessionData session = new SessionData
            {
                UserId = user.Id,
                DeviceId = device.Id,
                TokenHash = HashToken(token),
                CreatedAt = now,
                LastUsedAt = now,
                ExpiresAt = now + (long)Lifetime.TotalMilliseconds,
            };
            _sessions.Add(session);

            result = new SignInResult
            {
                Status = SignInStatus.Success,
                Token = token,
                Session = new AuthenticatedSession { Session = session, User = user, Device = device, Renewed = true },
            };
        }
        return result;
    }

    public AuthenticatedSession Validate(string token)
    {
        AuthenticatedSession result = null;
        SessionData session = string.IsNullOrEmpty(token) ? null : _sessions.GetByTokenHash(HashToken(token));
        if (session != null)
        {
            long now = Now();
            if (session.ExpiresAt <= now)
            {
                _sessions.Delete(session.Id);
            }
            else
            {
                UserData user = _users.Get(session.UserId);
                DeviceData device = _devices.Get(session.DeviceId);
                if (user != null && device != null)
                {
                    bool renew = now - session.LastUsedAt >= (long)RenewInterval.TotalMilliseconds;
                    if (renew)
                    {
                        session.LastUsedAt = now;
                        session.ExpiresAt = now + (long)Lifetime.TotalMilliseconds;
                        _sessions.Renew(session.Id, session.LastUsedAt, session.ExpiresAt);
                        _devices.UpdateLastUsed(device.Id, now);
                        device.LastUsedAt = now;
                    }
                    result = new AuthenticatedSession { Session = session, User = user, Device = device, Renewed = renew };
                }
            }
        }
        return result;
    }

    public bool StillOpen(SessionData session)
    {
        SessionData stored = _sessions.GetByTokenHash(session.TokenHash);
        return stored != null && stored.Id == session.Id;
    }

    public void SignOut(long sessionId)
    {
        _sessions.Delete(sessionId);
    }

    // Lowercase hex SHA-256 - what the session table stores and looks up.
    public static string HashToken(string token)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
