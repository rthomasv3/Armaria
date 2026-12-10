using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class UserServiceTests
{
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakeSessionRepository _sessions = new FakeSessionRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeLibraryRepository _libraries = new FakeLibraryRepository();
    private readonly UserService _service;
    private readonly UserData _admin;
    private readonly UserData _reader;

    public UserServiceTests()
    {
        _service = new UserService(_users, _sessions, _hasher, _hints,
            new DeviceSignInService(_users, new FakeDeviceRepository(), _hasher, new FakeTimeProvider(), new FakeLogService()), _libraries);
        _admin = new UserData { Username = "admin", PasswordHash = _hasher.Hash("admin-password"), Role = UserRole.Admin };
        _users.Add(_admin);
        _reader = new UserData { Username = "reader", PasswordHash = _hasher.Hash("reader-password"), Role = UserRole.User };
        _users.Add(_reader);
    }

    [Fact]
    public void AddUser_TrimsTheName_HashesThePassword()
    {
        UserResult result = _service.AddUser("  Ada  ", "ada-password", UserRole.Admin);

        Assert.Equal(UserStatus.Success, result.Status);
        Assert.Equal("Ada", result.User.Username);
        Assert.Equal(UserRole.Admin, result.User.Role);
        Assert.Equal(_hasher.Hash("ada-password"), _users.Get(result.User.Id).PasswordHash);
    }

    [Theory]
    [InlineData("", "long-enough", UserStatus.InvalidUsername)]
    [InlineData("   ", "long-enough", UserStatus.InvalidUsername)]
    [InlineData("ada", "short", UserStatus.InvalidPassword)]
    [InlineData("READER", "long-enough", UserStatus.UsernameTaken)]
    public void AddUser_Refused(string username, string password, UserStatus expected)
    {
        UserResult result = _service.AddUser(username, password, UserRole.User);

        Assert.Equal(expected, result.Status);
        Assert.Null(result.User);
        Assert.Equal(2, _users.Users.Count);
    }

    [Fact]
    public void UpdateUser_RenamesAndChangesRole_AndTellsTheirApps()
    {
        UserResult result = _service.UpdateUser(_admin, _reader.Id, "Reader", UserRole.Admin);

        Assert.Equal(UserStatus.Success, result.Status);
        Assert.Equal("Reader", _users.Get(_reader.Id).Username);
        Assert.Equal(UserRole.Admin, _users.Get(_reader.Id).Role);
        Assert.Equal(new[] { (_reader.Id, true) }, _hints.Accounts);
    }

    [Fact]
    public void AddUser_WithTheUploadSwitch()
    {
        UserResult plain = _service.AddUser("ada", "ada-password", UserRole.User);
        UserResult uploader = _service.AddUser("bea", "bea-password", UserRole.User, true);

        Assert.False(plain.User.CanUpload);
        Assert.True(uploader.User.CanUpload);
        Assert.True(_users.Get(uploader.User.Id).CanUpload);
    }

    [Fact]
    public void UpdateUser_UploadSwitch_IsSet_AndTellsTheirApps()
    {
        UserResult on = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, true);

        Assert.Equal(UserStatus.Success, on.Status);
        Assert.True(on.User.CanUpload);
        Assert.True(_users.Get(_reader.Id).CanUpload);
        Assert.Equal(new[] { (_reader.Id, false) }, _hints.Accounts);

        UserResult off = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, false);

        Assert.False(off.User.CanUpload);
        Assert.Equal(2, _hints.Accounts.Count);
    }

    // A client that doesn't know the switch (it sends only the name and role) leaves it alone.
    [Fact]
    public void UpdateUser_UploadLeftOut_KeepsIt()
    {
        _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, true);
        _hints.Accounts.Clear();

        UserResult renamed = _service.UpdateUser(_admin, _reader.Id, "Reader", UserRole.User);
        UserResult same = _service.UpdateUser(_admin, _reader.Id, "Reader", UserRole.User, true);

        Assert.True(renamed.User.CanUpload);
        Assert.True(same.User.CanUpload);
        Assert.Single(_hints.Accounts);
    }

    [Fact]
    public void UpdateUser_NothingChanged_SendsNoHint()
    {
        UserResult result = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User);

        Assert.Equal(UserStatus.Success, result.Status);
        Assert.Empty(_hints.Accounts);
    }

    [Fact]
    public void UpdateUser_OwnName_IsFine_OwnRole_IsNot()
    {
        Assert.Equal(UserStatus.Success, _service.UpdateUser(_admin, _admin.Id, "boss", UserRole.Admin).Status);
        Assert.Equal(UserStatus.OwnAccount, _service.UpdateUser(_admin, _admin.Id, "boss", UserRole.User).Status);

        Assert.Equal(UserRole.Admin, _users.Get(_admin.Id).Role);
    }

    [Fact]
    public void UpdateUser_Refused()
    {
        Assert.Equal(UserStatus.NotFound, _service.UpdateUser(_admin, 999, "x", UserRole.User).Status);
        Assert.Equal(UserStatus.InvalidUsername, _service.UpdateUser(_admin, _reader.Id, " ", UserRole.User).Status);
        Assert.Equal(UserStatus.UsernameTaken, _service.UpdateUser(_admin, _reader.Id, "Admin", UserRole.User).Status);
        Assert.Equal("reader", _users.Get(_reader.Id).Username);
    }

    [Fact]
    public void UpdateUser_SameNameInOtherCase_IsARename()
    {
        Assert.Equal(UserStatus.Success, _service.UpdateUser(_admin, _reader.Id, "READER", UserRole.User).Status);
        Assert.Equal("READER", _users.Get(_reader.Id).Username);
    }

    [Fact]
    public void UpdateUser_DemotingTheOtherAdminWhoIsTheLast_IsLastAdmin()
    {
        // Another admin demoted this one a moment ago: the acting admin is no longer an admin
        // in the database, so the last one stays.
        _admin.Role = UserRole.User;
        UserData other = new UserData { Username = "other", PasswordHash = "h", Role = UserRole.Admin };
        _users.Add(other);
        UserData actingAdmin = new UserData { Id = _admin.Id, Username = "admin", Role = UserRole.Admin };

        Assert.Equal(UserStatus.LastAdmin, _service.UpdateUser(actingAdmin, other.Id, "other", UserRole.User).Status);
        Assert.Equal(UserRole.Admin, other.Role);
    }

    [Fact]
    public void ResetPassword_SetsIt_EndsEverySession()
    {
        _sessions.Add(new SessionData { UserId = _reader.Id, DeviceId = 1 });
        _sessions.Add(new SessionData { UserId = _reader.Id, DeviceId = 2 });
        long adminSession = _sessions.Add(new SessionData { UserId = _admin.Id, DeviceId = 3 });

        UserResult result = _service.ResetPassword(_admin, _reader.Id, "new-password", out int signedOut);

        Assert.Equal(UserStatus.Success, result.Status);
        Assert.Equal(2, signedOut);
        Assert.Equal(_hasher.Hash("new-password"), _users.Get(_reader.Id).PasswordHash);
        Assert.Single(_sessions.Sessions);
        Assert.Equal(adminSession, _sessions.Sessions[0].Id);
        Assert.Equal(new[] { (_reader.Id, (long?)null) }, _hints.EndedSessions);
    }

    [Fact]
    public void ResetPassword_Refused()
    {
        Assert.Equal(UserStatus.NotFound, _service.ResetPassword(_admin, 999, "new-password", out _).Status);
        Assert.Equal(UserStatus.OwnAccount, _service.ResetPassword(_admin, _admin.Id, "new-password", out _).Status);
        Assert.Equal(UserStatus.InvalidPassword, _service.ResetPassword(_admin, _reader.Id, "short", out _).Status);

        Assert.Equal(_hasher.Hash("reader-password"), _users.Get(_reader.Id).PasswordHash);
        Assert.Empty(_hints.EndedSessions);
    }

    [Fact]
    public void DeleteUser_RemovesThem_AndClosesTheirApps()
    {
        Assert.Equal(UserStatus.Success, _service.DeleteUser(_admin, _reader.Id));

        Assert.Null(_users.Get(_reader.Id));
        Assert.Equal(new[] { (_reader.Id, (long?)null) }, _hints.EndedSessions);
    }

    [Fact]
    public void DeleteUser_Refused()
    {
        Assert.Equal(UserStatus.NotFound, _service.DeleteUser(_admin, 999));
        Assert.Equal(UserStatus.OwnAccount, _service.DeleteUser(_admin, _admin.Id));

        _admin.Role = UserRole.User;
        UserData other = new UserData { Username = "other", PasswordHash = "h", Role = UserRole.Admin };
        _users.Add(other);
        UserData actingAdmin = new UserData { Id = _admin.Id, Username = "admin", Role = UserRole.Admin };
        Assert.Equal(UserStatus.LastAdmin, _service.DeleteUser(actingAdmin, other.Id));

        Assert.Equal(3, _users.Users.Count);
    }

    [Fact]
    public void AddUser_SeesEveryLibrary_UnlessLimited()
    {
        long books = _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });

        UserResult open = _service.AddUser("open", "open-password", UserRole.User);
        UserResult limited = _service.AddUser("limited", "limited-password", UserRole.User, false, false, new List<long> { books });

        Assert.True(open.User.AllLibraries);
        Assert.Empty(open.User.LibraryIds);
        Assert.False(limited.User.AllLibraries);
        Assert.Equal(new[] { books }, limited.User.LibraryIds);
    }

    [Fact]
    public void ALibraryThatIsntThere_IsRefused_AndNothingIsSaved()
    {
        long books = _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });

        UserResult added = _service.AddUser("new", "new-password", UserRole.User, false, false, new List<long> { books, 999 });
        UserResult updated = _service.UpdateUser(_admin, _reader.Id, "renamed", UserRole.User, null, false, new List<long> { 999 });

        Assert.Equal(UserStatus.InvalidLibrary, added.Status);
        Assert.Null(_users.GetByUsername("new"));
        Assert.Equal(UserStatus.InvalidLibrary, updated.Status);
        Assert.Equal("reader", _users.Get(_reader.Id).Username);
        Assert.True(_users.Get(_reader.Id).AllLibraries);
        Assert.Empty(_hints.Accounts);
    }

    [Fact]
    public void UpdateUser_LibraryAccess_IsSet_AndTellsTheirApps()
    {
        long books = _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        long comics = _libraries.Add(new LibraryData { Name = "Comics", RootPath = "/c", Type = LibraryType.Comics });

        UserResult limited = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, null, false, new List<long> { books });

        Assert.Equal(UserStatus.Success, limited.Status);
        Assert.False(limited.User.AllLibraries);
        Assert.Equal(new[] { books }, limited.User.LibraryIds);
        Assert.Equal(new[] { (_reader.Id, false) }, _hints.Accounts);

        // Other ticks, then the switch alone: each is a change.
        _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, null, null, new List<long> { books, comics });
        UserResult open = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, null, true);

        Assert.True(open.User.AllLibraries);
        Assert.Equal(new[] { books, comics }, open.User.LibraryIds);
        Assert.Equal(3, _hints.Accounts.Count);
    }

    // A client that doesn't know about libraries (it sends only the name and role) leaves
    // them alone, and saying what's already so isn't a change.
    [Fact]
    public void UpdateUser_LibraryAccessLeftOutOrTheSame_KeepsIt_AndSendsNoHint()
    {
        long books = _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, null, false, new List<long> { books });
        _hints.Accounts.Clear();

        UserResult leftOut = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User);
        UserResult same = _service.UpdateUser(_admin, _reader.Id, "reader", UserRole.User, null, false, new List<long> { books, books });

        Assert.False(leftOut.User.AllLibraries);
        Assert.Equal(new[] { books }, leftOut.User.LibraryIds);
        Assert.Equal(new[] { books }, same.User.LibraryIds);
        Assert.Empty(_hints.Accounts);
    }
}
