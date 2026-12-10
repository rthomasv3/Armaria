using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Migrations;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Db002: the upload switch on users and the uploader on stored files, on a database that
// already has people and files in it.
public sealed class UploadsSchemaTests
{
    [Fact]
    public void A1_0_0Database_IsUpgraded_WithNobodyAllowedAndNoUploaders()
    {
        using SqliteConnection connection = Open();
        new DbMigrator().Add(new Db001_CoreSchema()).Run(connection);
        Seed(connection);

        DbMigrator migrator = new DbMigrator();
        foreach (IMigration migration in MigrationSet.All())
        {
            migrator.Add(migration);
        }
        bool created = migrator.Run(connection);

        Assert.False(created);
        Assert.Equal(2L, Scalar(connection, "SELECT version FROM schema_version"));
        Assert.Equal(0L, Scalar(connection, "SELECT SUM(can_upload) FROM app_user"));
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM app_user"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM stored_file WHERE uploaded_by_user_id IS NULL"));
    }

    [Fact]
    public void CanUpload_IsOnOrOff()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);

        Execute(connection, "UPDATE app_user SET can_upload = 1 WHERE id = 2");

        Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE app_user SET can_upload = 2 WHERE id = 2"));
        Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE app_user SET can_upload = NULL WHERE id = 2"));
    }

    [Fact]
    public void Uploader_MustBeAUser()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);

        Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE stored_file SET uploaded_by_user_id = 999 WHERE id = 1"));
    }

    // One DELETE: the uploader is cleared with the user, and the file stays.
    [Fact]
    public void DeletingTheUploader_KeepsTheFile_AndClearsWhoUploadedIt()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        Seed(connection);
        Execute(connection, "UPDATE stored_file SET uploaded_by_user_id = 2 WHERE id = 1");

        Execute(connection, "DELETE FROM app_user WHERE id = 2");

        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM stored_file WHERE id = 1 AND uploaded_by_user_id IS NULL"));
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM app_user"));
    }

    private static SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        return connection;
    }

    // An admin (1), a user (2), and a library with one stored file (1), written with 1.0.0's columns.
    private static void Seed(SqliteConnection connection)
    {
        Execute(connection, @"
            INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'admin', 'h', 'admin', 0), (2, 'reader', 'h', 'user', 0);
            INSERT INTO library (id, name, root_path, type, created_at) VALUES (1, 'Books', '/books', 'books', 0);
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at)
            VALUES (1, 1, 'Dune/Dune.epub', 'a', 'b', 10, 0, 0);");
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
