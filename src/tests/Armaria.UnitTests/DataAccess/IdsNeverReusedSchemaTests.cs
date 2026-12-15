using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Armaria.Server.DataAccess.Migrations;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Db005: every table with an id of its own is rebuilt with AUTOINCREMENT, on a database
// that already has rows in every table. Nothing but that keyword may change.
public sealed class IdsNeverReusedSchemaTests
{
    [Fact]
    public void BeforeTheUpgrade_ADeletedBooksIdCameBack()
    {
        using SqliteConnection connection = OpenAtVersion4();

        Execute(connection, "DELETE FROM book WHERE id = 3");

        Assert.Equal(3L, Scalar(connection, NewBook));
    }

    [Theory]
    [InlineData("book", NewBook)]
    [InlineData("library", "INSERT INTO library (name, root_path, type, created_at) VALUES ('New', '/new', 'books', 0) RETURNING id")]
    [InlineData("app_user", "INSERT INTO app_user (username, password_hash, role, created_at) VALUES ('new', 'h', 'user', 0) RETURNING id")]
    [InlineData("person", "INSERT INTO person (name, sort_name, created_at) VALUES ('New', 'New', 0) RETURNING id")]
    [InlineData("genre", "INSERT INTO genre (name) VALUES ('New') RETURNING id")]
    [InlineData("tag", "INSERT INTO tag (name) VALUES ('new') RETURNING id")]
    [InlineData("bookmark", "INSERT INTO bookmark (user_id, file_id, resource_index, progression, anchor_kind, created_at) VALUES (1, 1, 9, 0.5, 'none', 0) RETURNING id")]
    public void AfterTheUpgrade_ADeletedRowsId_IsNotGivenOutAgain(string table, string insert)
    {
        using SqliteConnection connection = OpenAtVersion4();
        Upgrade(connection);
        long newest = (long)Scalar(connection, $"SELECT MAX(id) FROM {table}");

        Execute(connection, $"DELETE FROM {table} WHERE id = {newest}");

        Assert.Equal(newest + 1, Scalar(connection, insert));
    }

    [Fact]
    public void TheUpgrade_KeepsEveryRowAsItWas()
    {
        using SqliteConnection connection = OpenAtVersion4();
        Dictionary<string, List<string>> before = Rows(connection);

        MigrationResult result = Upgrade(connection);

        Assert.Equal((4, 5), (result.FoundVersion, result.ReachedVersion));
        Dictionary<string, List<string>> after = Rows(connection);
        Assert.Equal(before.Keys, after.Keys);
        foreach (string table in before.Keys)
        {
            Assert.NotEmpty(before[table]);
            Assert.Equal(before[table], after[table]);
        }
    }

    [Fact]
    public void TheUpgrade_ChangesNothingButTheKeyword()
    {
        using SqliteConnection connection = OpenAtVersion4();
        Dictionary<string, string> tablesBefore = Definitions(connection, "table");
        Dictionary<string, string> indexesBefore = Definitions(connection, "index");

        Upgrade(connection);

        HashSet<string> rebuilt = new HashSet<string>(Db005_IdsNeverReused.Tables);
        Dictionary<string, string> tablesAfter = Definitions(connection, "table");
        Assert.Equal(tablesBefore.Keys, tablesAfter.Keys);
        foreach (string table in tablesBefore.Keys)
        {
            string expected = tablesBefore[table];
            if (rebuilt.Contains(table))
            {
                // Each id is declared exactly this way in every earlier migration.
                Assert.Single(Regex.Matches(expected, "INTEGER PRIMARY KEY,"));
                expected = expected.Replace("INTEGER PRIMARY KEY,", "INTEGER PRIMARY KEY AUTOINCREMENT,");
            }
            // A renamed table's name is kept in quotes.
            Assert.Equal(expected, tablesAfter[table].Replace($"CREATE TABLE \"{table}\"", $"CREATE TABLE {table}"));
        }
        // Every index, SQLite's own for UNIQUE columns included (those have no definition).
        Assert.Equal(indexesBefore, Definitions(connection, "index"));
    }

    [Fact]
    public void TheTablesRebuilt_AreTheOnesWithAnIdOfTheirOwn()
    {
        using SqliteConnection connection = OpenAtVersion4();

        List<string> withAnId = new List<string>();
        foreach (KeyValuePair<string, string> table in Definitions(connection, "table"))
        {
            if (Regex.IsMatch(table.Value, @"\bid\s+INTEGER\s+PRIMARY\s+KEY\b"))
            {
                withAnId.Add(table.Key);
            }
        }

        List<string> rebuilt = new List<string>(Db005_IdsNeverReused.Tables);
        rebuilt.Sort(StringComparer.Ordinal);
        Assert.Equal(withAnId, rebuilt);
    }

    // The rule for every migration after Db005 too: a new table with an id declares it
    // AUTOINCREMENT, or this fails.
    [Fact]
    public void EveryTableWithAnIdOfItsOwn_NeverGivesOneOutTwice()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();

        int checkedTables = 0;
        foreach (KeyValuePair<string, string> table in Definitions(connection, "table"))
        {
            if (Regex.IsMatch(table.Value, @"\bid\s+INTEGER\s+PRIMARY\s+KEY\b"))
            {
                Assert.True(Regex.IsMatch(table.Value, @"\bid\s+INTEGER\s+PRIMARY\s+KEY\s+AUTOINCREMENT\b"), $"{table.Key}'s id isn't AUTOINCREMENT");
                checkedTables++;
            }
        }
        Assert.True(checkedTables >= Db005_IdsNeverReused.Tables.Count);
    }

    [Fact]
    public void TheCounter_StartsFromTheHighestIdInEachTable()
    {
        using SqliteConnection connection = OpenAtVersion4();

        Upgrade(connection);

        foreach (string table in Db005_IdsNeverReused.Tables)
        {
            Assert.Equal(Scalar(connection, $"SELECT MAX(id) FROM {table}"), Scalar(connection, $"SELECT seq FROM sqlite_sequence WHERE name = '{table}'"));
        }
    }

    [Fact]
    public void AfterTheUpgrade_ReferencesWorkAsBefore()
    {
        using SqliteConnection connection = OpenAtVersion4();
        Upgrade(connection);

        // Still enforced.
        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO edition (book_id, created_at, updated_at) VALUES (999, 0, 0)"));
        // No cascade from a stored file: it can't go while a file points at it.
        Assert.Throws<SqliteException>(() => Execute(connection, "DELETE FROM stored_file WHERE id = 1"));

        // A file made from another keeps its row when that one goes (file points at file).
        Execute(connection, "DELETE FROM file WHERE id = 1");
        Assert.Equal(DBNull.Value, Scalar(connection, "SELECT derived_from_file_id FROM file WHERE id = 2"));

        // A book takes its editions, files, reading and joins with it; a cover's edition stays.
        Execute(connection, "DELETE FROM book WHERE id = 2");
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM edition WHERE book_id = 2"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM file WHERE id = 3"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM progress WHERE edition_id = 2"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM bookmark WHERE file_id = 3"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM reading_status WHERE book_id = 2"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM koreader_last_push"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM book_contributor"));
        Execute(connection, "DELETE FROM cover WHERE id = 1");
        Assert.Equal(DBNull.Value, Scalar(connection, "SELECT cover_id FROM edition WHERE id = 1"));

        // A user takes their devices, sessions, settings and ticks.
        Execute(connection, "DELETE FROM app_user WHERE id = 1");
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM device"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM session"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM reading_settings"));

        // A library takes its books, series and stored files.
        Execute(connection, "DELETE FROM library WHERE id = 1");
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM book"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM series_edition"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM stored_file"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM user_library"));
    }

    [Fact]
    public void ADefinition_GetsTheKeywordAndTheNewName_AndNothingElse()
    {
        Assert.Equal(
            "CREATE TABLE book_rebuilt (\n  id   INTEGER PRIMARY KEY AUTOINCREMENT,  -- the id\n  cover_id INTEGER REFERENCES cover (id)\n, added INTEGER)",
            Db005_IdsNeverReused.WithAutoincrement("book", "book_rebuilt",
                "CREATE TABLE book (\n  id   INTEGER PRIMARY KEY,  -- the id\n  cover_id INTEGER REFERENCES cover (id)\n, added INTEGER)"));
        Assert.Equal(
            "CREATE TABLE book_rebuilt (id INTEGER PRIMARY KEY AUTOINCREMENT)",
            Db005_IdsNeverReused.WithAutoincrement("book", "book_rebuilt", "CREATE TABLE \"book\" (id INTEGER PRIMARY KEY)"));
    }

    [Theory]
    // No id of its own.
    [InlineData("CREATE TABLE book (book_id INTEGER PRIMARY KEY, name TEXT)")]
    [InlineData("CREATE TABLE book (user_id INTEGER, library_id INTEGER, PRIMARY KEY (user_id, library_id))")]
    // An id that isn't SQLite's row id.
    [InlineData("CREATE TABLE book (id TEXT PRIMARY KEY)")]
    // Already done.
    [InlineData("CREATE TABLE book (id INTEGER PRIMARY KEY AUTOINCREMENT)")]
    // Another table's definition.
    [InlineData("CREATE TABLE books (id INTEGER PRIMARY KEY)")]
    public void ADefinitionThatIsNotAsExpected_IsRefused(string definition)
    {
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(
            () => Db005_IdsNeverReused.WithAutoincrement("book", "book_rebuilt", definition));

        Assert.Contains("isn't defined the way this upgrade expects", refused.Message);
    }

    private const string NewBook = "INSERT INTO book (library_id, title, sort_title, created_at, updated_at) VALUES (1, 'New', 'New', 0, 0) RETURNING id";

    // A database as 1.1.0 left it (schema version 4), with rows in every table.
    private static SqliteConnection OpenAtVersion4()
    {
        SqliteConnection connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        new DbMigrator().Add(new Db001_CoreSchema()).Add(new Db002_Uploads()).Add(new Db003_NoPrivateEditions()).Add(new Db004_LibraryAccess()).Run(connection);
        Execute(connection, @"
            INSERT INTO app_user (id, username, password_hash, role, created_at, can_upload, all_libraries)
                VALUES (1, 'admin', 'h', 'admin', 0, 1, 1), (2, 'reader', 'h', 'user', 0, 0, 0);
            INSERT INTO device (id, user_id, name, type, install_id, created_at) VALUES (1, 1, 'Phone', 'app', 'aaa', 0), (2, 2, 'Kobo', 'ereader', NULL, 0);
            INSERT INTO session (id, user_id, device_id, token_hash, created_at, last_used_at, expires_at) VALUES (1, 1, 1, 't1', 0, 0, 9);
            INSERT INTO library (id, name, root_path, type, created_at) VALUES (1, 'Books', '/books', 'books', 0), (2, 'Comics', '/comics', 'comics', 0);
            INSERT INTO user_library (user_id, library_id) VALUES (2, 1);
            INSERT INTO series (id, library_id, name, sort_name, created_at) VALUES (1, 1, 'Dune', 'Dune', 0);
            INSERT INTO series_edition (id, series_id, created_at) VALUES (1, 1, 0);
            INSERT INTO cover (id, public_id, source, width, height, created_at) VALUES (1, 'c1', 'embedded', 10, 15, 0);
            INSERT INTO book (id, library_id, title, sort_title, created_at, updated_at)
                VALUES (1, 1, 'Dune', 'Dune', 0, 0), (2, 1, 'Dune Messiah', 'Dune Messiah', 0, 0), (3, 2, 'Saga', 'Saga', 0, 0);
            INSERT INTO edition (id, book_id, cover_id, created_at, updated_at) VALUES (1, 1, 1, 0, 0), (2, 2, NULL, 0, 0), (3, 3, NULL, 0, 0);
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at, uploaded_by_user_id)
                VALUES (1, 1, 'a.epub', 's1', 'm1', 1, 0, 0, NULL), (2, 1, 'a.azw3', 's2', 'm2', 1, 0, 0, 2),
                       (3, 1, 'b.epub', 's3', 'm3', 1, 0, 0, NULL), (4, 2, 'c.cbz', 's4', 'm4', 1, 0, 0, NULL);
            INSERT INTO stored_file_resource (stored_file_id, resource_index, size_bytes) VALUES (1, 0, 5), (1, 1, 7);
            INSERT INTO file (id, edition_id, stored_file_id, format, derived_from_file_id, created_at)
                VALUES (1, 1, 1, 'epub', NULL, 0), (2, 1, 2, 'azw3', 1, 0), (3, 2, 3, 'epub', NULL, 0), (4, 3, 4, 'cbz', NULL, 0);
            INSERT INTO person (id, name, sort_name, created_at) VALUES (1, 'Frank Herbert', 'Herbert, Frank', 0);
            INSERT INTO book_contributor (book_id, person_id, role, ordinal) VALUES (1, 1, 'aut', 0), (2, 1, 'aut', 0);
            INSERT INTO book_series (book_id, series_id, position) VALUES (1, 1, 1), (2, 1, 2);
            INSERT INTO genre (id, name) VALUES (1, 'Science fiction');
            INSERT INTO book_genre (book_id, genre_id) VALUES (1, 1);
            INSERT INTO tag (id, name) VALUES (1, 'classic');
            INSERT INTO book_tag (book_id, tag_id) VALUES (1, 1);
            INSERT INTO progress (user_id, edition_id, file_id, resource_index, progression, anchor_kind, read_at, device_id)
                VALUES (1, 1, 1, 3, 0.5, 'none', 0, 1), (2, 2, 3, 1, 0.25, 'none', 0, 2);
            INSERT INTO reading_status (user_id, book_id, status, changed_at) VALUES (1, 1, 'in_progress', 0), (2, 2, 'finished', 0);
            INSERT INTO reading_speed (user_id, chars_per_minute, minutes, updated_at) VALUES (1, 1200, 30, 0);
            INSERT INTO koreader_last_push (device_id, edition_id, progress, pushed_at) VALUES (2, 2, 'x', 0);
            INSERT INTO reading_settings (device_id, theme, tint, font, size, spacing, margins, align, hyphenate, layout, spreads, animated,
                    show_time, show_percent, show_bar, pdf_layout, pdf_dark_pages, comic_direction, comic_layout, comic_shift, updated_at)
                VALUES (1, 'sepia', 10, 'literata', 120, 'loose', 'wide', 'justify', 1, 'pages', 1, 1, 1, 1, 1, 'pages', 1, 'ltr', 'pages', 0, 5);
            INSERT INTO bookmark (id, user_id, file_id, resource_index, progression, anchor_kind, created_at)
                VALUES (1, 1, 1, 2, 0.1, 'none', 0), (2, 2, 3, 0, 0.9, 'none', 0);");
        return connection;
    }

    private static MigrationResult Upgrade(SqliteConnection connection)
    {
        DbMigrator migrator = new DbMigrator();
        foreach (IMigration migration in MigrationSet.All())
        {
            migrator.Add(migration);
        }
        return migrator.Run(connection);
    }

    // Every row of every table but the schema's own version, each as one line of text.
    private static Dictionary<string, List<string>> Rows(SqliteConnection connection)
    {
        Dictionary<string, List<string>> rows = new Dictionary<string, List<string>>();
        foreach (string table in Definitions(connection, "table").Keys)
        {
            if (table == "schema_version")
            {
                continue;
            }
            List<string> lines = new List<string>();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM {table}";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                List<string> values = new List<string>();
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    values.Add(reader.IsDBNull(i) ? "NULL" : $"{reader.GetName(i)}={reader.GetValue(i)}");
                }
                lines.Add(string.Join("|", values));
            }
            lines.Sort(StringComparer.Ordinal);
            rows[table] = lines;
        }
        return rows;
    }

    // name -> definition for the schema's tables or indexes (SQLite's own left out for
    // tables, kept for indexes, where they have no definition), in name order.
    private static Dictionary<string, string> Definitions(SqliteConnection connection, string type)
    {
        Dictionary<string, string> definitions = new Dictionary<string, string>();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT name, sql FROM sqlite_master WHERE type = @type AND (type = 'index' OR name NOT LIKE 'sqlite_%') ORDER BY name";
        command.Parameters.AddWithValue("@type", type);
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            definitions[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
        }
        return definitions;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static object Scalar(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
