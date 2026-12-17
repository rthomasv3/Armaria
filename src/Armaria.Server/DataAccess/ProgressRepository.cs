using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class ProgressRepository : IProgressRepository
{
    private readonly ConnectionManager _connectionManager;

    public ProgressRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public BookProgressData Get(long bookId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        BookProgressData progress = new BookProgressData { State = ReadState(connection, null, userId, bookId) };

        using SqliteCommand select = Command(connection, null, $@"
            SELECT p.edition_id, p.file_id, p.resource_index, p.progression, p.total_progression, p.anchor_kind, p.anchor,
                   p.read_at, p.device_id, d.name, s.text_length
            FROM progress p
            JOIN edition e ON e.id = p.edition_id
            JOIN file f ON f.id = p.file_id
            JOIN stored_file s ON s.id = f.stored_file_id
            LEFT JOIN device d ON d.id = p.device_id
            WHERE p.user_id = @userId AND e.book_id = @bookId AND {BookVisibility.VisibleLibraryOfEdition}
            ORDER BY p.read_at DESC, p.edition_id",
            ("@userId", userId), ("@bookId", bookId));
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            progress.Positions.Add(new PositionData
            {
                EditionId = reader.GetInt64(0),
                FileId = reader.GetInt64(1),
                ResourceIndex = reader.GetInt32(2),
                Progression = reader.GetDouble(3),
                TotalProgression = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                AnchorKind = ParseAnchorKind(reader.GetString(5)),
                Anchor = reader.IsDBNull(6) ? null : reader.GetString(6),
                ReadAt = reader.GetInt64(7),
                DeviceId = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                DeviceName = reader.IsDBNull(9) ? null : reader.GetString(9),
                TextLength = reader.IsDBNull(10) ? null : reader.GetInt64(10),
            });
        }
        progress.Speed = ReadSpeed(connection, userId);
        return progress;
    }

    public void SaveTextLength(long storedFileId, long textLength)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        ImportRepository.Execute(connection, null, "UPDATE stored_file SET text_length = @length WHERE id = @id",
            ("@id", storedFileId), ("@length", textLength));
    }

    public ReadingSpeedData GetReadingSpeed(long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        return ReadSpeed(connection, userId);
    }

    public void SaveReadingSpeed(long userId, ReadingSpeedData speed)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        ImportRepository.Execute(connection, null, @"
            INSERT INTO reading_speed (user_id, chars_per_minute, minutes, updated_at)
            VALUES (@userId, @speed, @minutes, @at)
            ON CONFLICT (user_id) DO UPDATE SET
                chars_per_minute = excluded.chars_per_minute, minutes = excluded.minutes, updated_at = excluded.updated_at",
            ("@userId", userId), ("@speed", speed.CharsPerMinute), ("@minutes", speed.Minutes), ("@at", speed.UpdatedAt));
    }

    private static ReadingSpeedData ReadSpeed(SqliteConnection connection, long userId)
    {
        ReadingSpeedData speed = null;
        using SqliteCommand select = Command(connection, null,
            "SELECT chars_per_minute, minutes, updated_at FROM reading_speed WHERE user_id = @userId", ("@userId", userId));
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            speed = new ReadingSpeedData { CharsPerMinute = reader.GetDouble(0), Minutes = reader.GetDouble(1), UpdatedAt = reader.GetInt64(2) };
        }
        return speed;
    }

    public ProgressFileData GetFile(long bookId, long fileId, long userId)
    {
        ProgressFileData file = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using (SqliteCommand select = Command(connection, null, $@"
            SELECT f.id, f.edition_id, f.stored_file_id, f.format, {LibraryRepository.TypeOfFile}
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            WHERE f.id = @fileId AND e.book_id = @bookId AND {BookVisibility.VisibleLibraryOfEdition}",
            ("@fileId", fileId), ("@bookId", bookId), ("@userId", userId)))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            if (reader.Read())
            {
                file = new ProgressFileData
                {
                    FileId = reader.GetInt64(0),
                    EditionId = reader.GetInt64(1),
                    StoredFileId = reader.GetInt64(2),
                    Format = MetadataRepository.ParseFormat(reader.GetString(3)),
                    LibraryType = LibraryRepository.FromDbValue(reader.GetString(4)),
                };
            }
        }

        if (file != null)
        {
            file.ResourceSizes = ReadResourceSizes(connection, null, file.StoredFileId);
        }
        return file;
    }

    public ProgressFileData GetStartFile(long bookId, long? editionId, long userId)
    {
        ProgressFileData file = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        long? fileId = ImportRepository.Scalar(connection, null, $@"
            SELECT f.id
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            WHERE e.book_id = @bookId AND {BookVisibility.VisibleLibraryOfEdition} AND (@editionId IS NULL OR e.id = @editionId)
            ORDER BY e.id,
                     s.missing_since IS NOT NULL,
                     CASE f.format WHEN 'epub' THEN 0 WHEN 'azw3' THEN 1 WHEN 'mobi' THEN 2 WHEN 'pdf' THEN 3 ELSE 4 END,
                     f.id
            LIMIT 1",
            ("@editionId", editionId), ("@bookId", bookId), ("@userId", userId));
        if (fileId != null)
        {
            file = GetFile(bookId, fileId.Value, userId);
        }
        return file;
    }

    public ProgressWrite SavePosition(long userId, long bookId, PositionData position)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ReadingStateData state = ReadState(connection, transaction, userId, bookId);
        long? stored = StoredReadAt(connection, transaction, userId, position.EditionId);

        ProgressWrite result = ProgressWrite.Stale;
        bool clearedSince = state != null && state.Status == ReadingStatus.Unread && position.ReadAt < state.ChangedAt;
        if (!clearedSince && (stored == null || position.ReadAt >= stored.Value))
        {
            WritePosition(connection, transaction, userId, position);
            if (state == null || state.Status == ReadingStatus.Unread)
            {
                WriteState(connection, transaction, userId, bookId, ReadingStatus.InProgress, position.ReadAt, position.ReadAt);
            }
            transaction.Commit();
            result = ProgressWrite.Saved;
        }
        return result;
    }

    public ProgressWrite SetStatus(long userId, long bookId, ReadingStatus status, long at)
    {
        if (status == ReadingStatus.InProgress)
        {
            throw new ArgumentException("Only reading or Start Over makes a book in progress.", nameof(status));
        }

        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ReadingStateData state = ReadState(connection, transaction, userId, bookId);

        ProgressWrite result = ProgressWrite.Stale;
        if (state == null || at >= state.ChangedAt)
        {
            if (status == ReadingStatus.Finished)
            {
                // Finishing never moves the position, and keeps when it was started. Already
                // finished keeps the first finish date.
                if (state?.Status != ReadingStatus.Finished)
                {
                    WriteState(connection, transaction, userId, bookId, ReadingStatus.Finished, state?.StartedAt, at);
                }
            }
            else
            {
                ClearPositions(connection, transaction, userId, bookId, at);
            }
            transaction.Commit();
            result = ProgressWrite.Saved;
        }
        return result;
    }

    public ProgressWrite Unfinish(long userId, long bookId, long at)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ReadingStateData state = ReadState(connection, transaction, userId, bookId);

        ProgressWrite result = ProgressWrite.Unchanged;
        if (state?.Status == ReadingStatus.Finished)
        {
            result = ProgressWrite.Stale;
            if (at >= state.ChangedAt)
            {
                long? firstReading = ImportRepository.Scalar(connection, transaction, @"
                    SELECT MIN(read_at) FROM progress
                    WHERE user_id = @userId AND edition_id IN (SELECT id FROM edition WHERE book_id = @bookId)",
                    ("@userId", userId), ("@bookId", bookId));
                if (firstReading == null)
                {
                    WriteState(connection, transaction, userId, bookId, ReadingStatus.Unread, null, at);
                }
                else
                {
                    WriteState(connection, transaction, userId, bookId, ReadingStatus.InProgress, state.StartedAt ?? firstReading, at);
                }
                transaction.Commit();
                result = ProgressWrite.Saved;
            }
        }
        return result;
    }

    public ProgressWrite StartOver(long userId, long bookId, PositionData start)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ReadingStateData state = ReadState(connection, transaction, userId, bookId);
        long? stored = StoredReadAt(connection, transaction, userId, start.EditionId);

        ProgressWrite result = ProgressWrite.Stale;
        if ((state == null || start.ReadAt >= state.ChangedAt) && (stored == null || start.ReadAt >= stored.Value))
        {
            WritePosition(connection, transaction, userId, start);
            WriteState(connection, transaction, userId, bookId, ReadingStatus.InProgress, start.ReadAt, start.ReadAt);
            transaction.Commit();
            result = ProgressWrite.Saved;
        }
        return result;
    }

    public ResourceListWrite SaveResources(long storedFileId, IReadOnlyList<long> sizes)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        List<long> existing = ReadResourceSizes(connection, transaction, storedFileId);

        ResourceListWrite result;
        if (existing.Count == 0)
        {
            for (int i = 0; i < sizes.Count; i++)
            {
                ImportRepository.Execute(connection, transaction, @"
                    INSERT INTO stored_file_resource (stored_file_id, resource_index, size_bytes)
                    VALUES (@storedFileId, @index, @size)",
                    ("@storedFileId", storedFileId), ("@index", i), ("@size", sizes[i]));
            }
            transaction.Commit();
            result = ResourceListWrite.Saved;
        }
        else
        {
            bool same = existing.Count == sizes.Count;
            for (int i = 0; same && i < sizes.Count; i++)
            {
                same = existing[i] == sizes[i];
            }
            result = same ? ResourceListWrite.Same : ResourceListWrite.Different;
        }
        return result;
    }

    // Mark as unread: deletes the book's positions from before the clear and remembers when
    // it happened. A position written after it (reading queued offline elsewhere that arrives
    // late) is later reading, so it stays and the book is in progress from then instead.
    private static void ClearPositions(SqliteConnection connection, SqliteTransaction transaction, long userId, long bookId, long at)
    {
        ImportRepository.Execute(connection, transaction, @"
            DELETE FROM progress
            WHERE user_id = @userId AND read_at <= @at AND edition_id IN (SELECT id FROM edition WHERE book_id = @bookId)",
            ("@userId", userId), ("@at", at), ("@bookId", bookId));
        long? laterReading = ImportRepository.Scalar(connection, transaction, @"
            SELECT MIN(read_at) FROM progress
            WHERE user_id = @userId AND edition_id IN (SELECT id FROM edition WHERE book_id = @bookId)",
            ("@userId", userId), ("@bookId", bookId));
        if (laterReading == null)
        {
            WriteState(connection, transaction, userId, bookId, ReadingStatus.Unread, null, at);
        }
        else
        {
            WriteState(connection, transaction, userId, bookId, ReadingStatus.InProgress, laterReading, at);
        }
    }

    private static void WritePosition(SqliteConnection connection, SqliteTransaction transaction, long userId, PositionData position)
    {
        ImportRepository.Execute(connection, transaction, @"
            INSERT INTO progress (user_id, edition_id, file_id, resource_index, progression, total_progression,
                                  anchor_kind, anchor, read_at, device_id)
            VALUES (@userId, @editionId, @fileId, @resourceIndex, @progression, @totalProgression,
                    @anchorKind, @anchor, @readAt, @deviceId)
            ON CONFLICT (user_id, edition_id) DO UPDATE SET
                file_id = excluded.file_id, resource_index = excluded.resource_index, progression = excluded.progression,
                total_progression = excluded.total_progression, anchor_kind = excluded.anchor_kind, anchor = excluded.anchor,
                read_at = excluded.read_at, device_id = excluded.device_id",
            ("@userId", userId), ("@editionId", position.EditionId), ("@fileId", position.FileId),
            ("@resourceIndex", position.ResourceIndex), ("@progression", position.Progression),
            ("@totalProgression", position.TotalProgression), ("@anchorKind", AnchorKindToDbValue(position.AnchorKind)),
            ("@anchor", position.Anchor), ("@readAt", position.ReadAt), ("@deviceId", position.DeviceId));
    }

    private static void WriteState(SqliteConnection connection, SqliteTransaction transaction, long userId, long bookId,
        ReadingStatus status, long? startedAt, long changedAt)
    {
        ImportRepository.Execute(connection, transaction, @"
            INSERT INTO reading_status (user_id, book_id, status, started_at, changed_at)
            VALUES (@userId, @bookId, @status, @startedAt, @changedAt)
            ON CONFLICT (user_id, book_id) DO UPDATE SET
                status = excluded.status, started_at = excluded.started_at, changed_at = excluded.changed_at",
            ("@userId", userId), ("@bookId", bookId), ("@status", StatusToDbValue(status)),
            ("@startedAt", startedAt), ("@changedAt", changedAt));
    }

    private static ReadingStateData ReadState(SqliteConnection connection, SqliteTransaction transaction, long userId, long bookId)
    {
        ReadingStateData state = null;
        using SqliteCommand select = Command(connection, transaction,
            "SELECT status, started_at, changed_at FROM reading_status WHERE user_id = @userId AND book_id = @bookId",
            ("@userId", userId), ("@bookId", bookId));
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            state = new ReadingStateData
            {
                Status = ParseStatus(reader.GetString(0)),
                StartedAt = reader.IsDBNull(1) ? null : reader.GetInt64(1),
                ChangedAt = reader.GetInt64(2),
            };
        }
        return state;
    }

    private static long? StoredReadAt(SqliteConnection connection, SqliteTransaction transaction, long userId, long editionId)
    {
        return ImportRepository.Scalar(connection, transaction,
            "SELECT read_at FROM progress WHERE user_id = @userId AND edition_id = @editionId",
            ("@userId", userId), ("@editionId", editionId));
    }

    private static List<long> ReadResourceSizes(SqliteConnection connection, SqliteTransaction transaction, long storedFileId)
    {
        List<long> sizes = new List<long>();
        using SqliteCommand select = Command(connection, transaction,
            "SELECT size_bytes FROM stored_file_resource WHERE stored_file_id = @id ORDER BY resource_index",
            ("@id", storedFileId));
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            sizes.Add(reader.GetInt64(0));
        }
        return sizes;
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach ((string name, object value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }

    internal static string StatusToDbValue(ReadingStatus status)
    {
        return status switch
        {
            ReadingStatus.Unread => "unread",
            ReadingStatus.InProgress => "in_progress",
            _ => "finished",
        };
    }

    internal static ReadingStatus ParseStatus(string value)
    {
        return value switch
        {
            "unread" => ReadingStatus.Unread,
            "in_progress" => ReadingStatus.InProgress,
            _ => ReadingStatus.Finished,
        };
    }

    internal static string AnchorKindToDbValue(AnchorKind kind)
    {
        return kind switch
        {
            AnchorKind.Cfi => "cfi",
            AnchorKind.KoReaderXPointer => "koreader_xpointer",
            _ => "none",
        };
    }

    internal static AnchorKind ParseAnchorKind(string value)
    {
        return value switch
        {
            "cfi" => AnchorKind.Cfi,
            "koreader_xpointer" => AnchorKind.KoReaderXPointer,
            _ => AnchorKind.None,
        };
    }
}
