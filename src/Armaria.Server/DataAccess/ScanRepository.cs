using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class ScanRepository : IScanRepository
{
    private readonly ConnectionManager _connectionManager;

    public ScanRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public List<ScannedFileData> GetStoredFiles(long libraryId)
    {
        List<ScannedFileData> files = new List<ScannedFileData>();
        Dictionary<long, ScannedFileData> byId = new Dictionary<long, ScannedFileData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();

        using (SqliteCommand select = Command(connection, null, @"
            SELECT id, relative_path, sha256, size_bytes, modified_at, missing_since
            FROM stored_file WHERE library_id = @libraryId ORDER BY id", ("@libraryId", libraryId)))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                ScannedFileData file = new ScannedFileData
                {
                    Id = reader.GetInt64(0),
                    RelativePath = reader.GetString(1),
                    Sha256 = reader.GetString(2),
                    SizeBytes = reader.GetInt64(3),
                    ModifiedAt = reader.GetInt64(4),
                    MissingSince = reader.IsDBNull(5) ? null : reader.GetInt64(5),
                };
                files.Add(file);
                byId[file.Id] = file;
            }
        }

        using (SqliteCommand select = Command(connection, null, @"
            SELECT f.stored_file_id, f.id, e.id, e.name, e.private_to_user_id, e.book_id
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            WHERE s.library_id = @libraryId
            ORDER BY f.id", ("@libraryId", libraryId)))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                byId[reader.GetInt64(0)].Uses.Add(new FileUseData
                {
                    FileId = reader.GetInt64(1),
                    EditionId = reader.GetInt64(2),
                    EditionName = reader.GetString(3),
                    PrivateToUserId = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    BookId = reader.GetInt64(5),
                });
            }
        }
        return files;
    }

    public void MarkPresent(long storedFileId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        Execute(connection, null, "UPDATE stored_file SET missing_since = NULL WHERE id = @id", ("@id", storedFileId));
    }

    public void MarkMissing(long storedFileId, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        Execute(connection, null, "UPDATE stored_file SET missing_since = @now WHERE id = @id AND missing_since IS NULL",
            ("@id", storedFileId), ("@now", now));
    }

    public void MoveStoredFile(long storedFileId, string relativePath, long sizeBytes, long modifiedAt)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        Execute(connection, null, @"
            UPDATE stored_file SET relative_path = @path, size_bytes = @size, modified_at = @modifiedAt, missing_since = NULL
            WHERE id = @id",
            ("@id", storedFileId), ("@path", relativePath), ("@size", sizeBytes), ("@modifiedAt", modifiedAt));
    }

    public void UpdateChangedFile(ChangedFileData change)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        Execute(connection, transaction, @"
            UPDATE stored_file SET sha256 = @sha256, koreader_md5 = @md5, size_bytes = @size, modified_at = @modifiedAt,
                missing_since = NULL, text_length = NULL
            WHERE id = @id",
            ("@id", change.StoredFileId), ("@sha256", change.Sha256), ("@md5", change.KoreaderMd5),
            ("@size", change.SizeBytes), ("@modifiedAt", change.ModifiedAt));
        Execute(connection, transaction, "UPDATE file SET format = @format WHERE stored_file_id = @id",
            ("@id", change.StoredFileId), ("@format", ImportRepository.FormatToDbValue(change.Format)));
        Execute(connection, transaction, "DELETE FROM stored_file_resource WHERE stored_file_id = @id", ("@id", change.StoredFileId));
        foreach (StoredFileResourceData resource in change.Resources)
        {
            Execute(connection, transaction, @"
                INSERT INTO stored_file_resource (stored_file_id, resource_index, size_bytes, entry_name, width, height, double_page)
                VALUES (@id, @index, @size, @entryName, @width, @height, @doublePage)",
                ("@id", change.StoredFileId), ("@index", resource.ResourceIndex), ("@size", resource.SizeBytes),
                ("@entryName", resource.EntryName), ("@width", resource.Width), ("@height", resource.Height),
                ("@doublePage", resource.DoublePage ? 1 : 0));
        }
        transaction.Commit();
    }

    public void RemoveStoredFile(long storedFileId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM file WHERE stored_file_id = @id", ("@id", storedFileId));
        Execute(connection, transaction, "DELETE FROM stored_file WHERE id = @id", ("@id", storedFileId));
        transaction.Commit();
    }

    public RemovedFilesData RemoveMissingSince(long libraryId, long missingSince)
    {
        RemovedFilesData removed = new RemovedFilesData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using (SqliteCommand select = Command(connection, transaction, @"
            SELECT DISTINCT e.book_id FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            WHERE s.library_id = @libraryId AND s.missing_since <= @missingSince",
            ("@libraryId", libraryId), ("@missingSince", missingSince)))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                removed.BookIds.Add(reader.GetInt64(0));
            }
        }
        Execute(connection, transaction, @"
            DELETE FROM file WHERE stored_file_id IN (
                SELECT id FROM stored_file WHERE library_id = @libraryId AND missing_since <= @missingSince)",
            ("@libraryId", libraryId), ("@missingSince", missingSince));
        removed.Count = Execute(connection, transaction,
            "DELETE FROM stored_file WHERE library_id = @libraryId AND missing_since <= @missingSince",
            ("@libraryId", libraryId), ("@missingSince", missingSince));
        transaction.Commit();
        return removed;
    }

    public List<long> DeleteEmptyEditionsAndBooks(long libraryId)
    {
        List<long> books = new List<long>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        Execute(connection, transaction, @"
            DELETE FROM edition
            WHERE book_id IN (SELECT id FROM book WHERE library_id = @libraryId)
              AND NOT EXISTS (SELECT 1 FROM file f WHERE f.edition_id = edition.id)",
            ("@libraryId", libraryId));
        using (SqliteCommand delete = Command(connection, transaction, @"
            DELETE FROM book
            WHERE library_id = @libraryId
              AND NOT EXISTS (SELECT 1 FROM edition e WHERE e.book_id = book.id)
            RETURNING id",
            ("@libraryId", libraryId)))
        using (SqliteDataReader reader = delete.ExecuteReader())
        {
            while (reader.Read())
            {
                books.Add(reader.GetInt64(0));
            }
        }
        transaction.Commit();
        return books;
    }

    public List<long> PlaceComics(long libraryId, List<ComicBookPlacement> placements)
    {
        List<long> changed = new List<long>();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        foreach (ComicBookPlacement placement in placements)
        {
            ComicPlacementData comic = placement.Placement;
            long seriesEditionId = ImportRepository.SeriesEditionId(connection, transaction, libraryId, comic, now);
            bool numbered = comic.VolumeNumber != null || comic.ChapterNumber != null;
            // A Special's numbers are left alone: one set by hand in the app stays.
            string sql = numbered
                ? @"UPDATE book SET series_edition_id = @seriesEditionId, volume_number = @volume, volume_kind = @kind, chapter_number = @chapter
                    WHERE id = @bookId AND (series_edition_id IS NOT @seriesEditionId OR volume_number IS NOT @volume
                        OR volume_kind IS NOT @kind OR chapter_number IS NOT @chapter)"
                : @"UPDATE book SET series_edition_id = @seriesEditionId
                    WHERE id = @bookId AND series_edition_id IS NOT @seriesEditionId";
            int rows = Execute(connection, transaction, sql,
                ("@seriesEditionId", seriesEditionId), ("@volume", comic.VolumeNumber),
                ("@kind", ImportRepository.VolumeKindToDbValue(comic.VolumeKind)), ("@chapter", comic.ChapterNumber),
                ("@bookId", placement.BookId));
            if (rows > 0)
            {
                changed.Add(placement.BookId);
            }
        }
        transaction.Commit();
        return changed;
    }

    public void DeleteUnusedNames(long libraryId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        Execute(connection, transaction, @"
            DELETE FROM series_edition
            WHERE series_id IN (SELECT id FROM series WHERE library_id = @libraryId)
              AND NOT EXISTS (SELECT 1 FROM book b WHERE b.series_edition_id = series_edition.id)",
            ("@libraryId", libraryId));
        Execute(connection, transaction, @"
            DELETE FROM series
            WHERE library_id = @libraryId
              AND NOT EXISTS (SELECT 1 FROM book_series bs WHERE bs.series_id = series.id)
              AND NOT EXISTS (SELECT 1 FROM series_edition se WHERE se.series_id = series.id)",
            ("@libraryId", libraryId));
        Execute(connection, transaction, "DELETE FROM person WHERE NOT EXISTS (SELECT 1 FROM book_contributor bc WHERE bc.person_id = person.id)");
        Execute(connection, transaction, "DELETE FROM genre WHERE NOT EXISTS (SELECT 1 FROM book_genre bg WHERE bg.genre_id = genre.id)");
        Execute(connection, transaction, "DELETE FROM tag WHERE NOT EXISTS (SELECT 1 FROM book_tag bt WHERE bt.tag_id = tag.id)");
        transaction.Commit();
    }

    private static int Execute(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using SqliteCommand command = Command(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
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
}
