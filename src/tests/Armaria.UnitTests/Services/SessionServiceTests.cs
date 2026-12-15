using System;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class SessionServiceTests
{
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakeDeviceRepository _devices = new FakeDeviceRepository();
    private readonly FakeSessionRepository _sessions = new FakeSessionRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly SessionService _service;

    public SessionServiceTests()
    {
        _service = new SessionService(_users, _devices, _sessions, _hasher, _time);
        _users.Add(new UserData { Username = "Robert", PasswordHash = _hasher.Hash("password1"), Role = UserRole.Admin });
    }

    [Fact]
    public void SignIn_CorrectPassword_CreatesDeviceAndSession()
    {
        SignInResult result = _service.SignIn("robert", "password1", "install-1", "Firefox on Linux");

        Assert.Equal(SignInStatus.Success, result.Status);
        Assert.False(string.IsNullOrEmpty(result.Token));
        DeviceData device = Assert.Single(_devices.Devices);
        Assert.Equal("Firefox on Linux", device.Name);
        Assert.Equal(DeviceType.App, device.Type);
        Assert.Equal("install-1", device.InstallId);
        SessionData session = Assert.Single(_sessions.Sessions);
        Assert.Equal(device.Id, session.DeviceId);
        Assert.Equal(_time.NowMs + (long)SessionService.Lifetime.TotalMilliseconds, session.ExpiresAt);
        Assert.Same(session, result.Session.Session);
    }

    [Fact]
    public void SignIn_StoresOnlyTheTokenHash()
    {
        SignInResult result = _service.SignIn("robert", "password1", "install-1", null);

        SessionData session = Assert.Single(_sessions.Sessions);
        Assert.NotEqual(result.Token, session.TokenHash);
        Assert.Equal(SessionService.HashToken(result.Token), session.TokenHash);
        Assert.Equal(64, session.TokenHash.Length);
    }

    [Fact]
    public void SignIn_TokensAreUnique()
    {
        string first = _service.SignIn("robert", "password1", "install-1", null).Token;
        string second = _service.SignIn("robert", "password1", "install-2", null).Token;

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void SignIn_WrongPassword_IsInvalidCredentials()
    {
        SignInResult result = _service.SignIn("robert", "wrong", "install-1", null);

        Assert.Equal(SignInStatus.InvalidCredentials, result.Status);
        Assert.Null(result.Token);
        Assert.Empty(_sessions.Sessions);
        Assert.Empty(_devices.Devices);
    }

    [Fact]
    public void SignIn_UnknownUser_StillChecksAPassword()
    {
        int verifiesBefore = _hasher.VerifyCalls;

        SignInResult result = _service.SignIn("nobody", "password1", "install-1", null);

        // Same work as a wrong password, so timing doesn't reveal which usernames exist.
        Assert.Equal(SignInStatus.InvalidCredentials, result.Status);
        Assert.Equal(verifiesBefore + 1, _hasher.VerifyCalls);
    }

    [Theory]
    [InlineData(null, "password1")]
    [InlineData("", "password1")]
    [InlineData("robert", null)]
    public void SignIn_MissingFields_IsInvalidCredentials(string username, string password)
    {
        Assert.Equal(SignInStatus.InvalidCredentials, _service.SignIn(username, password, "install-1", null).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    public void SignIn_InvalidInstallId_IsRejected(string installId)
    {
        SignInResult result = _service.SignIn("robert", "password1", installId, null);

        Assert.Equal(SignInStatus.InvalidInstallId, result.Status);
        Assert.Empty(_sessions.Sessions);
    }

    [Fact]
    public void SignIn_OldHashParameters_RehashesPassword()
    {
        _hasher.CurrentVersion = 3;

        _service.SignIn("robert", "password1", "install-1", null);

        Assert.Equal("fake$3$password1", _users.Users[0].PasswordHash);
    }

    [Fact]
    public void SignIn_SameInstallAgain_ReusesDeviceAndReplacesSession()
    {
        string first = _service.SignIn("robert", "password1", "install-1", "Firefox on Linux").Token;
        _time.Advance(TimeSpan.FromHours(1));

        _service.SignIn("robert", "password1", "install-1", "Renamed by user agent");

        DeviceData device = Assert.Single(_devices.Devices);
        Assert.Equal("Firefox on Linux", device.Name);
        Assert.Equal(_time.NowMs, device.LastUsedAt);
        Assert.Single(_sessions.Sessions);
        Assert.Null(_service.Validate(first));
    }

    [Fact]
    public void SignIn_RemovesExpiredSessions()
    {
        _service.SignIn("robert", "password1", "install-1", null);
        _time.Advance(SessionService.Lifetime + TimeSpan.FromDays(1));

        _service.SignIn("robert", "password1", "install-2", null);

        SessionData remaining = Assert.Single(_sessions.Sessions);
        Assert.Equal(2, remaining.DeviceId);
    }

    [Fact]
    public void SignIn_BlankDeviceName_UsesDefault()
    {
        _service.SignIn("robert", "password1", "install-1", "   ");

        Assert.Equal(AccountRules.DefaultDeviceName, _devices.Devices[0].Name);
    }

    [Fact]
    public void Validate_ValidToken_ReturnsSessionUserAndDevice()
    {
        string token = _service.SignIn("robert", "password1", "install-1", "Phone").Token;

        AuthenticatedSession session = _service.Validate(token);

        Assert.Equal("Robert", session.User.Username);
        Assert.Equal("Phone", session.Device.Name);
        Assert.False(session.Renewed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public void Validate_UnknownToken_ReturnsNull(string token)
    {
        Assert.Null(_service.Validate(token));
    }

    [Fact]
    public void Validate_WithinADay_DoesNotWrite()
    {
        string token = _service.SignIn("robert", "password1", "install-1", null).Token;
        _time.Advance(TimeSpan.FromHours(23));

        AuthenticatedSession session = _service.Validate(token);

        Assert.False(session.Renewed);
        Assert.Equal(0, _sessions.RenewCalls);
    }

    [Fact]
    public void Validate_AfterADay_SlidesExpiryForward()
    {
        string token = _service.SignIn("robert", "password1", "install-1", null).Token;
        _time.Advance(TimeSpan.FromDays(30));

        AuthenticatedSession session = _service.Validate(token);

        Assert.True(session.Renewed);
        Assert.Equal(_time.NowMs + (long)SessionService.Lifetime.TotalMilliseconds, _sessions.Sessions[0].ExpiresAt);
        Assert.Equal(_time.NowMs, _sessions.Sessions[0].LastUsedAt);
        Assert.Equal(_time.NowMs, _devices.Devices[0].LastUsedAt);
    }

    [Fact]
    public void Validate_UsedEveryFewWeeks_NeverExpires()
    {
        string token = _service.SignIn("robert", "password1", "install-1", null).Token;

        for (int i = 0; i < 10; i++)
        {
            _time.Advance(TimeSpan.FromDays(60));
            Assert.NotNull(_service.Validate(token));
        }
    }

    [Fact]
    public void Validate_Expired_ReturnsNullAndDeletesSession()
    {
        string token = _service.SignIn("robert", "password1", "install-1", null).Token;
        _time.Advance(SessionService.Lifetime);

        Assert.Null(_service.Validate(token));
        Assert.Empty(_sessions.Sessions);
    }

    [Fact]
    public void StillOpen_IsTrueUntilTheSessionEnds()
    {
        SignInResult signIn = _service.SignIn("robert", "password1", "install-1", null);
        Assert.True(_service.StillOpen(signIn.Session.Session));

        _service.SignOut(signIn.Session.Session.Id);

        Assert.False(_service.StillOpen(signIn.Session.Session));
    }

    [Fact]
    public void StillOpen_IsFalseForASessionReplacedOnItsDevice()
    {
        SessionData first = _service.SignIn("robert", "password1", "install-1", null).Session.Session;

        SessionData second = _service.SignIn("robert", "password1", "install-1", null).Session.Session;

        Assert.False(_service.StillOpen(first));
        Assert.True(_service.StillOpen(second));
    }

    [Fact]
    public void SignOut_EndsSession()
    {
        SignInResult signIn = _service.SignIn("robert", "password1", "install-1", null);

        _service.SignOut(signIn.Session.Session.Id);

        Assert.Null(_service.Validate(signIn.Token));
    }
}
