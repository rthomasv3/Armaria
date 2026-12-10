using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class UserRepositoryTests
{
    [Fact]
    public void AddFirstAdmin_EmptyDatabase_CreatesAdmin()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);

        long id = repository.AddFirstAdmin(new UserData { Username = "Robert", PasswordHash = "hash" });
        UserData user = repository.Get(id);

        Assert.True(id > 0);
        Assert.Equal("Robert", user.Username);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.True(user.CreatedAt > 0);
        Assert.True(repository.AnyAdmin());
    }

    [Fact]
    public void AddFirstAdmin_AdminExists_InsertsNothing()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        repository.AddFirstAdmin(new UserData { Username = "first", PasswordHash = "h" });

        long id = repository.AddFirstAdmin(new UserData { Username = "second", PasswordHash = "h" });

        Assert.Equal(0, id);
        Assert.Null(repository.GetByUsername("second"));
    }

    [Fact]
    public void AnyAdmin_EmptyDatabase_IsFalse()
    {
        using InMemoryDatabase db = new InMemoryDatabase();

        Assert.False(new UserRepository(db.ConnectionManager).AnyAdmin());
    }

    [Fact]
    public void GetByUsername_IgnoresCase()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        long id = repository.AddFirstAdmin(new UserData { Username = "Robert", PasswordHash = "h" });

        Assert.Equal(id, repository.GetByUsername("ROBERT").Id);
        Assert.Null(repository.GetByUsername("nobody"));
    }

    [Fact]
    public void UpdatePasswordHash_ReplacesHash()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        long id = repository.AddFirstAdmin(new UserData { Username = "a", PasswordHash = "old" });

        repository.UpdatePasswordHash(id, "new");

        Assert.Equal("new", repository.Get(id).PasswordHash);
    }

    [Fact]
    public void Add_StoresRole()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);

        long id = repository.Add(new UserData { Username = "reader", PasswordHash = "h", Role = UserRole.User });

        Assert.Equal(UserRole.User, repository.Get(id).Role);
        Assert.False(repository.AnyAdmin());
    }

    [Fact]
    public void List_ByUsernameIgnoringCase_WithNewestDeviceUse()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        DeviceRepository devices = new DeviceRepository(db.ConnectionManager);
        long zoe = repository.Add(new UserData { Username = "zoe", PasswordHash = "h", Role = UserRole.User, CreatedAt = 5 });
        long ada = repository.Add(new UserData { Username = "Ada", PasswordHash = "h", Role = UserRole.Admin, CreatedAt = 7 });
        long phone = devices.Add(new DeviceData { UserId = ada, Name = "Phone", Type = DeviceType.App, InstallId = "a" });
        long laptop = devices.Add(new DeviceData { UserId = ada, Name = "Laptop", Type = DeviceType.App, InstallId = "b" });
        devices.UpdateLastUsed(phone, 100);
        devices.UpdateLastUsed(laptop, 300);

        List<UserSummaryData> users = repository.List();

        Assert.Equal(new[] { "Ada", "zoe" }, users.ConvertAll(u => u.Username));
        Assert.Equal(UserRole.Admin, users[0].Role);
        Assert.Equal(7, users[0].CreatedAt);
        Assert.Equal(300, users[0].LastActiveAt);
        Assert.Null(users[1].LastActiveAt);
        Assert.Equal(zoe, repository.GetSummary(zoe).Id);
        Assert.Null(repository.GetSummary(999));
    }

    [Fact]
    public void Update_RenamesAndSetsRole()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        repository.AddFirstAdmin(new UserData { Username = "admin", PasswordHash = "h" });
        long id = repository.Add(new UserData { Username = "reader", PasswordHash = "h", Role = UserRole.User });

        Assert.True(repository.Update(id, "Reader Two", UserRole.Admin, false));

        UserData user = repository.Get(id);
        Assert.Equal("Reader Two", user.Username);
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.False(repository.Update(999, "nobody", UserRole.User, false));
    }

    [Fact]
    public void Update_NeverDemotesTheLastAdmin()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        long first = repository.AddFirstAdmin(new UserData { Username = "first", PasswordHash = "h" });
        long second = repository.Add(new UserData { Username = "second", PasswordHash = "h", Role = UserRole.Admin });

        Assert.True(repository.Update(second, "second", UserRole.User, false));
        Assert.False(repository.Update(first, "first", UserRole.User, false));

        Assert.Equal(UserRole.Admin, repository.Get(first).Role);
        // Renaming the last admin is still fine.
        Assert.True(repository.Update(first, "only", UserRole.Admin, false));
    }

    [Fact]
    public void Update_DuplicateUsername_Throws()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        repository.AddFirstAdmin(new UserData { Username = "admin", PasswordHash = "h" });
        long id = repository.Add(new UserData { Username = "reader", PasswordHash = "h", Role = UserRole.User });

        Assert.Throws<SqliteException>(() => repository.Update(id, "ADMIN", UserRole.User, false));
    }

    [Fact]
    public void CanUpload_IsOffUntilSet_AndReadBack()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        long admin = repository.AddFirstAdmin(new UserData { Username = "admin", PasswordHash = "h" });
        long reader = repository.Add(new UserData { Username = "reader", PasswordHash = "h", Role = UserRole.User });
        long uploader = repository.Add(new UserData { Username = "uploader", PasswordHash = "h", Role = UserRole.User, CanUpload = true });

        Assert.False(repository.Get(admin).CanUpload);
        Assert.False(repository.Get(reader).CanUpload);
        Assert.True(repository.Get(uploader).CanUpload);
        Assert.True(repository.GetByUsername("UPLOADER").CanUpload);
        Assert.True(repository.GetSummary(uploader).CanUpload);

        Assert.True(repository.Update(reader, "reader", UserRole.User, true));
        Assert.True(repository.Update(uploader, "uploader", UserRole.User, false));

        Assert.True(repository.Get(reader).CanUpload);
        Assert.False(repository.Get(uploader).CanUpload);
        Assert.Equal(new[] { false, true, false }, repository.List().ConvertAll(u => u.CanUpload));
    }

    [Fact]
    public void Delete_CascadesToTheirData_AndNeverTheLastAdmin()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        UserRepository repository = new UserRepository(db.ConnectionManager);
        DeviceRepository devices = new DeviceRepository(db.ConnectionManager);
        SessionRepository sessions = new SessionRepository(db.ConnectionManager);
        long admin = repository.AddFirstAdmin(new UserData { Username = "admin", PasswordHash = "h" });
        long reader = repository.Add(new UserData { Username = "reader", PasswordHash = "h", Role = UserRole.User });
        long device = devices.Add(new DeviceData { UserId = reader, Name = "Phone", Type = DeviceType.App, InstallId = "a" });
        sessions.Add(new SessionData { UserId = reader, DeviceId = device, TokenHash = "t", CreatedAt = 1, LastUsedAt = 1, ExpiresAt = 9 });

        Assert.False(repository.Delete(admin));
        Assert.True(repository.Delete(reader));

        Assert.Null(repository.Get(reader));
        Assert.Null(devices.Get(device));
        Assert.Null(sessions.GetByTokenHash("t"));
        Assert.NotNull(repository.Get(admin));
        Assert.False(repository.Delete(reader));
    }
}
