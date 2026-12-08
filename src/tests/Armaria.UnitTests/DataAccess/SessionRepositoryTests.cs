using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class SessionRepositoryTests
{
    [Fact]
    public void Add_ThenGetByTokenHash_RoundTripsEveryField()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        (long userId, long deviceId) = AddUserAndDevice(db);
        SessionRepository repository = new SessionRepository(db.ConnectionManager);

        long id = repository.Add(NewSession(userId, deviceId, "hash1", expiresAt: 300));
        SessionData session = repository.GetByTokenHash("hash1");

        Assert.Equal(id, session.Id);
        Assert.Equal(userId, session.UserId);
        Assert.Equal(deviceId, session.DeviceId);
        Assert.Equal(100, session.CreatedAt);
        Assert.Equal(200, session.LastUsedAt);
        Assert.Equal(300, session.ExpiresAt);
        Assert.Null(repository.GetByTokenHash("other"));
    }

    [Fact]
    public void Add_DuplicateTokenHash_Throws()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        (long userId, long deviceId) = AddUserAndDevice(db);
        SessionRepository repository = new SessionRepository(db.ConnectionManager);
        repository.Add(NewSession(userId, deviceId, "same", expiresAt: 300));

        Assert.Throws<SqliteException>(() => repository.Add(NewSession(userId, deviceId, "same", expiresAt: 300)));
    }

    [Fact]
    public void Renew_UpdatesLastUsedAndExpiry()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        (long userId, long deviceId) = AddUserAndDevice(db);
        SessionRepository repository = new SessionRepository(db.ConnectionManager);
        long id = repository.Add(NewSession(userId, deviceId, "hash1", expiresAt: 300));

        repository.Renew(id, 400, 900);
        SessionData session = repository.GetByTokenHash("hash1");

        Assert.Equal(400, session.LastUsedAt);
        Assert.Equal(900, session.ExpiresAt);
    }

    [Fact]
    public void Delete_DeleteForDevice_DeleteExpired()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        (long userId, long deviceId) = AddUserAndDevice(db);
        long otherDeviceId = new DeviceRepository(db.ConnectionManager).Add(
            new DeviceData { UserId = userId, Name = "Other", Type = DeviceType.App, InstallId = "other" });
        SessionRepository repository = new SessionRepository(db.ConnectionManager);
        long first = repository.Add(NewSession(userId, deviceId, "a", expiresAt: 1000));
        repository.Add(NewSession(userId, deviceId, "b", expiresAt: 1000));
        repository.Add(NewSession(userId, otherDeviceId, "c", expiresAt: 500));
        repository.Add(NewSession(userId, otherDeviceId, "d", expiresAt: 2000));

        repository.Delete(first);
        Assert.Null(repository.GetByTokenHash("a"));

        repository.DeleteForDevice(deviceId);
        Assert.Null(repository.GetByTokenHash("b"));

        Assert.Equal(1, repository.DeleteExpired(500));
        Assert.Null(repository.GetByTokenHash("c"));
        Assert.NotNull(repository.GetByTokenHash("d"));
    }

    private static SessionData NewSession(long userId, long deviceId, string tokenHash, long expiresAt)
    {
        return new SessionData
        {
            UserId = userId, DeviceId = deviceId, TokenHash = tokenHash, CreatedAt = 100, LastUsedAt = 200, ExpiresAt = expiresAt,
        };
    }

    private static (long UserId, long DeviceId) AddUserAndDevice(InMemoryDatabase db)
    {
        long userId = new UserRepository(db.ConnectionManager).AddFirstAdmin(new UserData { Username = "a", PasswordHash = "h" });
        long deviceId = new DeviceRepository(db.ConnectionManager).Add(
            new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "abc" });
        return (userId, deviceId);
    }
}
