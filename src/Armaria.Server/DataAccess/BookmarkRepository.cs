using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class BookmarkRepository : IBookmarkRepository
{
    private readonly ConnectionManager _connectionManager;

    public BookmarkRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public List<BookmarkData> List(long fileId, long userId)
    {
        List<BookmarkData> bookmarks = new List<BookmarkData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT id, resource_index, progression, total_progression, anchor_kind, anchor, snippet, created_at
            FROM bookmark
            WHERE file_id = @fileId AND user_id = @userId
            ORDER BY resource_index, progression, id";
        select.Parameters.AddWithValue("@fileId", fileId);
        select.Parameters.AddWithValue("@userId", userId);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            bookmarks.Add(Read(reader, fileId));
        }
        return bookmarks;
    }

    public (BookmarkData Stored, bool Created) Add(long userId, BookmarkData bookmark)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        long? id = ImportRepository.Scalar(connection, null, @"
            INSERT INTO bookmark (user_id, file_id, resource_index, progression, total_progression, anchor_kind, anchor, snippet, created_at)
            VALUES (@userId, @fileId, @resourceIndex, @progression, @totalProgression, @anchorKind, @anchor, @snippet, @createdAt)
            ON CONFLICT DO NOTHING
            RETURNING id",
            ("@userId", userId), ("@fileId", bookmark.FileId), ("@resourceIndex", bookmark.ResourceIndex),
            ("@progression", bookmark.Progression), ("@totalProgression", bookmark.TotalProgression),
            ("@anchorKind", ProgressRepository.AnchorKindToDbValue(bookmark.AnchorKind)), ("@anchor", bookmark.Anchor),
            ("@snippet", bookmark.Snippet), ("@createdAt", bookmark.CreatedAt));
        (BookmarkData, bool) result;
        if (id != null)
        {
            bookmark.Id = id.Value;
            result = (bookmark, true);
        }
        else
        {
            result = (FindSpot(connection, userId, bookmark), false);
        }
        return result;
    }

    // The user's bookmark at exactly that spot (the unique index's columns).
    private static BookmarkData FindSpot(SqliteConnection connection, long userId, BookmarkData spot)
    {
        BookmarkData found = null;
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT id, resource_index, progression, total_progression, anchor_kind, anchor, snippet, created_at
            FROM bookmark
            WHERE user_id = @userId AND file_id = @fileId AND resource_index = @resourceIndex
              AND progression = @progression AND COALESCE(anchor, '') = COALESCE(@anchor, '')";
        select.Parameters.AddWithValue("@userId", userId);
        select.Parameters.AddWithValue("@fileId", spot.FileId);
        select.Parameters.AddWithValue("@resourceIndex", spot.ResourceIndex);
        select.Parameters.AddWithValue("@progression", spot.Progression);
        select.Parameters.AddWithValue("@anchor", (object)spot.Anchor ?? System.DBNull.Value);
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            found = Read(reader, spot.FileId);
        }
        return found;
    }

    private static BookmarkData Read(SqliteDataReader reader, long fileId)
    {
        return new BookmarkData
        {
            Id = reader.GetInt64(0),
            FileId = fileId,
            ResourceIndex = reader.GetInt32(1),
            Progression = reader.GetDouble(2),
            TotalProgression = reader.IsDBNull(3) ? null : reader.GetDouble(3),
            AnchorKind = ProgressRepository.ParseAnchorKind(reader.GetString(4)),
            Anchor = reader.IsDBNull(5) ? null : reader.GetString(5),
            Snippet = reader.IsDBNull(6) ? null : reader.GetString(6),
            CreatedAt = reader.GetInt64(7),
        };
    }

    public bool Remove(long bookmarkId, long fileId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM bookmark WHERE id = @id AND file_id = @fileId AND user_id = @userId";
        delete.Parameters.AddWithValue("@id", bookmarkId);
        delete.Parameters.AddWithValue("@fileId", fileId);
        delete.Parameters.AddWithValue("@userId", userId);
        return delete.ExecuteNonQuery() > 0;
    }
}
