using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class UserRepository : IUserRepository
{
    private const string SelectSql = "SELECT id, username, password_hash, role, created_at, can_upload, all_libraries FROM app_user";
    // Last active: the newest last-used time of the user's devices. And how many e-readers
    // they have (renaming them breaks those e-readers' sign-in).
    private const string SummarySql = @"
        SELECT u.id, u.username, u.role, u.created_at,
               (SELECT MAX(d.last_used_at) FROM device d WHERE d.user_id = u.id),
               (SELECT COUNT(*) FROM device d WHERE d.user_id = u.id AND d.type = 'ereader'),
               u.can_upload, u.all_libraries
        FROM app_user u";

    private readonly ConnectionManager _connectionManager;

    public UserRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public UserData Get(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " WHERE id = @id";
        select.Parameters.AddWithValue("@id", id);
        return ReadSingle(select);
    }

    public UserData GetByUsername(string username)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        // The column is COLLATE NOCASE, so this comparison (and the UNIQUE index) ignores case.
        select.CommandText = SelectSql + " WHERE username = @username";
        select.Parameters.AddWithValue("@username", username);
        return ReadSingle(select);
    }

    public bool AnyAdmin()
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT EXISTS (SELECT 1 FROM app_user WHERE role = 'admin')";
        return (long)select.ExecuteScalar() == 1;
    }

    public long AddFirstAdmin(UserData user)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand insert = connection.CreateCommand();
        // SQLite runs one write at a time, so the NOT EXISTS check and the insert are atomic.
        insert.CommandText = @"
            INSERT INTO app_user (username, password_hash, role, created_at)
            SELECT @username, @passwordHash, 'admin', @createdAt
            WHERE NOT EXISTS (SELECT 1 FROM app_user WHERE role = 'admin')
            RETURNING id";
        if (user.CreatedAt == 0)
        {
            user.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        insert.Parameters.AddWithValue("@username", user.Username);
        insert.Parameters.AddWithValue("@passwordHash", user.PasswordHash);
        insert.Parameters.AddWithValue("@createdAt", user.CreatedAt);

        object id = insert.ExecuteScalar();
        long newId = 0;
        if (id != null)
        {
            newId = (long)id;
            user.Id = newId;
            user.Role = UserRole.Admin;
        }
        return newId;
    }

    public long Add(UserData user, List<long> libraryIds = null)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = @"
            INSERT INTO app_user (username, password_hash, role, created_at, can_upload, all_libraries)
            VALUES (@username, @passwordHash, @role, @createdAt, @canUpload, @allLibraries)
            RETURNING id";
        if (user.CreatedAt == 0)
        {
            user.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        insert.Parameters.AddWithValue("@username", user.Username);
        insert.Parameters.AddWithValue("@passwordHash", user.PasswordHash);
        insert.Parameters.AddWithValue("@role", RoleToDbValue(user.Role));
        insert.Parameters.AddWithValue("@createdAt", user.CreatedAt);
        insert.Parameters.AddWithValue("@canUpload", user.CanUpload ? 1 : 0);
        insert.Parameters.AddWithValue("@allLibraries", user.AllLibraries ? 1 : 0);
        user.Id = (long)insert.ExecuteScalar();
        if (libraryIds != null)
        {
            WriteLibraries(connection, transaction, user.Id, libraryIds);
        }
        transaction.Commit();
        return user.Id;
    }

    public void UpdatePasswordHash(long id, string passwordHash)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE app_user SET password_hash = @passwordHash WHERE id = @id";
        update.Parameters.AddWithValue("@passwordHash", passwordHash);
        update.Parameters.AddWithValue("@id", id);
        update.ExecuteNonQuery();
    }

    public List<UserSummaryData> List()
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SummarySql + " ORDER BY u.username COLLATE NOCASE, u.id";
        List<UserSummaryData> users = new List<UserSummaryData>();
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                users.Add(ReadSummary(reader));
            }
        }
        ReadLibraries(connection, users, null);
        return users;
    }

    public UserSummaryData GetSummary(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SummarySql + " WHERE u.id = @id";
        select.Parameters.AddWithValue("@id", id);
        UserSummaryData user = null;
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            if (reader.Read())
            {
                user = ReadSummary(reader);
            }
        }
        if (user != null)
        {
            ReadLibraries(connection, new List<UserSummaryData> { user }, id);
        }
        return user;
    }

    public bool Update(long id, string username, UserRole role, bool canUpload, bool allLibraries, List<long> libraryIds = null)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand update = connection.CreateCommand();
        update.Transaction = transaction;
        // SQLite runs one write at a time, so the "another admin exists" check and the
        // update are atomic.
        update.CommandText = @"
            UPDATE app_user SET username = @username, role = @role, can_upload = @canUpload, all_libraries = @allLibraries
            WHERE id = @id
              AND (@role = 'admin' OR role = 'user'
                   OR EXISTS (SELECT 1 FROM app_user WHERE role = 'admin' AND id <> @id))";
        update.Parameters.AddWithValue("@id", id);
        update.Parameters.AddWithValue("@username", username);
        update.Parameters.AddWithValue("@role", RoleToDbValue(role));
        update.Parameters.AddWithValue("@canUpload", canUpload ? 1 : 0);
        update.Parameters.AddWithValue("@allLibraries", allLibraries ? 1 : 0);
        bool updated = update.ExecuteNonQuery() == 1;
        if (updated && libraryIds != null)
        {
            using SqliteCommand clear = connection.CreateCommand();
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM user_library WHERE user_id = @id";
            clear.Parameters.AddWithValue("@id", id);
            clear.ExecuteNonQuery();
            WriteLibraries(connection, transaction, id, libraryIds);
        }
        transaction.Commit();
        return updated;
    }

    public bool Delete(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = @"
            DELETE FROM app_user
            WHERE id = @id
              AND (role = 'user' OR EXISTS (SELECT 1 FROM app_user WHERE role = 'admin' AND id <> @id))";
        delete.Parameters.AddWithValue("@id", id);
        return delete.ExecuteNonQuery() == 1;
    }

    private static UserSummaryData ReadSummary(SqliteDataReader reader)
    {
        return new UserSummaryData
        {
            Id = reader.GetInt64(0),
            Username = reader.GetString(1),
            Role = RoleFromDbValue(reader.GetString(2)),
            CreatedAt = reader.GetInt64(3),
            LastActiveAt = reader.IsDBNull(4) ? null : reader.GetInt64(4),
            EReaders = reader.GetInt32(5),
            CanUpload = reader.GetInt64(6) == 1,
            AllLibraries = reader.GetInt64(7) == 1,
        };
    }

    private static void WriteLibraries(SqliteConnection connection, SqliteTransaction transaction, long userId, List<long> libraryIds)
    {
        foreach (long libraryId in new HashSet<long>(libraryIds))
        {
            using SqliteCommand insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO user_library (user_id, library_id) VALUES (@userId, @libraryId)";
            insert.Parameters.AddWithValue("@userId", userId);
            insert.Parameters.AddWithValue("@libraryId", libraryId);
            insert.ExecuteNonQuery();
        }
    }

    // Fills in each user's ticked libraries, lowest id first (one user's, or everyone's).
    private static void ReadLibraries(SqliteConnection connection, List<UserSummaryData> users, long? userId)
    {
        Dictionary<long, UserSummaryData> byId = new Dictionary<long, UserSummaryData>();
        foreach (UserSummaryData user in users)
        {
            byId[user.Id] = user;
        }
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT user_id, library_id FROM user_library
            WHERE @userId IS NULL OR user_id = @userId
            ORDER BY user_id, library_id";
        select.Parameters.AddWithValue("@userId", userId == null ? DBNull.Value : userId.Value);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            if (byId.TryGetValue(reader.GetInt64(0), out UserSummaryData user))
            {
                user.LibraryIds.Add(reader.GetInt64(1));
            }
        }
    }

    private static string RoleToDbValue(UserRole role)
    {
        return role == UserRole.Admin ? "admin" : "user";
    }

    private static UserData ReadSingle(SqliteCommand select)
    {
        UserData user = null;
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            user = new UserData
            {
                Id = reader.GetInt64(0),
                Username = reader.GetString(1),
                PasswordHash = reader.GetString(2),
                Role = RoleFromDbValue(reader.GetString(3)),
                CreatedAt = reader.GetInt64(4),
                CanUpload = reader.GetInt64(5) == 1,
                AllLibraries = reader.GetInt64(6) == 1,
            };
        }
        return user;
    }

    private static UserRole RoleFromDbValue(string value)
    {
        UserRole role;
        switch (value)
        {
            case "admin":
                role = UserRole.Admin;
                break;
            case "user":
                role = UserRole.User;
                break;
            default:
                throw new InvalidOperationException($"Unknown user role '{value}' in the database.");
        }
        return role;
    }
}
