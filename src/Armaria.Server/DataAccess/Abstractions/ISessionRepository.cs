using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface ISessionRepository
{
    // Null when no session has this token hash (expired ones included - callers check).
    SessionData GetByTokenHash(string tokenHash);

    // Inserts the session and returns its new id (also set on the passed object).
    long Add(SessionData session);

    void Renew(long id, long lastUsedAt, long expiresAt);

    void Delete(long id);

    void DeleteForDevice(long deviceId);

    // Ends every session of the user except one (a password change keeps the session it
    // was made from). Returns how many ended.
    int DeleteForUserExcept(long userId, long keepSessionId);

    // Ends every session of the user (an admin reset their password). Returns how many ended.
    int DeleteForUser(long userId);

    // Removes sessions that expired at or before this time; returns how many.
    int DeleteExpired(long now);
}
