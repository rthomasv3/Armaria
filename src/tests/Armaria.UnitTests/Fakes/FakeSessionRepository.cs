using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeSessionRepository : ISessionRepository
{
    private long _nextId = 1;

    public List<SessionData> Sessions { get; } = new List<SessionData>();
    public int RenewCalls { get; private set; }

    public SessionData GetByTokenHash(string tokenHash)
    {
        return Sessions.Find(s => s.TokenHash == tokenHash);
    }

    public long Add(SessionData session)
    {
        session.Id = _nextId++;
        Sessions.Add(session);
        return session.Id;
    }

    public void Renew(long id, long lastUsedAt, long expiresAt)
    {
        RenewCalls++;
        SessionData session = Sessions.Find(s => s.Id == id);
        session.LastUsedAt = lastUsedAt;
        session.ExpiresAt = expiresAt;
    }

    public void Delete(long id)
    {
        Sessions.RemoveAll(s => s.Id == id);
    }

    public void DeleteForDevice(long deviceId)
    {
        Sessions.RemoveAll(s => s.DeviceId == deviceId);
    }

    public int DeleteForUserExcept(long userId, long keepSessionId)
    {
        return Sessions.RemoveAll(s => s.UserId == userId && s.Id != keepSessionId);
    }

    public int DeleteForUser(long userId)
    {
        return Sessions.RemoveAll(s => s.UserId == userId);
    }

    public int DeleteExpired(long now)
    {
        return Sessions.RemoveAll(s => s.ExpiresAt <= now);
    }
}
