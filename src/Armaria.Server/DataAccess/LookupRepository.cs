using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class LookupRepository : ILookupRepository
{
    private readonly ConnectionManager _connectionManager;

    public LookupRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public int RetryFailed()
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE edition SET lookup_state = 'pending' WHERE lookup_state = 'failed'";
        return update.ExecuteNonQuery();
    }

    public List<LookupCandidateData> GetPending(int limit)
    {
        List<LookupCandidateData> pending = new List<LookupCandidateData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT e.id, e.book_id, e.isbn, e.cover_id IS NOT NULL
            FROM edition e
            JOIN book b ON b.id = e.book_id
            JOIN library l ON l.id = b.library_id
            WHERE e.lookup_state = 'pending' AND l.type = 'books'
            ORDER BY e.id
            LIMIT @limit";
        select.Parameters.AddWithValue("@limit", limit);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            pending.Add(new LookupCandidateData
            {
                EditionId = reader.GetInt64(0),
                BookId = reader.GetInt64(1),
                Isbn = reader.IsDBNull(2) ? null : reader.GetString(2),
                HasCover = reader.GetBoolean(3),
            });
        }
        return pending;
    }

    public void SetState(IReadOnlyCollection<long> editionIds, LookupState state, long now)
    {
        if (editionIds.Count > 0)
        {
            using SqliteConnection connection = _connectionManager.CreateConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            foreach (long id in editionIds)
            {
                ImportRepository.Execute(connection, transaction,
                    "UPDATE edition SET lookup_state = @state, lookup_at = @now WHERE id = @id",
                    ("@state", ImportRepository.LookupStateToDbValue(state)), ("@now", now), ("@id", id));
            }
            transaction.Commit();
        }
    }

    public bool Fill(LookupFillData fill, LookupState state, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();

        long? bookId = ImportRepository.Scalar(connection, transaction,
            "SELECT book_id FROM edition WHERE id = @id", ("@id", fill.EditionId));
        if (bookId != null)
        {
            FillBook(connection, transaction, bookId.Value, fill, now);

            if (fill.Cover != null)
            {
                long? current = ImportRepository.Scalar(connection, transaction,
                    "SELECT cover_id FROM edition WHERE id = @id", ("@id", fill.EditionId));
                if (current == null)
                {
                    long coverId = ImportRepository.InsertCover(connection, transaction, fill.Cover, now);
                    ImportRepository.Execute(connection, transaction,
                        "UPDATE edition SET cover_id = @coverId WHERE id = @id", ("@coverId", coverId), ("@id", fill.EditionId));
                }
            }

            ImportRepository.Execute(connection, transaction, @"
                UPDATE edition
                SET publisher = COALESCE(publisher, @publisher),
                    published_year = COALESCE(published_year, @year),
                    page_count = COALESCE(page_count, @pageCount),
                    openlibrary_key = COALESCE(@key, openlibrary_key),
                    lookup_state = @state,
                    lookup_at = @now,
                    updated_at = @now
                WHERE id = @id",
                ("@publisher", fill.Publisher), ("@year", fill.PublishedYear), ("@pageCount", fill.PageCount), ("@key", fill.OpenLibraryKey),
                ("@state", ImportRepository.LookupStateToDbValue(state)), ("@now", now), ("@id", fill.EditionId));
            transaction.Commit();
        }
        return bookId != null;
    }

    private static void FillBook(SqliteConnection connection, SqliteTransaction transaction, long bookId, LookupFillData fill, long now)
    {
        if (fill.Description != null)
        {
            ImportRepository.Execute(connection, transaction, @"
                UPDATE book SET description = @description, updated_at = @now
                WHERE id = @id AND (description IS NULL OR TRIM(description) = '')",
                ("@description", fill.Description), ("@now", now), ("@id", bookId));
        }
        if (fill.Genres.Count > 0 && !HasAny(connection, transaction, "book_genre", bookId))
        {
            ImportRepository.InsertNamed(connection, transaction, bookId, "genre", "book_genre", "genre_id", fill.Genres);
        }
        if (fill.Tags.Count > 0 && !HasAny(connection, transaction, "book_tag", bookId))
        {
            ImportRepository.InsertNamed(connection, transaction, bookId, "tag", "book_tag", "tag_id", fill.Tags);
        }
    }

    private static bool HasAny(SqliteConnection connection, SqliteTransaction transaction, string linkTable, long bookId)
    {
        return ImportRepository.Scalar(connection, transaction,
            $"SELECT 1 FROM {linkTable} WHERE book_id = @id LIMIT 1", ("@id", bookId)) != null;
    }
}
