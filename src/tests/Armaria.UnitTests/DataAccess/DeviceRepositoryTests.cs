using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class DeviceRepositoryTests
{
    [Fact]
    public void Add_ThenGet_RoundTripsEveryField()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);

        long id = repository.Add(new DeviceData
        {
            UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "abc", CreatedAt = 5, LastUsedAt = 6,
        });
        DeviceData device = repository.Get(id);

        Assert.Equal(userId, device.UserId);
        Assert.Equal("Phone", device.Name);
        Assert.Equal(DeviceType.App, device.Type);
        Assert.Equal("abc", device.InstallId);
        Assert.Null(device.PasswordHash);
        Assert.Equal(5, device.CreatedAt);
        Assert.Equal(6, device.LastUsedAt);
    }

    [Fact]
    public void Add_EReaderWithNulls_RoundTrips()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);

        long id = repository.Add(new DeviceData { UserId = userId, Name = "Kobo", Type = DeviceType.EReader, PasswordHash = "h" });
        DeviceData device = repository.Get(id);

        Assert.Equal(DeviceType.EReader, device.Type);
        Assert.Null(device.InstallId);
        Assert.Equal("h", device.PasswordHash);
        Assert.Null(device.LastUsedAt);
        Assert.True(device.CreatedAt > 0);
    }

    [Fact]
    public void GetAppDevice_MatchesUserAndInstallId()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);
        long id = repository.Add(new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "abc" });

        Assert.Equal(id, repository.GetAppDevice(userId, "abc").Id);
        Assert.Null(repository.GetAppDevice(userId, "other"));
        Assert.Null(repository.GetAppDevice(userId + 1, "abc"));
    }

    [Fact]
    public void UpdateLastUsed_SetsTime()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);
        long id = repository.Add(new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "abc" });

        repository.UpdateLastUsed(id, 1234);

        Assert.Equal(1234, repository.Get(id).LastUsedAt);
    }

    [Fact]
    public void ListForUser_MostRecentFirst_WithWhetherItsSignedIn()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        long otherUser = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "b", PasswordHash = "h", Role = UserRole.User });
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);
        SessionRepository sessions = new SessionRepository(db.ConnectionManager);
        long old = repository.Add(new DeviceData { UserId = userId, Name = "Old", Type = DeviceType.App, InstallId = "a", LastUsedAt = 100 });
        long recent = repository.Add(new DeviceData { UserId = userId, Name = "Recent", Type = DeviceType.App, InstallId = "b", LastUsedAt = 300 });
        long never = repository.Add(new DeviceData { UserId = userId, Name = "Never", Type = DeviceType.EReader });
        repository.Add(new DeviceData { UserId = otherUser, Name = "Theirs", Type = DeviceType.App, InstallId = "c", LastUsedAt = 900 });
        sessions.Add(new SessionData { UserId = userId, DeviceId = recent, TokenHash = "live", CreatedAt = 1, LastUsedAt = 1, ExpiresAt = 2000 });
        sessions.Add(new SessionData { UserId = userId, DeviceId = old, TokenHash = "expired", CreatedAt = 1, LastUsedAt = 1, ExpiresAt = 500 });

        List<DeviceSummaryData> devices = repository.ListForUser(userId, 1000);

        Assert.Equal(new[] { recent, old, never }, devices.ConvertAll(d => d.Id));
        Assert.True(devices[0].SignedIn);
        Assert.False(devices[1].SignedIn);
        // An e-reader's password works until it's replaced or the device removed.
        Assert.True(devices[2].SignedIn);
        Assert.Equal(DeviceType.EReader, devices[2].Type);
        Assert.Null(devices[2].LastUsedAt);
    }

    [Fact]
    public void EReaders_ListedWithTheirHashes_AndOnlyTheirHashChanges()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        long otherUser = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "b", PasswordHash = "h", Role = UserRole.User });
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);
        long app = repository.Add(new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "a" });
        long kobo = repository.Add(new DeviceData { UserId = userId, Name = "Kobo", Type = DeviceType.EReader, PasswordHash = "one" });
        long theirs = repository.Add(new DeviceData { UserId = otherUser, Name = "Theirs", Type = DeviceType.EReader, PasswordHash = "x" });

        DeviceData listed = Assert.Single(repository.ListEReaders(userId));
        Assert.Equal((kobo, "Kobo", "one"), (listed.Id, listed.Name, listed.PasswordHash));

        Assert.True(repository.SetPasswordHash(kobo, userId, "two"));
        Assert.Equal("two", repository.Get(kobo).PasswordHash);
        Assert.False(repository.SetPasswordHash(app, userId, "three"));
        Assert.Null(repository.Get(app).PasswordHash);
        Assert.False(repository.SetPasswordHash(theirs, userId, "three"));
        Assert.Equal("x", repository.Get(theirs).PasswordHash);
    }

    [Fact]
    public void RenameAndDelete_OnlyTheUsersOwnDevice()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long userId = AddUser(db);
        long otherUser = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "b", PasswordHash = "h", Role = UserRole.User });
        DeviceRepository repository = new DeviceRepository(db.ConnectionManager);
        SessionRepository sessions = new SessionRepository(db.ConnectionManager);
        long mine = repository.Add(new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "a" });
        sessions.Add(new SessionData { UserId = userId, DeviceId = mine, TokenHash = "t", CreatedAt = 1, LastUsedAt = 1, ExpiresAt = 9 });

        Assert.False(repository.Rename(mine, otherUser, "Stolen"));
        Assert.True(repository.Rename(mine, userId, "Kitchen tablet"));
        Assert.Equal("Kitchen tablet", repository.Get(mine).Name);

        Assert.False(repository.Delete(mine, otherUser));
        Assert.True(repository.Delete(mine, userId));
        Assert.Null(repository.Get(mine));
        Assert.Null(sessions.GetByTokenHash("t"));
        Assert.False(repository.Delete(mine, userId));
    }

    private static long AddUser(InMemoryDatabase db)
    {
        return new UserRepository(db.ConnectionManager).AddFirstAdmin(new UserData { Username = "a", PasswordHash = "h" });
    }
}
