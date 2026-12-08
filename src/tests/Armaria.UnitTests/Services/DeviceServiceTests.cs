using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Devices;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class DeviceServiceTests
{
    private readonly FakeDeviceRepository _devices = new FakeDeviceRepository();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly DeviceSignInService _signIn;
    private readonly DeviceService _service;
    private readonly UserData _me = new UserData { Id = 1, Username = "me" };
    private readonly UserData _other = new UserData { Id = 2, Username = "other" };
    private readonly long _phone;

    public DeviceServiceTests()
    {
        FakeUserRepository users = new FakeUserRepository();
        users.Users.Add(_me);
        users.Users.Add(_other);
        _signIn = new DeviceSignInService(users, _devices, _hasher, _time, new FakeLogService());
        _service = new DeviceService(_devices, _hints, _time, _hasher, _signIn);
        _phone = _devices.Add(new DeviceData { UserId = _me.Id, Name = "Firefox on Android", Type = DeviceType.App, InstallId = "a" });
    }

    [Fact]
    public void Rename_TrimsTheName()
    {
        Assert.Equal(DeviceStatus.Success, _service.RenameDevice(_me, _phone, "  Phone  "));
        Assert.Equal("Phone", _devices.Get(_phone).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("tab\there")]
    public void Rename_InvalidName_ChangesNothing(string name)
    {
        Assert.Equal(DeviceStatus.InvalidName, _service.RenameDevice(_me, _phone, name));
        Assert.Equal("Firefox on Android", _devices.Get(_phone).Name);
    }

    [Fact]
    public void Rename_TooLong_IsInvalid()
    {
        Assert.Equal(DeviceStatus.InvalidName, _service.RenameDevice(_me, _phone, new string('x', 65)));
        Assert.Equal(DeviceStatus.Success, _service.RenameDevice(_me, _phone, new string('x', 64)));
    }

    [Fact]
    public void SomeoneElsesDevice_IsNotFound()
    {
        Assert.Equal(DeviceStatus.NotFound, _service.RenameDevice(_other, _phone, "Mine now"));
        Assert.Equal(DeviceStatus.NotFound, _service.RemoveDevice(_other, _phone, out string name));
        Assert.Null(name);
        Assert.NotNull(_devices.Get(_phone));
        Assert.Empty(_hints.RemovedDevices);
    }

    [Fact]
    public void Remove_DeletesIt_AndClosesItsConnections()
    {
        Assert.Equal(DeviceStatus.Success, _service.RemoveDevice(_me, _phone, out string name));

        Assert.Equal("Firefox on Android", name);
        Assert.Null(_devices.Get(_phone));
        Assert.Equal(new[] { _phone }, _hints.RemovedDevices);
        Assert.Equal(DeviceStatus.NotFound, _service.RemoveDevice(_me, _phone, out _));
    }

    [Fact]
    public void AddEReader_MakesAnEReader_WithAFourWordPassword_HashedAsItsKey()
    {
        Assert.Equal(DeviceStatus.Success, _service.AddEReader(_me, "  Kobo  ", out DeviceData kobo, out string password));

        Assert.Equal(("Kobo", DeviceType.EReader, _me.Id, (string)null), (kobo.Name, kobo.Type, kobo.UserId, kobo.InstallId));
        string[] words = password.Split(' ');
        Assert.Equal(4, words.Length);
        Assert.All(words, w => Assert.Matches("^[a-z]+$", w));
        Assert.Equal(_hasher.Hash(DevicePasswords.Key(password)), _devices.Get(kobo.Id).PasswordHash);
        Assert.Equal(DeviceSignInStatus.Success, _signIn.Verify("me", DevicePasswords.Key(password), "1.2.3.4").Status);
    }

    [Fact]
    public void AddEReader_InvalidName_AddsNothing()
    {
        Assert.Equal(DeviceStatus.InvalidName, _service.AddEReader(_me, "  ", out DeviceData device, out string password));
        Assert.Null(device);
        Assert.Null(password);
        Assert.Single(_devices.Devices);
    }

    [Fact]
    public void NewPassword_ReplacesIt_TheOldOneStopsAtOnce()
    {
        _service.AddEReader(_me, "Kobo", out DeviceData kobo, out string old);
        Assert.Equal(DeviceSignInStatus.Success, _signIn.Verify("me", DevicePasswords.Key(old), "a").Status);

        Assert.Equal(DeviceStatus.Success, _service.NewPassword(_me, kobo.Id, out DeviceData same, out string fresh));

        Assert.Equal(kobo.Id, same.Id);
        Assert.NotEqual(old, fresh);
        Assert.Equal(DeviceSignInStatus.Failed, _signIn.Verify("me", DevicePasswords.Key(old), "a").Status);
        Assert.Equal(DeviceSignInStatus.Success, _signIn.Verify("me", DevicePasswords.Key(fresh), "a").Status);
    }

    [Fact]
    public void NewPassword_OnlyForYourOwnEReaders()
    {
        _service.AddEReader(_other, "Their Kobo", out DeviceData theirs, out _);

        Assert.Equal(DeviceStatus.NotAnEReader, _service.NewPassword(_me, _phone, out _, out string none));
        Assert.Null(none);
        Assert.Equal(DeviceStatus.NotFound, _service.NewPassword(_me, theirs.Id, out _, out _));
        Assert.Equal(DeviceStatus.NotFound, _service.NewPassword(_me, 999, out _, out _));
    }

    [Fact]
    public void RenamingOrRemovingAnEReader_ForgetsItsRememberedSignIn()
    {
        _service.AddEReader(_me, "Kobo", out DeviceData kobo, out string password);
        string key = DevicePasswords.Key(password);
        _signIn.Verify("me", key, "a");
        int checks = _hasher.VerifyCalls;

        _service.RenameDevice(_me, kobo.Id, "Libra");
        DeviceSignIn renamed = _signIn.Verify("me", key, "a");
        Assert.Equal(("Libra", checks + 1), (renamed.Device.Name, _hasher.VerifyCalls));

        _service.RemoveDevice(_me, kobo.Id, out _);
        Assert.Equal(DeviceSignInStatus.Failed, _signIn.Verify("me", key, "a").Status);
    }
}
