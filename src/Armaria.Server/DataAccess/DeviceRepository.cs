using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class DeviceRepository : IDeviceRepository
{
    private const string SelectSql =
        "SELECT id, user_id, name, type, install_id, password_hash, created_at, last_used_at FROM device";

    private readonly ConnectionManager _connectionManager;

    public DeviceRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public DeviceData Get(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " WHERE id = @id";
        select.Parameters.AddWithValue("@id", id);
        return ReadSingle(select);
    }

    public DeviceData GetAppDevice(long userId, string installId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " WHERE user_id = @userId AND install_id = @installId AND type = 'app'";
        select.Parameters.AddWithValue("@userId", userId);
        select.Parameters.AddWithValue("@installId", installId);
        return ReadSingle(select);
    }

    public long Add(DeviceData device)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand insert = connection.CreateCommand();
        insert.CommandText = @"
            INSERT INTO device (user_id, name, type, install_id, password_hash, created_at, last_used_at)
            VALUES (@userId, @name, @type, @installId, @passwordHash, @createdAt, @lastUsedAt)
            RETURNING id";
        if (device.CreatedAt == 0)
        {
            device.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        insert.Parameters.AddWithValue("@userId", device.UserId);
        insert.Parameters.AddWithValue("@name", device.Name);
        insert.Parameters.AddWithValue("@type", TypeToDbValue(device.Type));
        insert.Parameters.AddWithValue("@installId", (object)device.InstallId ?? DBNull.Value);
        insert.Parameters.AddWithValue("@passwordHash", (object)device.PasswordHash ?? DBNull.Value);
        insert.Parameters.AddWithValue("@createdAt", device.CreatedAt);
        insert.Parameters.AddWithValue("@lastUsedAt", (object)device.LastUsedAt ?? DBNull.Value);
        device.Id = (long)insert.ExecuteScalar();
        return device.Id;
    }

    public void UpdateLastUsed(long id, long lastUsedAt)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE device SET last_used_at = @lastUsedAt WHERE id = @id";
        update.Parameters.AddWithValue("@lastUsedAt", lastUsedAt);
        update.Parameters.AddWithValue("@id", id);
        update.ExecuteNonQuery();
    }

    public List<DeviceData> ListEReaders(long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " WHERE user_id = @userId AND type = 'ereader' AND password_hash IS NOT NULL ORDER BY id";
        select.Parameters.AddWithValue("@userId", userId);
        List<DeviceData> devices = new List<DeviceData>();
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            devices.Add(Read(reader));
        }
        return devices;
    }

    public bool SetPasswordHash(long id, long userId, string passwordHash)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE device SET password_hash = @hash WHERE id = @id AND user_id = @userId AND type = 'ereader'";
        update.Parameters.AddWithValue("@hash", passwordHash);
        update.Parameters.AddWithValue("@id", id);
        update.Parameters.AddWithValue("@userId", userId);
        return update.ExecuteNonQuery() == 1;
    }

    public List<DeviceSummaryData> ListForUser(long userId, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT d.id, d.name, d.type, d.created_at, d.last_used_at,
                   d.type = 'ereader' OR EXISTS (SELECT 1 FROM session s WHERE s.device_id = d.id AND s.expires_at > @now)
            FROM device d
            WHERE d.user_id = @userId
            ORDER BY d.last_used_at IS NULL, d.last_used_at DESC, d.id DESC";
        select.Parameters.AddWithValue("@userId", userId);
        select.Parameters.AddWithValue("@now", now);
        List<DeviceSummaryData> devices = new List<DeviceSummaryData>();
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            devices.Add(new DeviceSummaryData
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                Type = TypeFromDbValue(reader.GetString(2)),
                CreatedAt = reader.GetInt64(3),
                LastUsedAt = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                SignedIn = reader.GetInt64(5) == 1,
            });
        }
        return devices;
    }

    public bool Rename(long id, long userId, string name)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE device SET name = @name WHERE id = @id AND user_id = @userId";
        update.Parameters.AddWithValue("@name", name);
        update.Parameters.AddWithValue("@id", id);
        update.Parameters.AddWithValue("@userId", userId);
        return update.ExecuteNonQuery() == 1;
    }

    public bool Delete(long id, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM device WHERE id = @id AND user_id = @userId";
        delete.Parameters.AddWithValue("@id", id);
        delete.Parameters.AddWithValue("@userId", userId);
        return delete.ExecuteNonQuery() == 1;
    }

    private static DeviceData Read(SqliteDataReader reader)
    {
        return new DeviceData
        {
            Id = reader.GetInt64(0),
            UserId = reader.GetInt64(1),
            Name = reader.GetString(2),
            Type = TypeFromDbValue(reader.GetString(3)),
            InstallId = reader.IsDBNull(4) ? null : reader.GetString(4),
            PasswordHash = reader.IsDBNull(5) ? null : reader.GetString(5),
            CreatedAt = reader.GetInt64(6),
            LastUsedAt = reader.IsDBNull(7) ? null : reader.GetInt64(7),
        };
    }

    private static DeviceData ReadSingle(SqliteCommand select)
    {
        DeviceData device = null;
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            device = Read(reader);
        }
        return device;
    }

    private static string TypeToDbValue(DeviceType type)
    {
        string value;
        switch (type)
        {
            case DeviceType.App:
                value = "app";
                break;
            case DeviceType.EReader:
                value = "ereader";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
        return value;
    }

    private static DeviceType TypeFromDbValue(string value)
    {
        DeviceType type;
        switch (value)
        {
            case "app":
                type = DeviceType.App;
                break;
            case "ereader":
                type = DeviceType.EReader;
                break;
            default:
                throw new InvalidOperationException($"Unknown device type '{value}' in the database.");
        }
        return type;
    }
}
