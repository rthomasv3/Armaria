using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class LibraryRepository : ILibraryRepository
{
    private const string SelectSql = "SELECT id, name, root_path, type, created_at FROM library";

    private readonly ConnectionManager _connectionManager;

    public LibraryRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public List<LibraryData> GetAll()
    {
        List<LibraryData> libraries = new List<LibraryData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " ORDER BY name COLLATE NOCASE, id";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            libraries.Add(ReadLibrary(reader));
        }
        return libraries;
    }

    public LibraryData Get(long id)
    {
        LibraryData library = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " WHERE id = @id";
        select.Parameters.AddWithValue("@id", id);
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            library = ReadLibrary(reader);
        }
        return library;
    }

    public bool HasFiles(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT EXISTS (SELECT 1 FROM stored_file WHERE library_id = @id AND missing_since IS NULL)";
        select.Parameters.AddWithValue("@id", id);
        return (long)select.ExecuteScalar() != 0;
    }

    public List<LibraryData> GetVisible(long userId)
    {
        List<LibraryData> libraries = new List<LibraryData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " l WHERE " + BookVisibility.VisibleLibraryRow + " ORDER BY name COLLATE NOCASE, id";
        select.Parameters.AddWithValue("@userId", userId);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            libraries.Add(ReadLibrary(reader));
        }
        return libraries;
    }

    public LibraryData GetVisible(long id, long userId)
    {
        LibraryData library = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = SelectSql + " l WHERE l.id = @id AND " + BookVisibility.VisibleLibraryRow;
        select.Parameters.AddWithValue("@id", id);
        select.Parameters.AddWithValue("@userId", userId);
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            library = ReadLibrary(reader);
        }
        return library;
    }

    public long Add(LibraryData library)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand insert = connection.CreateCommand();
        insert.CommandText = @"
            INSERT INTO library (name, root_path, type, created_at)
            VALUES (@name, @rootPath, @type, @createdAt)
            RETURNING id";
        if (library.CreatedAt == 0)
        {
            library.CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        insert.Parameters.AddWithValue("@name", library.Name);
        insert.Parameters.AddWithValue("@rootPath", library.RootPath);
        insert.Parameters.AddWithValue("@type", ToDbValue(library.Type));
        insert.Parameters.AddWithValue("@createdAt", library.CreatedAt);
        library.Id = (long)insert.ExecuteScalar();
        return library.Id;
    }

    public void Update(LibraryData library)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand update = connection.CreateCommand();
        update.CommandText = "UPDATE library SET name = @name, root_path = @rootPath WHERE id = @id";
        update.Parameters.AddWithValue("@name", library.Name);
        update.Parameters.AddWithValue("@rootPath", library.RootPath);
        update.Parameters.AddWithValue("@id", library.Id);
        update.ExecuteNonQuery();
    }

    public bool Delete(long id)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM library WHERE id = @id";
        delete.Parameters.AddWithValue("@id", id);
        return delete.ExecuteNonQuery() > 0;
    }

    private static LibraryData ReadLibrary(SqliteDataReader reader)
    {
        return new LibraryData
        {
            Id = reader.GetInt64(0),
            Name = reader.GetString(1),
            RootPath = reader.GetString(2),
            Type = FromDbValue(reader.GetString(3)),
            CreatedAt = reader.GetInt64(4),
        };
    }

    // Stored as readable text (the column has a CHECK constraint), not the enum's number.
    private static string ToDbValue(LibraryType type)
    {
        string value;
        switch (type)
        {
            case LibraryType.Books:
                value = "books";
                break;
            case LibraryType.Comics:
                value = "comics";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
        return value;
    }

    // The type of the library a file (aliased f) is stored in, for the rules that go by it
    // (FileClassifier.ReadsAsPages): read the column with FromDbValue.
    internal const string TypeOfFile =
        "(SELECT tl.type FROM stored_file ts JOIN library tl ON tl.id = ts.library_id WHERE ts.id = f.stored_file_id)";

    internal static LibraryType FromDbValue(string value)
    {
        LibraryType type;
        switch (value)
        {
            case "books":
                type = LibraryType.Books;
                break;
            case "comics":
                type = LibraryType.Comics;
                break;
            default:
                throw new InvalidOperationException($"Unknown library type '{value}' in the database.");
        }
        return type;
    }
}
