using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Migrations;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Db004: the "all libraries" switch on users and the libraries ticked for them, on a
// database that already has people and libraries in it.
public sealed class LibraryAccessSchemaTests
{
    [Fact]
    public void A1_0_0Database_IsUpgraded_WithEveryoneSeeingEveryLibrary()
    {
        using SqliteConnection connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        new DbMigrator().Add(new Db001_CoreSchema()).Run(connection);
        Seed(connection);

        DbMigrator migrator = new DbMigrator();
        foreach (IMigration migration in MigrationSet.All())
        {
            migrator.Add(migration);
        }
        bool created = migrator.Run(connection).Created;

        Assert.False(created);
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM app_user WHERE all_libraries = 1"));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM user_library"));
    }

    [Fact]
    public void AllLibraries_IsOnOrOff_AndOnForANewUser()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);

        Execute(connection, "INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (3, 'new', 'h', 'user', 0)");
        Assert.Equal(1L, Scalar(connection, "SELECT all_libraries FROM app_user WHERE id = 3"));

        Execute(connection, "UPDATE app_user SET all_libraries = 0 WHERE id = 2");
        Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE app_user SET all_libraries = 2 WHERE id = 2"));
        Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE app_user SET all_libraries = NULL WHERE id = 2"));
    }

    [Fact]
    public void ATick_IsForARealUserAndLibrary_Once()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);
        Execute(connection, "INSERT INTO user_library (user_id, library_id) VALUES (2, 1)");

        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO user_library (user_id, library_id) VALUES (2, 1)"));
        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO user_library (user_id, library_id) VALUES (999, 1)"));
        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO user_library (user_id, library_id) VALUES (2, 999)"));
    }

    [Fact]
    public void Ticks_GoWithTheirUser_AndWithTheirLibrary()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);
        Execute(connection, "INSERT INTO user_library (user_id, library_id) VALUES (1, 1), (2, 1), (2, 2)");

        Execute(connection, "DELETE FROM library WHERE id = 1");
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM user_library"));

        Execute(connection, "DELETE FROM app_user WHERE id = 2");
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM user_library"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM library"));
    }

    // An admin (1), a user (2) and two libraries, written with 1.0.0's columns.
    private static void Seed(SqliteConnection connection)
    {
        Execute(connection, @"
            INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'admin', 'h', 'admin', 0), (2, 'reader', 'h', 'user', 0);
            INSERT INTO library (id, name, root_path, type, created_at) VALUES (1, 'Books', '/books', 'books', 0), (2, 'Comics', '/comics', 'comics', 0);");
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
}
