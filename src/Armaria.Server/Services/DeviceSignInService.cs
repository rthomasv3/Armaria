using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Device sign-in:
//   - the username finds the user (ignoring case); each of their e-readers' slow hashes is
//     checked against the key, and an unknown user is checked against a dummy hash so the
//     time taken doesn't tell
//   - a verified sign-in is remembered for CacheFor, keyed by SHA-256 of the username and
//     key (never the key itself), so streaming comic pages doesn't run a slow hash each time;
//     a failure is never remembered
//   - failures count per client address: each one answers after FailureDelay, and
//     LockoutAfter of them within a minute lock the address out for LockoutFor (one warning
//     in the log)
//   - a device's last use moves at most once a day, as an app session's does
public sealed class DeviceSignInService : IDeviceSignInService
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan LockoutFor = TimeSpan.FromMinutes(15);
    public const int LockoutAfter = 10;
    private const long WindowMs = 60_000;
    private const long DayMs = 24 * 60 * 60 * 1000;
    private const int MaxTracked = 10_000;

    private readonly IUserRepository _users;
    private readonly IDeviceRepository _devices;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _time;
    private readonly ILogService _log;
    private readonly Lazy<string> _dummyHash;
    private readonly ConcurrentDictionary<string, Remembered> _verified = new ConcurrentDictionary<string, Remembered>();
    private readonly ConcurrentDictionary<string, Failures> _failures = new ConcurrentDictionary<string, Failures>();

    public DeviceSignInService(IUserRepository users, IDeviceRepository devices, IPasswordHasher hasher, TimeProvider time, ILogService log)
    {
        _users = users;
        _devices = devices;
        _hasher = hasher;
        _time = time;
        _log = log;
        _dummyHash = new Lazy<string>(() => _hasher.Hash("not-a-real-device-key"));
    }

    public TimeSpan FailureDelay { get; set; } = TimeSpan.FromSeconds(1);

    public DeviceSignIn Verify(string username, string key, string clientAddress)
    {
        long now = Now();
        DeviceSignIn result = new DeviceSignIn { Status = DeviceSignInStatus.Failed };
        username = username?.Trim() ?? "";
        key = key?.Trim().ToLowerInvariant() ?? "";
        string cacheKey = CacheKey(username, key);

        if (_verified.TryGetValue(cacheKey, out Remembered remembered) && remembered.ExpiresAt > now)
        {
            result.Status = DeviceSignInStatus.Success;
            result.User = remembered.User;
            result.Device = remembered.Device;
        }
        else if (LockedOut(clientAddress, now))
        {
            result.Status = DeviceSignInStatus.LockedOut;
        }
        else
        {
            CheckSlowly(username, key, result);
            if (result.Status == DeviceSignInStatus.Success)
            {
                if (_verified.Count > MaxTracked)
                {
                    _verified.Clear();
                }
                _verified[cacheKey] = new Remembered(result.User, result.Device, now + (long)CacheFor.TotalMilliseconds);
            }
            else
            {
                Failed(clientAddress, username, now);
            }
        }

        if (result.Status == DeviceSignInStatus.Success)
        {
            Touch(result.Device, now);
        }
        return result;
    }

    public void ForgetDevice(long deviceId)
    {
        Forget(r => r.Device.Id == deviceId);
    }

    public void ForgetUser(long userId)
    {
        Forget(r => r.User.Id == userId);
    }

    private void Forget(Func<Remembered, bool> match)
    {
        foreach (KeyValuePair<string, Remembered> entry in _verified)
        {
            if (match(entry.Value))
            {
                _verified.TryRemove(entry.Key, out _);
            }
        }
    }

    private void CheckSlowly(string username, string key, DeviceSignIn result)
    {
        UserData user = username.Length == 0 ? null : _users.GetByUsername(username);
        List<DeviceData> readers = user == null ? new List<DeviceData>() : _devices.ListEReaders(user.Id);
        if (readers.Count == 0)
        {
            _hasher.Verify(key, _dummyHash.Value);
        }
        foreach (DeviceData device in readers)
        {
            PasswordVerification verification = _hasher.Verify(key, device.PasswordHash);
            if (verification != PasswordVerification.Failed)
            {
                if (verification == PasswordVerification.SuccessRehashNeeded)
                {
                    device.PasswordHash = _hasher.Hash(key);
                    _devices.SetPasswordHash(device.Id, user.Id, device.PasswordHash);
                }
                result.Status = DeviceSignInStatus.Success;
                result.User = user;
                result.Device = device;
                break;
            }
        }
    }

    private void Touch(DeviceData device, long now)
    {
        if (device.LastUsedAt == null || now - device.LastUsedAt.Value >= DayMs)
        {
            device.LastUsedAt = now;
            _devices.UpdateLastUsed(device.Id, now);
        }
    }

    private bool LockedOut(string address, long now)
    {
        return _failures.TryGetValue(address ?? "", out Failures failures) && failures.LockedUntil(now);
    }

    private void Failed(string address, string username, long now)
    {
        address ??= "";
        if (_failures.Count > MaxTracked)
        {
            _failures.Clear();
        }
        Failures failures = _failures.GetOrAdd(address, _ => new Failures());
        if (failures.Add(now, LockoutAfter, WindowMs, (long)LockoutFor.TotalMilliseconds))
        {
            _log.Warn($"Too many failed e-reader sign-ins from {address} (the last for \"{username}\"); refusing them for {LockoutFor.TotalMinutes:0} minutes");
        }
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }

    private static string CacheKey(string username, string key)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(username.ToLowerInvariant() + "\n" + key);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private sealed record Remembered(UserData User, DeviceData Device, long ExpiresAt);

    // One address's recent failures, and when its lockout ends.
    private sealed class Failures
    {
        private readonly object _gate = new object();
        private readonly Queue<long> _times = new Queue<long>();
        private long _lockedUntil;

        public bool LockedUntil(long now)
        {
            lock (_gate)
            {
                return now < _lockedUntil;
            }
        }

        // True when this failure starts a lockout.
        public bool Add(long now, int limit, long window, long lockout)
        {
            lock (_gate)
            {
                _times.Enqueue(now);
                while (_times.Count > 0 && now - _times.Peek() >= window)
                {
                    _times.Dequeue();
                }
                bool locks = _times.Count >= limit;
                if (locks)
                {
                    _lockedUntil = now + lockout;
                    _times.Clear();
                }
                return locks;
            }
        }
    }
}
