using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Checks the constraints the design relies on, against the real migration.
public sealed class CoreSchemaTests
{
    [Fact]
    public void Migration_CreatesEveryTable()
    {
        using InMemoryDatabase db = new InMemoryDatabase();

        List<string> tables = Query(db, "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name");

        Assert.Equal(new[]
        {
            "app_user", "book", "book_contributor", "book_genre", "book_series", "book_tag", "bookmark", "cover",
            "device", "edition", "file", "genre", "koreader_last_push", "library", "person", "progress",
            "reading_settings", "reading_speed", "reading_status", "schema_version", "series", "series_edition", "session", "stored_file",
            "stored_file_resource", "tag",
        }, tables);
    }

    [Fact]
    public void ForeignKeys_AreEnforced()
    {
        using InMemoryDatabase db = new InMemoryDatabase();

        Assert.Equal("1", Query(db, "PRAGMA foreign_keys")[0]);
        Assert.Throws<SqliteException>(() => Execute(db, "INSERT INTO book (library_id, title, sort_title, created_at, updated_at) VALUES (999, 't', 't', 0, 0)"));
    }

    [Fact]
    public void EnumColumns_RejectUnknownValues()
    {
        using InMemoryDatabase db = new InMemoryDatabase();

        Assert.Throws<SqliteException>(() => Execute(db, "INSERT INTO library (name, root_path, type, created_at) VALUES ('x', '/x', 'magazines', 0)"));
        Assert.Throws<SqliteException>(() => Execute(db, "INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('a', 'h', 'owner', 0)"));
    }

    [Fact]
    public void Username_IsUniqueIgnoringCase()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        Execute(db, "INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('Robert', 'h', 'admin', 0)");

        Assert.Throws<SqliteException>(() => Execute(db, "INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('robert', 'h', 'user', 0)"));
    }

    [Fact]
    public void StoredFile_CannotBeDeletedWhileAFileReferencesIt()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        SeedBookWithFile(db);

        Assert.Throws<SqliteException>(() => Execute(db, "DELETE FROM stored_file WHERE id = 1"));
    }

    [Fact]
    public void DeletingABook_RemovesEditionsAndFiles_ButKeepsTheStoredFile()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        SeedBookWithFile(db);

        Execute(db, "DELETE FROM book WHERE id = 1");

        Assert.Equal("0", Query(db, "SELECT COUNT(*) FROM edition")[0]);
        Assert.Equal("0", Query(db, "SELECT COUNT(*) FROM file")[0]);
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM stored_file")[0]);
    }

    [Fact]
    public void TwoPrivateEditions_CanShareOneStoredFile()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        SeedBookWithFile(db);
        Execute(db, @"
            INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('b', 'h', 'user', 0);
            INSERT INTO book (library_id, title, sort_title, created_at, updated_at) VALUES (1, 'Dune', 'Dune', 0, 0);
            INSERT INTO edition (book_id, private_to_user_id, created_at, updated_at) VALUES (2, 2, 0, 0);
            INSERT INTO file (edition_id, stored_file_id, format, created_at) VALUES (2, 1, 'epub', 0);");

        Assert.Equal("2", Query(db, "SELECT COUNT(*) FROM file WHERE stored_file_id = 1")[0]);
    }

    [Fact]
    public void RevokingADevice_EndsItsSessions_AndKeepsProgress()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        SeedBookWithFile(db);
        Execute(db, @"
            INSERT INTO device (user_id, name, type, created_at) VALUES (1, 'Kobo', 'ereader', 0);
            INSERT INTO session (user_id, device_id, token_hash, created_at, last_used_at, expires_at) VALUES (1, 1, 'x', 0, 0, 0);
            INSERT INTO progress (user_id, edition_id, file_id, resource_index, progression, anchor_kind, read_at, device_id)
                VALUES (1, 1, 1, 3, 0.5, 'none', 0, 1);");

        Execute(db, "DELETE FROM device WHERE id = 1");

        Assert.Equal("0", Query(db, "SELECT COUNT(*) FROM session")[0]);
        Assert.Equal(new[] { "1", "" }, Query(db, "SELECT COUNT(*), COALESCE(device_id, '') FROM progress", columns: 2));
    }

    // One user (id 1), library 1, book 1 -> shared edition 1 -> file 1 -> stored_file 1.
    private static void SeedBookWithFile(InMemoryDatabase db)
    {
        Execute(db, @"
            INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('a', 'h', 'admin', 0);
            INSERT INTO library (name, root_path, type, created_at) VALUES ('Books', '/library/Books', 'books', 0);
            INSERT INTO book (library_id, title, sort_title, created_at, updated_at) VALUES (1, 'Dune', 'Dune', 0, 0);
            INSERT INTO edition (book_id, created_at, updated_at) VALUES (1, 0, 0);
            INSERT INTO stored_file (library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at)
                VALUES (1, 'Frank Herbert/Dune/Dune.epub', 'abc', 'def', 100, 0, 0);
            INSERT INTO file (edition_id, stored_file_id, format, created_at) VALUES (1, 1, 'epub', 0);");
    }

    private static void Execute(InMemoryDatabase db, string sql)
    {
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    // Returns every value of the first `columns` columns, row by row, as strings.
    private static List<string> Query(InMemoryDatabase db, string sql, int columns = 1)
    {
        List<string> values = new List<string>();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            for (int i = 0; i < columns; i++)
            {
                values.Add(reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString());
            }
        }
        return values;
    }
}
