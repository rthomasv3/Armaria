using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class AccountServiceTests
{
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakeSessionRepository _sessions = new FakeSessionRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly AccountService _service;
    private readonly UserData _user;
    private readonly long _current;
    private readonly long _other;
    private readonly long _someoneElses;

    public AccountServiceTests()
    {
        _service = new AccountService(_users, _sessions, _hasher, _hints);
        _user = new UserData { Username = "robert", PasswordHash = _hasher.Hash("old-password"), Role = UserRole.User };
        _users.Add(_user);
        _users.Add(new UserData { Username = "ada", PasswordHash = _hasher.Hash("ada-password"), Role = UserRole.User });
        _current = _sessions.Add(new SessionData { UserId = _user.Id, DeviceId = 1 });
        _other = _sessions.Add(new SessionData { UserId = _user.Id, DeviceId = 2 });
        _someoneElses = _sessions.Add(new SessionData { UserId = _user.Id + 1, DeviceId = 3 });
    }

    [Fact]
    public void ChangePassword_Correct_StoresNewHashAndEndsOnlyOtherSessions()
    {
        PasswordChangeStatus status = _service.ChangePassword(_user, _current, "old-password", "new-password", out int signedOut);

        Assert.Equal(PasswordChangeStatus.Success, status);
        Assert.Equal(1, signedOut);
        Assert.Equal(_hasher.Hash("new-password"), _users.Get(_user.Id).PasswordHash);
        Assert.NotNull(_sessions.Sessions.Find(s => s.Id == _current));
        Assert.Null(_sessions.Sessions.Find(s => s.Id == _other));
        Assert.NotNull(_sessions.Sessions.Find(s => s.Id == _someoneElses));
        Assert.Equal(new[] { (_user.Id, (long?)_current) }, _hints.EndedSessions);
    }

    [Fact]
    public void ChangePassword_WrongCurrent_ChangesNothing()
    {
        string before = _user.PasswordHash;

        PasswordChangeStatus status = _service.ChangePassword(_user, _current, "not-it", "new-password", out int signedOut);

        Assert.Equal(PasswordChangeStatus.WrongPassword, status);
        Assert.Equal(0, signedOut);
        Assert.Equal(before, _users.Get(_user.Id).PasswordHash);
        Assert.Equal(3, _sessions.Sessions.Count);
    }

    [Fact]
    public void ChangePassword_WrongCurrent_ReportedBeforeAnInvalidNewOne()
    {
        PasswordChangeStatus status = _service.ChangePassword(_user, _current, "not-it", "short", out _);

        Assert.Equal(PasswordChangeStatus.WrongPassword, status);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("")]
    [InlineData(null)]
    public void ChangePassword_InvalidNew_ChangesNothing(string newPassword)
    {
        string before = _user.PasswordHash;

        PasswordChangeStatus status = _service.ChangePassword(_user, _current, "old-password", newPassword, out _);

        Assert.Equal(PasswordChangeStatus.InvalidPassword, status);
        Assert.Equal(before, _users.Get(_user.Id).PasswordHash);
        Assert.Equal(3, _sessions.Sessions.Count);
    }

    [Fact]
    public void ChangePassword_HugeCurrent_IsWrongWithoutHashing()
    {
        int verifies = _hasher.VerifyCalls;

        PasswordChangeStatus status = _service.ChangePassword(_user, _current, new string('x', 2000), "new-password", out _);

        Assert.Equal(PasswordChangeStatus.WrongPassword, status);
        Assert.Equal(verifies, _hasher.VerifyCalls);
    }
}
