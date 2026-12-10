using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

// One import = one transaction. People, series, genres and tags are looked up by name
// first and inserted only when missing - plain SELECT-then-INSERT, which is safe inside
// the transaction (SQLite has one writer) and portable to other databases.
public sealed class ImportRepository : IImportRepository
{
    private readonly ConnectionManager _connectionManager;

    public ImportRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public ImportedIds Import(ImportData import)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        ImportedIds ids = new ImportedIds();

        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();

        ids.StoredFileId = InsertStoredFile(connection, transaction, import.StoredFile, now);
        foreach (StoredFileResourceData resource in import.Resources)
        {
            InsertResource(connection, transaction, ids.StoredFileId, resource);
        }

        if (import.ExistingEditionId != null)
        {
            ids.EditionId = import.ExistingEditionId.Value;
            ids.BookId = Scalar(connection, transaction, "SELECT book_id FROM edition WHERE id = @id", ("@id", ids.EditionId))
                ?? throw new InvalidOperationException($"Edition {ids.EditionId} doesn't exist.");
        }
        else
        {
            if (import.ExistingBookId != null)
            {
                ids.BookId = import.ExistingBookId.Value;
                long? libraryId = Scalar(connection, transaction, "SELECT library_id FROM book WHERE id = @id", ("@id", ids.BookId));
                if (libraryId != import.StoredFile.LibraryId)
                {
                    throw new InvalidOperationException($"Book {ids.BookId} isn't in library {import.StoredFile.LibraryId}.");
                }
            }
            else
            {
                ids.BookId = InsertBook(connection, transaction, import.StoredFile.LibraryId, import.Book, now);
                if (import.Comic != null)
                {
                    PlaceComic(connection, transaction, ids.BookId, import.StoredFile.LibraryId, import.Comic, now);
                }
            }
            if (import.Cover != null)
            {
                import.Edition.CoverId = InsertCover(connection, transaction, import.Cover, now);
            }
            ids.EditionId = InsertEdition(connection, transaction, ids.BookId, import.Edition, now);
        }

        if (import.Book != null)
        {
            InsertContributors(connection, transaction, ids.BookId, import.Contributors, now);
            InsertSeries(connection, transaction, ids.BookId, import.StoredFile.LibraryId, import.Series, now);
            InsertNamed(connection, transaction, ids.BookId, "genre", "book_genre", "genre_id", import.Genres);
            InsertNamed(connection, transaction, ids.BookId, "tag", "book_tag", "tag_id", import.Tags);
        }

        ids.FileId = Insert(connection, transaction, @"
            INSERT INTO file (edition_id, stored_file_id, format, created_at)
            VALUES (@editionId, @storedFileId, @format, @createdAt) RETURNING id",
            ("@editionId", ids.EditionId), ("@storedFileId", ids.StoredFileId),
            ("@format", FormatToDbValue(import.Format)), ("@createdAt", now));

        transaction.Commit();
        return ids;
    }

    public List<string> GetGenreNames()
    {
        List<string> names = new List<string>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT name FROM genre ORDER BY name";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }
        return names;
    }

    private static long InsertStoredFile(SqliteConnection connection, SqliteTransaction transaction, StoredFileData file, long now)
    {
        file.CreatedAt = file.CreatedAt == 0 ? now : file.CreatedAt;
        file.Id = Insert(connection, transaction, @"
            INSERT INTO stored_file (library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at, uploaded_by_user_id)
            VALUES (@libraryId, @relativePath, @sha256, @md5, @size, @modifiedAt, @createdAt, @uploadedBy) RETURNING id",
            ("@libraryId", file.LibraryId), ("@relativePath", file.RelativePath), ("@sha256", file.Sha256),
            ("@md5", file.KoreaderMd5), ("@size", file.SizeBytes), ("@modifiedAt", file.ModifiedAt), ("@createdAt", file.CreatedAt),
            ("@uploadedBy", file.UploadedByUserId));
        return file.Id;
    }

    private static void InsertResource(SqliteConnection connection, SqliteTransaction transaction, long storedFileId, StoredFileResourceData resource)
    {
        Execute(connection, transaction, @"
            INSERT INTO stored_file_resource (stored_file_id, resource_index, size_bytes, entry_name, width, height, double_page)
            VALUES (@storedFileId, @index, @size, @entryName, @width, @height, @doublePage)",
            ("@storedFileId", storedFileId), ("@index", resource.ResourceIndex), ("@size", resource.SizeBytes),
            ("@entryName", resource.EntryName), ("@width", resource.Width), ("@height", resource.Height),
            ("@doublePage", resource.DoublePage ? 1 : 0));
    }

    private static long InsertBook(SqliteConnection connection, SqliteTransaction transaction, long libraryId, BookData book, long now)
    {
        book.LibraryId = libraryId;
        book.CreatedAt = now;
        book.UpdatedAt = now;
        book.Id = Insert(connection, transaction, @"
            INSERT INTO book (library_id, title, sort_title, subtitle, description, reading_direction, created_at, updated_at)
            VALUES (@libraryId, @title, @sortTitle, @subtitle, @description, @readingDirection, @now, @now) RETURNING id",
            ("@libraryId", libraryId), ("@title", book.Title), ("@sortTitle", book.SortTitle),
            ("@subtitle", book.Subtitle), ("@description", book.Description),
            ("@readingDirection", ReadingDirectionToDbValue(book.ReadingDirection)), ("@now", now));
        return book.Id;
    }

    private static long InsertEdition(SqliteConnection connection, SqliteTransaction transaction, long bookId, EditionData edition, long now)
    {
        edition.BookId = bookId;
        edition.CreatedAt = now;
        edition.UpdatedAt = now;
        edition.Id = Insert(connection, transaction, @"
            INSERT INTO edition (book_id, name, private_to_user_id, publisher, published_year, isbn, language, page_count, cover_id, lookup_state, created_at, updated_at)
            VALUES (@bookId, @name, @privateTo, @publisher, @year, @isbn, @language, @pageCount, @coverId, @lookupState, @now, @now) RETURNING id",
            ("@bookId", bookId), ("@name", edition.Name), ("@privateTo", edition.PrivateToUserId), ("@coverId", edition.CoverId),
            ("@lookupState", LookupStateToDbValue(edition.LookupState)),
            ("@publisher", edition.Publisher), ("@year", edition.PublishedYear), ("@isbn", edition.Isbn),
            ("@language", edition.Language), ("@pageCount", edition.PageCount), ("@now", now));
        return edition.Id;
    }

    internal static long InsertCover(SqliteConnection connection, SqliteTransaction transaction, CoverData cover, long now)
    {
        cover.CreatedAt = cover.CreatedAt == 0 ? now : cover.CreatedAt;
        cover.Id = Insert(connection, transaction, @"
            INSERT INTO cover (public_id, source, width, height, processed_at, created_at)
            VALUES (@publicId, @source, @width, @height, @processedAt, @createdAt) RETURNING id",
            ("@publicId", cover.PublicId), ("@source", SourceToDbValue(cover.Source)),
            ("@width", cover.Width), ("@height", cover.Height), ("@processedAt", cover.ProcessedAt), ("@createdAt", cover.CreatedAt));
        return cover.Id;
    }

    internal static string LookupStateToDbValue(LookupState state)
    {
        string value;
        switch (state)
        {
            case LookupState.Pending:
                value = "pending";
                break;
            case LookupState.Matched:
                value = "matched";
                break;
            case LookupState.NotFound:
                value = "not_found";
                break;
            case LookupState.Failed:
                value = "failed";
                break;
            case LookupState.NoIsbn:
                value = "no_isbn";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }
        return value;
    }

    // Null stays null (not set).
    internal static string ReadingDirectionToDbValue(ReadingDirection? direction)
    {
        string value;
        switch (direction)
        {
            case null:
                value = null;
                break;
            case ReadingDirection.LeftToRight:
                value = "ltr";
                break;
            case ReadingDirection.RightToLeft:
                value = "rtl";
                break;
            case ReadingDirection.Vertical:
                value = "vertical";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(direction), direction, null);
        }
        return value;
    }

    internal static VolumeKind? VolumeKindFromDbValue(string value)
    {
        return value switch
        {
            "volume" => VolumeKind.Volume,
            "issue" => VolumeKind.Issue,
            _ => null,
        };
    }

    internal static ReadingDirection? ReadingDirectionFromDbValue(string value)
    {
        return value switch
        {
            "ltr" => ReadingDirection.LeftToRight,
            "rtl" => ReadingDirection.RightToLeft,
            "vertical" => ReadingDirection.Vertical,
            _ => null,
        };
    }

    internal static string SourceToDbValue(CoverSource source)
    {
        string value;
        switch (source)
        {
            case CoverSource.Embedded:
                value = "embedded";
                break;
            case CoverSource.Online:
                value = "online";
                break;
            case CoverSource.Upload:
                value = "upload";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(source), source, null);
        }
        return value;
    }

    // Sets a comic book's series edition (the series and series edition are found by name,
    // ignoring case, or created) and its numbers.
    internal static void PlaceComic(SqliteConnection connection, SqliteTransaction transaction, long bookId, long libraryId,
        ComicPlacementData comic, long now)
    {
        long seriesEditionId = SeriesEditionId(connection, transaction, libraryId, comic, now);
        Execute(connection, transaction, @"
            UPDATE book SET series_edition_id = @seriesEditionId, volume_number = @volume, volume_kind = @kind, chapter_number = @chapter
            WHERE id = @bookId",
            ("@seriesEditionId", seriesEditionId), ("@volume", comic.VolumeNumber), ("@kind", VolumeKindToDbValue(comic.VolumeKind)),
            ("@chapter", comic.ChapterNumber), ("@bookId", bookId));
    }

    internal static long SeriesEditionId(SqliteConnection connection, SqliteTransaction transaction, long libraryId,
        ComicPlacementData comic, long now)
    {
        long seriesId = Scalar(connection, transaction,
                "SELECT id FROM series WHERE library_id = @libraryId AND name = @name COLLATE NOCASE",
                ("@libraryId", libraryId), ("@name", comic.SeriesName))
            ?? Insert(connection, transaction, @"
                INSERT INTO series (library_id, name, sort_name, created_at) VALUES (@libraryId, @name, @sortName, @now) RETURNING id",
                ("@libraryId", libraryId), ("@name", comic.SeriesName), ("@sortName", comic.SeriesSortName ?? comic.SeriesName), ("@now", now));
        return Scalar(connection, transaction,
                "SELECT id FROM series_edition WHERE series_id = @seriesId AND name = @name COLLATE NOCASE",
                ("@seriesId", seriesId), ("@name", comic.SeriesEditionName))
            ?? Insert(connection, transaction, @"
                INSERT INTO series_edition (series_id, name, created_at) VALUES (@seriesId, @name, @now) RETURNING id",
                ("@seriesId", seriesId), ("@name", comic.SeriesEditionName), ("@now", now));
    }

    // Null stays null (no volume number).
    internal static string VolumeKindToDbValue(VolumeKind? kind)
    {
        string value;
        switch (kind)
        {
            case null:
                value = null;
                break;
            case VolumeKind.Volume:
                value = "volume";
                break;
            case VolumeKind.Issue:
                value = "issue";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
        return value;
    }

    internal static void InsertContributors(SqliteConnection connection, SqliteTransaction transaction, long bookId,
        List<ContributorData> contributors, long now)
    {
        int ordinal = 0;
        foreach (ContributorData contributor in contributors)
        {
            long personId = Scalar(connection, transaction, "SELECT id FROM person WHERE name = @name", ("@name", contributor.Name))
                ?? Insert(connection, transaction, @"
                    INSERT INTO person (name, sort_name, created_at) VALUES (@name, @sortName, @now) RETURNING id",
                    ("@name", contributor.Name), ("@sortName", contributor.SortName ?? contributor.Name), ("@now", now));
            Execute(connection, transaction, @"
                INSERT OR IGNORE INTO book_contributor (book_id, person_id, role, ordinal) VALUES (@bookId, @personId, @role, @ordinal)",
                ("@bookId", bookId), ("@personId", personId), ("@role", contributor.Role), ("@ordinal", ordinal));
            ordinal++;
        }
    }

    internal static void InsertSeries(SqliteConnection connection, SqliteTransaction transaction, long bookId, long libraryId,
        List<SeriesEntryData> series, long now)
    {
        foreach (SeriesEntryData entry in series)
        {
            long seriesId = Scalar(connection, transaction,
                    "SELECT id FROM series WHERE library_id = @libraryId AND name = @name COLLATE NOCASE",
                    ("@libraryId", libraryId), ("@name", entry.Name))
                ?? Insert(connection, transaction, @"
                    INSERT INTO series (library_id, name, sort_name, created_at) VALUES (@libraryId, @name, @sortName, @now) RETURNING id",
                    ("@libraryId", libraryId), ("@name", entry.Name), ("@sortName", entry.SortName ?? entry.Name), ("@now", now));
            Execute(connection, transaction, @"
                INSERT OR IGNORE INTO book_series (book_id, series_id, position) VALUES (@bookId, @seriesId, @position)",
                ("@bookId", bookId), ("@seriesId", seriesId), ("@position", entry.Position));
        }
    }

    // Genres and tags: a name table plus a link table.
    internal static void InsertNamed(SqliteConnection connection, SqliteTransaction transaction, long bookId,
        string table, string linkTable, string linkColumn, List<string> names)
    {
        foreach (string name in names)
        {
            long id = Scalar(connection, transaction, $"SELECT id FROM {table} WHERE name = @name", ("@name", name))
                ?? Insert(connection, transaction, $"INSERT INTO {table} (name) VALUES (@name) RETURNING id", ("@name", name));
            Execute(connection, transaction, $"INSERT OR IGNORE INTO {linkTable} (book_id, {linkColumn}) VALUES (@bookId, @id)",
                ("@bookId", bookId), ("@id", id));
        }
    }

    internal static string FormatToDbValue(FileFormat format)
    {
        string value;
        switch (format)
        {
            case FileFormat.Epub:
                value = "epub";
                break;
            case FileFormat.Azw3:
                value = "azw3";
                break;
            case FileFormat.Mobi:
                value = "mobi";
                break;
            case FileFormat.Cbz:
                value = "cbz";
                break;
            case FileFormat.Pdf:
                value = "pdf";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
        return value;
    }

    internal static long Insert(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using SqliteCommand command = Command(connection, transaction, sql, parameters);
        return (long)command.ExecuteScalar();
    }

    internal static long? Scalar(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using SqliteCommand command = Command(connection, transaction, sql, parameters);
        object value = command.ExecuteScalar();
        return value == null || value is DBNull ? null : (long)value;
    }

    internal static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using SqliteCommand command = Command(connection, transaction, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction transaction, string sql, (string Name, object Value)[] parameters)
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
