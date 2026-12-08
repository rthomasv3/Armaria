using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;

namespace Armaria.Server.DataAccess;

public sealed class CoverRepository : ICoverRepository
{
    private readonly ConnectionManager _connectionManager;

    public CoverRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public int DeleteUnused()
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM cover WHERE NOT EXISTS (SELECT 1 FROM edition e WHERE e.cover_id = cover.id)";
        return delete.ExecuteNonQuery();
    }

    public List<Data.CoverData> GetUnprocessed()
    {
        List<Data.CoverData> covers = new List<Data.CoverData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT id, public_id, width, height, created_at FROM cover WHERE processed_at IS NULL ORDER BY id";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            covers.Add(new Data.CoverData
            {
                Id = reader.GetInt64(0),
                PublicId = reader.GetString(1),
                Width = reader.GetInt32(2),
                Height = reader.GetInt32(3),
                CreatedAt = reader.GetInt64(4),
            });
        }
        return covers;
    }

    public bool MarkProcessed(long coverId, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE cover SET processed_at = @now WHERE id = @id";
        update.Parameters.AddWithValue("@now", now);
        update.Parameters.AddWithValue("@id", coverId);
        return update.ExecuteNonQuery() == 1;
    }

    public List<long> GetBookIds(long coverId)
    {
        List<long> books = new List<long>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT DISTINCT book_id FROM edition WHERE cover_id = @id";
        select.Parameters.AddWithValue("@id", coverId);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            books.Add(reader.GetInt64(0));
        }
        return books;
    }

    public void Delete(long coverId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM cover WHERE id = @id";
        delete.Parameters.AddWithValue("@id", coverId);
        delete.ExecuteNonQuery();
    }

    public HashSet<string> GetPublicIds()
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT public_id FROM cover";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }
        return ids;
    }
}
