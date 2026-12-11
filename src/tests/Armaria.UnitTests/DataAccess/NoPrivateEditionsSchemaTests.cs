using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Migrations;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Db003: the private column leaves the edition table, on a database that already has
// books in it.
public sealed class NoPrivateEditionsSchemaTests
{
    [Fact]
    public void A1_0_0Database_IsUpgraded_KeepingItsEditions()
    {
        using SqliteConnection connection = Open();
        new DbMigrator().Add(new Db001_CoreSchema()).Run(connection);
        Seed(connection);

        DbMigrator migrator = new DbMigrator();
        foreach (IMigration migration in MigrationSet.All())
        {
            migrator.Add(migration);
        }
        bool created = migrator.Run(connection).Created;

        Assert.False(created);
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM pragma_table_info('edition') WHERE name = 'private_to_user_id'"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'idx_edition_private_to'"));
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM edition"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM edition WHERE id = 2 AND name = 'Illustrated' AND isbn = '9780441172719' AND cover_id = 1"));
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM file f JOIN edition e ON e.id = f.edition_id"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
        Assert.Equal("ok", Text(connection, "PRAGMA integrity_check"));
    }

    // What the edition table's other links did before, they still do.
    [Fact]
    public void AfterTheUpgrade_EditionsStillFollowTheirBookAndCover()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);

        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO edition (book_id, created_at, updated_at) VALUES (999, 0, 0)"));
        Execute(connection, "DELETE FROM cover WHERE id = 1");
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM edition WHERE id = 2 AND cover_id IS NULL"));
        Execute(connection, "DELETE FROM app_user WHERE id = 2");
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM edition"));
        Execute(connection, "DELETE FROM book WHERE id = 1");
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM edition"));
    }

    private static SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        return connection;
    }

    // Two users and one book with two editions, one with a cover, each with a file: written
    // with 1.0.0's columns, which never set the private one.
    private static void Seed(SqliteConnection connection)
    {
        Execute(connection, @"
            INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'admin', 'h', 'admin', 0), (2, 'reader', 'h', 'user', 0);
            INSERT INTO library (id, name, root_path, type, created_at) VALUES (1, 'Books', '/books', 'books', 0);
            INSERT INTO book (id, library_id, title, sort_title, created_at, updated_at) VALUES (1, 1, 'Dune', 'Dune', 0, 0);
            INSERT INTO cover (id, public_id, source, width, height, created_at) VALUES (1, 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa', 'embedded', 1, 1, 0);
            INSERT INTO edition (id, book_id, name, isbn, cover_id, created_at, updated_at) VALUES
                (1, 1, 'Standard', NULL, NULL, 0, 0), (2, 1, 'Illustrated', '9780441172719', 1, 0, 0);
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at) VALUES
                (1, 1, 'Dune/Dune.epub', 'a', 'b', 10, 0, 0), (2, 1, 'Dune/Dune - Illustrated.epub', 'c', 'd', 10, 0, 0);
            INSERT INTO file (id, edition_id, stored_file_id, format, created_at) VALUES (1, 1, 1, 'epub', 0), (2, 2, 2, 'epub', 0);");
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar();
    }

    private static string Text(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)command.ExecuteScalar();
    }
}
