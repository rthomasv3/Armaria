using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class MetadataRepository : IMetadataRepository
{
    private const string VisibleEdition = "(e.private_to_user_id IS NULL OR e.private_to_user_id = @userId)";

    private readonly ConnectionManager _connectionManager;

    public MetadataRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public BookDetailsData GetVisible(long bookId, long userId)
    {
        BookDetailsData book = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();

        using (SqliteCommand select = Command(connection, $@"
            SELECT b.id, b.library_id, b.title, b.sort_title, b.subtitle, b.description, b.updated_at
            FROM book b
            WHERE b.id = @bookId AND EXISTS (SELECT 1 FROM edition e WHERE e.book_id = b.id AND {VisibleEdition})",
            bookId, userId))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            if (reader.Read())
            {
                book = new BookDetailsData
                {
                    Id = reader.GetInt64(0),
                    LibraryId = reader.GetInt64(1),
                    Title = reader.GetString(2),
                    SortTitle = reader.GetString(3),
                    Subtitle = reader.IsDBNull(4) ? null : reader.GetString(4),
                    Description = reader.IsDBNull(5) ? null : reader.GetString(5),
                    UpdatedAt = reader.GetInt64(6),
                };
            }
        }

        if (book != null)
        {
            ReadOrganisation(connection, book);
            ReadEditions(connection, book, userId);
            book.Comic = ComicRepository.ReadPlace(connection, book.Id, userId);
        }
        return book;
    }

    public bool UpdateBook(long bookId, BookMetadataData metadata, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        bool saved = WriteBook(connection, transaction, bookId, metadata, now);
        if (saved)
        {
            DeleteUnusedNames(connection, transaction);
            transaction.Commit();
        }
        return saved;
    }

    public bool UpdateEdition(long editionId, EditionMetadataData metadata, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        bool saved = WriteEdition(connection, transaction, editionId, metadata, null, now);
        transaction.Commit();
        return saved;
    }

    public bool SaveMatch(long bookId, BookMetadataData book, long editionId, EditionMetadataData edition, string openLibraryKey,
        CoverData cover, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        bool saved = ImportRepository.Scalar(connection, transaction,
            "SELECT 1 FROM edition WHERE id = @id AND book_id = @bookId", ("@id", editionId), ("@bookId", bookId)) != null;
        if (saved)
        {
            edition.NewLookupState = LookupState.Matched;
            WriteBook(connection, transaction, bookId, book, now);
            WriteEdition(connection, transaction, editionId, edition, openLibraryKey, now);
            if (cover != null)
            {
                long coverId = ImportRepository.InsertCover(connection, transaction, cover, now);
                ImportRepository.Execute(connection, transaction,
                    "UPDATE edition SET cover_id = @coverId WHERE id = @id", ("@coverId", coverId), ("@id", editionId));
            }
            DeleteUnusedNames(connection, transaction);
            transaction.Commit();
        }
        return saved;
    }

    public bool SetCover(long editionId, CoverData cover, long now)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        bool exists = ImportRepository.Scalar(connection, transaction, "SELECT 1 FROM edition WHERE id = @id", ("@id", editionId)) != null;
        if (exists)
        {
            long? coverId = cover == null ? null : ImportRepository.InsertCover(connection, transaction, cover, now);
            ImportRepository.Execute(connection, transaction,
                "UPDATE edition SET cover_id = @coverId, updated_at = @now WHERE id = @id",
                ("@coverId", coverId), ("@now", now), ("@id", editionId));
            transaction.Commit();
        }
        return exists;
    }

    public List<EditionFileData> GetFiles(long editionId)
    {
        List<EditionFileData> files = new List<EditionFileData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT l.root_path, s.relative_path, f.format, s.missing_since IS NOT NULL
            FROM file f
            JOIN stored_file s ON s.id = f.stored_file_id
            JOIN library l ON l.id = s.library_id
            WHERE f.edition_id = @id
            ORDER BY f.id";
        select.Parameters.AddWithValue("@id", editionId);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            files.Add(new EditionFileData
            {
                LibraryRoot = reader.GetString(0),
                RelativePath = reader.GetString(1),
                Format = ParseFormat(reader.GetString(2)),
                Missing = reader.GetBoolean(3),
            });
        }
        return files;
    }

    private static bool WriteBook(SqliteConnection connection, SqliteTransaction transaction, long bookId, BookMetadataData metadata, long now)
    {
        long? libraryId = ImportRepository.Scalar(connection, transaction,
            "SELECT library_id FROM book WHERE id = @id", ("@id", bookId));
        if (libraryId != null)
        {
            ImportRepository.Execute(connection, transaction, @"
                UPDATE book SET title = @title, sort_title = @sortTitle, subtitle = @subtitle,
                    description = @description, updated_at = @now
                WHERE id = @id",
                ("@title", metadata.Title), ("@sortTitle", metadata.SortTitle), ("@subtitle", metadata.Subtitle),
                ("@description", metadata.Description), ("@now", now), ("@id", bookId));

            foreach (string table in new[] { "book_contributor", "book_series", "book_genre", "book_tag" })
            {
                ImportRepository.Execute(connection, transaction, $"DELETE FROM {table} WHERE book_id = @id", ("@id", bookId));
            }
            ImportRepository.InsertContributors(connection, transaction, bookId, metadata.Contributors, now);
            ImportRepository.InsertSeries(connection, transaction, bookId, libraryId.Value, metadata.Series, now);
            ImportRepository.InsertNamed(connection, transaction, bookId, "genre", "book_genre", "genre_id", metadata.Genres);
            ImportRepository.InsertNamed(connection, transaction, bookId, "tag", "book_tag", "tag_id", metadata.Tags);
            if (metadata.Comic != null)
            {
                WriteComic(connection, transaction, bookId, metadata.Comic);
            }
        }
        return libraryId != null;
    }

    // Only books in a series edition (comics). A volume number keeps the book's kind; a book
    // that had none (a Special) takes the kind most of its series edition has, else volume.
    private static void WriteComic(SqliteConnection connection, SqliteTransaction transaction, long bookId, ComicMetadataData comic)
    {
        ImportRepository.Execute(connection, transaction, @"
            UPDATE book SET volume_number = @volume, chapter_number = @chapter, reading_direction = @direction,
                volume_kind = CASE WHEN @volume IS NULL THEN NULL ELSE COALESCE(volume_kind,
                    (SELECT x.volume_kind FROM book x WHERE x.series_edition_id = book.series_edition_id AND x.volume_kind IS NOT NULL
                     GROUP BY x.volume_kind ORDER BY COUNT(*) DESC LIMIT 1), 'volume') END
            WHERE id = @id AND series_edition_id IS NOT NULL",
            ("@volume", comic.VolumeNumber), ("@chapter", comic.ChapterNumber),
            ("@direction", ImportRepository.ReadingDirectionToDbValue(comic.ReadingDirection)), ("@id", bookId));
    }

    // openLibraryKey: set (with the lookup state) when this is a match; null leaves it.
    private static bool WriteEdition(SqliteConnection connection, SqliteTransaction transaction, long editionId,
        EditionMetadataData metadata, string openLibraryKey, long now)
    {
        using SqliteCommand update = connection.CreateCommand();
        update.Transaction = transaction;
        string lookup = metadata.NewLookupState == null ? ""
            : metadata.NewLookupState == LookupState.Matched ? ", lookup_state = @lookupState, lookup_at = @now"
            : ", lookup_state = @lookupState, lookup_at = NULL";
        string key = openLibraryKey == null ? "" : ", openlibrary_key = @key";
        update.CommandText = $@"
            UPDATE edition SET publisher = @publisher, published_year = @year, isbn = @isbn, language = @language,
                page_count = @pageCount, updated_at = @now{lookup}{key}
            WHERE id = @id";
        update.Parameters.AddWithValue("@publisher", (object)metadata.Publisher ?? DBNull.Value);
        update.Parameters.AddWithValue("@year", (object)metadata.PublishedYear ?? DBNull.Value);
        update.Parameters.AddWithValue("@isbn", (object)metadata.Isbn ?? DBNull.Value);
        update.Parameters.AddWithValue("@language", (object)metadata.Language ?? DBNull.Value);
        update.Parameters.AddWithValue("@pageCount", (object)metadata.PageCount ?? DBNull.Value);
        update.Parameters.AddWithValue("@now", now);
        update.Parameters.AddWithValue("@id", editionId);
        if (metadata.NewLookupState != null)
        {
            update.Parameters.AddWithValue("@lookupState", ImportRepository.LookupStateToDbValue(metadata.NewLookupState.Value));
        }
        if (openLibraryKey != null)
        {
            update.Parameters.AddWithValue("@key", openLibraryKey);
        }
        return update.ExecuteNonQuery() == 1;
    }

    // Names nothing refers to any more, after an edit replaced a book's lists. A series that
    // a comic series edition still uses is kept.
    private static void DeleteUnusedNames(SqliteConnection connection, SqliteTransaction transaction)
    {
        ImportRepository.Execute(connection, transaction,
            "DELETE FROM person WHERE NOT EXISTS (SELECT 1 FROM book_contributor bc WHERE bc.person_id = person.id)");
        ImportRepository.Execute(connection, transaction, @"
            DELETE FROM series WHERE NOT EXISTS (SELECT 1 FROM book_series bs WHERE bs.series_id = series.id)
                AND NOT EXISTS (SELECT 1 FROM series_edition se WHERE se.series_id = series.id)");
        ImportRepository.Execute(connection, transaction,
            "DELETE FROM genre WHERE NOT EXISTS (SELECT 1 FROM book_genre bg WHERE bg.genre_id = genre.id)");
        ImportRepository.Execute(connection, transaction,
            "DELETE FROM tag WHERE NOT EXISTS (SELECT 1 FROM book_tag bt WHERE bt.tag_id = tag.id)");
    }

    private static void ReadOrganisation(SqliteConnection connection, BookDetailsData book)
    {
        using (SqliteCommand select = Command(connection, @"
            SELECT p.name, p.sort_name, bc.role, p.id FROM book_contributor bc JOIN person p ON p.id = bc.person_id
            WHERE bc.book_id = @bookId ORDER BY bc.ordinal, p.name", book.Id, 0))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                book.Contributors.Add(new ContributorData
                {
                    Name = reader.GetString(0),
                    SortName = reader.GetString(1),
                    Role = reader.GetString(2),
                    Id = reader.GetInt64(3),
                });
            }
        }

        using (SqliteCommand select = Command(connection, @"
            SELECT s.name, s.sort_name, bs.position, s.id FROM book_series bs JOIN series s ON s.id = bs.series_id
            WHERE bs.book_id = @bookId ORDER BY s.sort_name COLLATE NOCASE", book.Id, 0))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                book.Series.Add(new SeriesEntryData
                {
                    Name = reader.GetString(0),
                    SortName = reader.GetString(1),
                    Position = reader.IsDBNull(2) ? null : reader.GetDouble(2),
                    Id = reader.GetInt64(3),
                });
            }
        }

        ReadNames(connection, book.Id, "genre", book.Genres);
        ReadNames(connection, book.Id, "tag", book.Tags);
    }

    private static void ReadNames(SqliteConnection connection, long bookId, string table, List<string> names)
    {
        using SqliteCommand select = Command(connection, $@"
            SELECT t.name FROM book_{table} l JOIN {table} t ON t.id = l.{table}_id
            WHERE l.book_id = @bookId ORDER BY t.name COLLATE NOCASE", bookId, 0);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }
    }

    private static void ReadEditions(SqliteConnection connection, BookDetailsData book, long userId)
    {
        Dictionary<long, EditionDetailsData> byId = new Dictionary<long, EditionDetailsData>();
        using (SqliteCommand select = Command(connection, $@"
            SELECT e.id, e.name, e.private_to_user_id, e.publisher, e.published_year, e.isbn, e.language, e.page_count,
                   e.cover_id, e.lookup_state, e.created_at, e.updated_at,
                   c.public_id, e.openlibrary_key, c.source, c.width, c.height
            FROM edition e
            LEFT JOIN cover c ON c.id = e.cover_id AND c.processed_at IS NOT NULL
            WHERE e.book_id = @bookId AND {VisibleEdition}
            ORDER BY e.id", book.Id, userId))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                EditionDetailsData edition = new EditionDetailsData
                {
                    Edition = new EditionData
                    {
                        Id = reader.GetInt64(0),
                        BookId = book.Id,
                        Name = reader.GetString(1),
                        PrivateToUserId = reader.IsDBNull(2) ? null : reader.GetInt64(2),
                        Publisher = reader.IsDBNull(3) ? null : reader.GetString(3),
                        PublishedYear = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                        Isbn = reader.IsDBNull(5) ? null : reader.GetString(5),
                        Language = reader.IsDBNull(6) ? null : reader.GetString(6),
                        PageCount = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                        CoverId = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                        LookupState = ParseLookupState(reader.GetString(9)),
                        CreatedAt = reader.GetInt64(10),
                        UpdatedAt = reader.GetInt64(11),
                        OpenLibraryKey = reader.IsDBNull(13) ? null : reader.GetString(13),
                    },
                    CoverPublicId = reader.IsDBNull(12) ? null : reader.GetString(12),
                    CoverSource = reader.IsDBNull(14) ? null : ParseCoverSource(reader.GetString(14)),
                    CoverWidth = reader.IsDBNull(15) ? null : reader.GetInt32(15),
                    CoverHeight = reader.IsDBNull(16) ? null : reader.GetInt32(16),
                };
                book.Editions.Add(edition);
                byId[edition.Edition.Id] = edition;
            }
        }

        using (SqliteCommand select = Command(connection, $@"
            SELECT f.edition_id, f.format, f.id, s.size_bytes, s.missing_since IS NOT NULL
            FROM file f JOIN edition e ON e.id = f.edition_id JOIN stored_file s ON s.id = f.stored_file_id
            WHERE e.book_id = @bookId AND {VisibleEdition}
            ORDER BY f.id", book.Id, userId))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                byId[reader.GetInt64(0)].Files.Add(new EditionFileSummaryData
                {
                    Format = ParseFormat(reader.GetString(1)),
                    Id = reader.GetInt64(2),
                    SizeBytes = reader.GetInt64(3),
                    Missing = reader.GetBoolean(4),
                });
            }
        }
    }

    internal static LookupState ParseLookupState(string value)
    {
        LookupState state;
        switch (value)
        {
            case "pending":
                state = LookupState.Pending;
                break;
            case "matched":
                state = LookupState.Matched;
                break;
            case "not_found":
                state = LookupState.NotFound;
                break;
            case "failed":
                state = LookupState.Failed;
                break;
            case "no_isbn":
                state = LookupState.NoIsbn;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(value), value, null);
        }
        return state;
    }

    private static CoverSource ParseCoverSource(string value)
    {
        return value switch
        {
            "embedded" => Data.CoverSource.Embedded,
            "online" => Data.CoverSource.Online,
            _ => Data.CoverSource.Upload,
        };
    }

    internal static FileFormat ParseFormat(string value)
    {
        FileFormat format;
        switch (value)
        {
            case "epub":
                format = FileFormat.Epub;
                break;
            case "azw3":
                format = FileFormat.Azw3;
                break;
            case "mobi":
                format = FileFormat.Mobi;
                break;
            case "cbz":
                format = FileFormat.Cbz;
                break;
            case "pdf":
                format = FileFormat.Pdf;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(value), value, null);
        }
        return format;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, long bookId, long userId)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@bookId", bookId);
        command.Parameters.AddWithValue("@userId", userId);
        return command;
    }
}
