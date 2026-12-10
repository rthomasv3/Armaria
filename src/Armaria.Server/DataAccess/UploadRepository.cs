using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class UploadRepository : IUploadRepository
{
    // Every stored file with the file rows using it; a stored file nothing uses still gets
    // one row.
    private const string FileSql = @"
        SELECT s.id, s.relative_path, s.missing_since, f.id, f.format, e.id, e.name, e.private_to_user_id, b.id, b.title
        FROM stored_file s
        LEFT JOIN file f ON f.stored_file_id = s.id
        LEFT JOIN edition e ON e.id = f.edition_id
        LEFT JOIN book b ON b.id = e.book_id";

    private const string BookSql = "SELECT b.id, b.library_id, b.title FROM book b";

    private readonly ConnectionManager _connectionManager;

    public UploadRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public List<UploadMatchFileData> FindSameFile(long libraryId, string sha256)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        return ReadFiles(connection, FileSql + @"
            WHERE s.library_id = @libraryId AND s.sha256 = @sha256 AND s.missing_since IS NULL
            ORDER BY s.id, f.id", ("@libraryId", libraryId), ("@sha256", sha256));
    }

    public List<UploadMatchBookData> FindBooksByTitle(long libraryId, string title)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        return ReadBooks(connection, BookSql + @"
            WHERE b.library_id = @libraryId AND b.title = @title COLLATE NOCASE
            ORDER BY b.id", ("@libraryId", libraryId), ("@title", title));
    }

    public UploadMatchBookData GetBook(long bookId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        List<UploadMatchBookData> books = ReadBooks(connection, BookSql + " WHERE b.id = @id", ("@id", bookId));
        return books.Count == 0 ? null : books[0];
    }

    public List<UploadMatchFileData> GetFilesInFolder(long libraryId, string folder)
    {
        // Everything below the folder is one range of the (library, path) index: '0' is the
        // character after '/'.
        string from = folder + "/";
        string to = folder + "0";
        using SqliteConnection connection = _connectionManager.CreateConnection();
        List<UploadMatchFileData> below = ReadFiles(connection, FileSql + @"
            WHERE s.library_id = @libraryId AND s.relative_path >= @from AND s.relative_path < @to
            ORDER BY s.id, f.id", ("@libraryId", libraryId), ("@from", from), ("@to", to));
        return below.FindAll(file => file.RelativePath.IndexOf('/', from.Length) < 0);
    }

    public string FindSeriesName(long libraryId, string name)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = Command(connection, "SELECT name FROM series WHERE library_id = @libraryId AND name = @name COLLATE NOCASE",
            ("@libraryId", libraryId), ("@name", name));
        return select.ExecuteScalar() as string;
    }

    public List<UploadMatchBookData> FindComics(long libraryId, string seriesName, string seriesEditionName, double? volumeNumber, double? chapterNumber)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        return ReadBooks(connection, BookSql + @"
            JOIN series_edition se ON se.id = b.series_edition_id
            JOIN series sr ON sr.id = se.series_id
            WHERE sr.library_id = @libraryId AND sr.name = @series COLLATE NOCASE AND se.name = @edition COLLATE NOCASE
              AND b.volume_number IS @volume AND b.chapter_number IS @chapter
            ORDER BY b.id",
            ("@libraryId", libraryId), ("@series", seriesName), ("@edition", seriesEditionName),
            ("@volume", volumeNumber), ("@chapter", chapterNumber));
    }

    private static List<UploadMatchBookData> ReadBooks(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        List<UploadMatchBookData> books = new List<UploadMatchBookData>();
        using (SqliteCommand select = Command(connection, sql, parameters))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                books.Add(new UploadMatchBookData { Id = reader.GetInt64(0), LibraryId = reader.GetInt64(1), Title = reader.GetString(2) });
            }
        }

        foreach (UploadMatchBookData book in books)
        {
            using (SqliteCommand select = Command(connection, @"
                SELECT p.name FROM book_contributor c JOIN person p ON p.id = c.person_id
                WHERE c.book_id = @id AND c.role = 'aut' ORDER BY c.ordinal", ("@id", book.Id)))
            using (SqliteDataReader reader = select.ExecuteReader())
            {
                while (reader.Read())
                {
                    book.Authors.Add(reader.GetString(0));
                }
            }
            book.Files.AddRange(ReadFiles(connection, FileSql + " WHERE b.id = @id ORDER BY s.id, f.id", ("@id", book.Id)));
        }
        return books;
    }

    private static List<UploadMatchFileData> ReadFiles(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        List<UploadMatchFileData> files = new List<UploadMatchFileData>();
        using SqliteCommand select = Command(connection, sql, parameters);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            UploadMatchFileData file = new UploadMatchFileData
            {
                StoredFileId = reader.GetInt64(0),
                RelativePath = reader.GetString(1),
                MissingSince = reader.IsDBNull(2) ? null : reader.GetInt64(2),
            };
            if (!reader.IsDBNull(3))
            {
                file.FileId = reader.GetInt64(3);
                file.Format = MetadataRepository.ParseFormat(reader.GetString(4));
                file.EditionId = reader.GetInt64(5);
                file.EditionName = reader.GetString(6);
                file.PrivateToUserId = reader.IsDBNull(7) ? null : reader.GetInt64(7);
                file.BookId = reader.GetInt64(8);
                file.BookTitle = reader.GetString(9);
            }
            files.Add(file);
        }
        return files;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }
}
