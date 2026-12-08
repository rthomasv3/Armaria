using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class SessionRepository : ISessionRepository
{
    private readonly ConnectionManager _connectionManager;

    public SessionRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public SessionData GetByTokenHash(string tokenHash)
    {
        SessionData session = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT id, user_id, device_id, token_hash, created_at, last_used_at, expires_at
            FROM session WHERE token_hash = @tokenHash";
        select.Parameters.AddWithValue("@tokenHash", tokenHash);
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            session = new SessionData
            {
                Id = reader.GetInt64(0),
                UserId = reader.GetInt64(1),
                DeviceId = reader.GetInt64(2),
                TokenHash = reader.GetString(3),
                CreatedAt = reader.GetInt64(4),
                LastUsedAt = reader.GetInt64(5),
                ExpiresAt = reader.GetInt64(6),
            };
        }
        return session;
    }

    public long Add(SessionData session)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand insert = connection.CreateCommand();
        insert.CommandText = @"
            INSERT INTO session (user_id, device_id, token_hash, created_at, last_used_at, expires_at)
            VALUES (@userId, @deviceId, @tokenHash, @createdAt, @lastUsedAt, @expiresAt)
            RETURNING id";
        insert.Parameters.AddWithValue("@userId", session.UserId);
        insert.Parameters.AddWithValue("@deviceId", session.DeviceId);
        insert.Parameters.AddWithValue("@tokenHash", session.TokenHash);
        insert.Parameters.AddWithValue("@createdAt", session.CreatedAt);
        insert.Parameters.AddWithValue("@lastUsedAt", session.LastUsedAt);
        insert.Parameters.AddWithValue("@expiresAt", session.ExpiresAt);
        session.Id = (long)insert.ExecuteScalar();
        return session.Id;
    }

    public void Renew(long id, long lastUsedAt, long expiresAt)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE session SET last_used_at = @lastUsedAt, expires_at = @expiresAt WHERE id = @id";
        update.Parameters.AddWithValue("@lastUsedAt", lastUsedAt);
        update.Parameters.AddWithValue("@expiresAt", expiresAt);
        update.Parameters.AddWithValue("@id", id);
        update.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        Execute("DELETE FROM session WHERE id = @value", id);
    }

    public void DeleteForDevice(long deviceId)
    {
        Execute("DELETE FROM session WHERE device_id = @value", deviceId);
    }

    public int DeleteForUserExcept(long userId, long keepSessionId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM session WHERE user_id = @userId AND id <> @keep";
        delete.Parameters.AddWithValue("@userId", userId);
        delete.Parameters.AddWithValue("@keep", keepSessionId);
        return delete.ExecuteNonQuery();
    }

    public int DeleteForUser(long userId)
    {
        return Execute("DELETE FROM session WHERE user_id = @value", userId);
    }

    public int DeleteExpired(long now)
    {
        return Execute("DELETE FROM session WHERE expires_at <= @value", now);
    }

    private int Execute(string sql, long value)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@value", value);
        return command.ExecuteNonQuery();
    }
}
