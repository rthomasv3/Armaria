using System;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Devices;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// E-readers signing in with a device password: the slow
// check, the few minutes it's remembered, and the lockout after repeated failures.
public sealed class DeviceSignInServiceTests
{
    private const string Password = "maple orbit crisp lunar";
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakeDeviceRepository _devices = new FakeDeviceRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly DeviceSignInService _service;
    private readonly UserData _alice = new UserData { Id = 1, Username = "Alice" };
    private readonly DeviceData _kobo;
    private readonly string _key = DevicePasswords.Key(Password);

    public DeviceSignInServiceTests()
    {
        _users.Users.Add(_alice);
        _users.Users.Add(new UserData { Id = 2, Username = "bob" });
        _kobo = AddEReader(_alice.Id, "Kobo", Password);
        _service = new DeviceSignInService(_users, _devices, _hasher, _time, _log);
    }

    [Fact]
    public void TheRightPassword_SignsIn_AsThatUsersEReader_IgnoringTheUsernamesCase()
    {
        DeviceSignIn result = _service.Verify("alice", _key, "1.2.3.4");

        Assert.Equal(DeviceSignInStatus.Success, result.Status);
        Assert.Equal((_alice.Id, _kobo.Id), (result.User.Id, result.Device.Id));
    }

    [Fact]
    public void EachOfTheUsersEReaders_IsChecked()
    {
        AddEReader(_alice.Id, "Tablet", "other words here now");

        DeviceSignIn result = _service.Verify("Alice", DevicePasswords.Key("other words here now"), "a");

        Assert.Equal("Tablet", result.Device.Name);
    }

    [Fact]
    public void AWrongPassword_AnUnknownUser_OrAnAppDevice_Fails_AfterAHashCheck()
    {
        _devices.Add(new DeviceData { UserId = 2, Name = "Phone", Type = DeviceType.App, InstallId = "x" });

        Assert.Equal(DeviceSignInStatus.Failed, _service.Verify("Alice", DevicePasswords.Key("wrong"), "a").Status);
        Assert.Equal(DeviceSignInStatus.Failed, _service.Verify("nobody", _key, "a").Status);
        Assert.Equal(DeviceSignInStatus.Failed, _service.Verify("bob", _key, "a").Status);
        // An unknown user (or one with no e-readers) still costs a hash check.
        Assert.Equal(3, _hasher.VerifyCalls);
    }

    [Fact]
    public void ASignIn_IsRememberedForFiveMinutes_AndAFailureNever()
    {
        _service.Verify("Alice", _key, "a");
        _service.Verify("ALICE", _key, "a");
        Assert.Equal(1, _hasher.VerifyCalls);

        _service.Verify("Alice", DevicePasswords.Key("wrong"), "a");
        _service.Verify("Alice", DevicePasswords.Key("wrong"), "a");
        Assert.Equal(3, _hasher.VerifyCalls);

        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(DeviceSignInStatus.Success, _service.Verify("Alice", _key, "a").Status);
        Assert.Equal(4, _hasher.VerifyCalls);
    }

    [Fact]
    public void ForgettingADeviceOrUser_MakesTheNextSignInCheckAgain()
    {
        _service.Verify("Alice", _key, "a");
        _service.ForgetDevice(_kobo.Id);
        _service.Verify("Alice", _key, "a");
        _service.ForgetUser(_alice.Id);
        _service.Verify("Alice", _key, "a");
        _service.ForgetUser(2);
        _service.Verify("Alice", _key, "a");

        Assert.Equal(3, _hasher.VerifyCalls);
    }

    [Fact]
    public void TenFailuresInAMinute_LockThatAddressOutForFifteenMinutes()
    {
        for (int i = 0; i < DeviceSignInService.LockoutAfter; i++)
        {
            Assert.Equal(DeviceSignInStatus.Failed, _service.Verify("Alice", DevicePasswords.Key("guess" + i), "6.6.6.6").Status);
        }
        int checks = _hasher.VerifyCalls;

        // Locked out: not even checked, the right password included.
        Assert.Equal(DeviceSignInStatus.LockedOut, _service.Verify("Alice", _key, "6.6.6.6").Status);
        Assert.Equal(checks, _hasher.VerifyCalls);
        // Another address isn't.
        Assert.Equal(DeviceSignInStatus.Success, _service.Verify("Alice", _key, "1.1.1.1").Status);
        // One warning.
        Assert.Single(_log.Entries, e => e.Severity == LogSeverity.Warn && e.Message.Contains("6.6.6.6"));

        _time.Advance(TimeSpan.FromMinutes(15));
        _service.ForgetUser(_alice.Id);
        Assert.Equal(DeviceSignInStatus.Success, _service.Verify("Alice", _key, "6.6.6.6").Status);
    }

    [Fact]
    public void FailuresSpreadOverMoreThanAMinute_DontLockOut()
    {
        for (int i = 0; i < DeviceSignInService.LockoutAfter * 2; i++)
        {
            _service.Verify("Alice", DevicePasswords.Key("guess"), "6.6.6.6");
            _time.Advance(TimeSpan.FromSeconds(7));
        }

        Assert.Equal(DeviceSignInStatus.Success, _service.Verify("Alice", _key, "6.6.6.6").Status);
    }

    [Fact]
    public void LastUse_MovesAtMostOnceADay()
    {
        _service.Verify("Alice", _key, "a");
        long first = _time.NowMs;
        Assert.Equal(first, _devices.Get(_kobo.Id).LastUsedAt);

        _time.Advance(TimeSpan.FromHours(23));
        _service.ForgetUser(_alice.Id);
        _service.Verify("Alice", _key, "a");
        Assert.Equal(first, _devices.Get(_kobo.Id).LastUsedAt);

        _time.Advance(TimeSpan.FromHours(1));
        _service.Verify("Alice", _key, "a");
        Assert.Equal(_time.NowMs, _devices.Get(_kobo.Id).LastUsedAt);
    }

    [Fact]
    public void AnOlderHash_IsRehashedOnSignIn()
    {
        _hasher.CurrentVersion = 3;

        Assert.Equal(DeviceSignInStatus.Success, _service.Verify("Alice", _key, "a").Status);

        Assert.Equal($"fake$3${_key}", _devices.Get(_kobo.Id).PasswordHash);
    }

    private DeviceData AddEReader(long userId, string name, string password)
    {
        DeviceData device = new DeviceData
        {
            UserId = userId,
            Name = name,
            Type = DeviceType.EReader,
            PasswordHash = _hasher.Hash(DevicePasswords.Key(password)),
        };
        _devices.Add(device);
        return device;
    }
}
