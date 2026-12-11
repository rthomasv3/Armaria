using System.Collections.Generic;
using Armaria.Server.DataAccess.Migrations;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class DbMigratorTests
{
    [Fact]
    public void EmptyDatabase_RunsEveryMigrationInOrder()
    {
        using SqliteConnection connection = Open();
        List<int> ran = new List<int>();

        MigrationResult result = new DbMigrator().Add(new Step(2, ran)).Add(new Step(1, ran)).Run(connection);

        Assert.True(result.Created);
        Assert.Equal((0, 2), (result.FoundVersion, result.ReachedVersion));
        Assert.Equal("Database created at schema version 2.", result.Summary());
        Assert.Equal(new[] { 1, 2 }, ran);
        Assert.Equal(2, Version(connection));
    }

    [Fact]
    public void OlderDatabase_RunsOnlyTheNewerMigrations()
    {
        using SqliteConnection connection = Open();
        new DbMigrator().Add(new Step(1, new List<int>())).Run(connection);
        List<int> ran = new List<int>();

        MigrationResult result = new DbMigrator().Add(new Step(1, ran)).Add(new Step(2, ran)).Add(new Step(4, ran)).Run(connection);

        Assert.False(result.Created);
        Assert.Equal((1, 4), (result.FoundVersion, result.ReachedVersion));
        Assert.Equal("Database upgraded from schema version 1 to 4.", result.Summary());
        Assert.Equal(new[] { 2, 4 }, ran);
        Assert.Equal(4, Version(connection));
    }

    [Fact]
    public void CurrentDatabase_RunsNothing()
    {
        using SqliteConnection connection = Open();
        new DbMigrator().Add(new Step(1, new List<int>())).Run(connection);
        List<int> ran = new List<int>();

        MigrationResult result = new DbMigrator().Add(new Step(1, ran)).Run(connection);

        Assert.Empty(ran);
        Assert.Equal((1, 1), (result.FoundVersion, result.ReachedVersion));
        // An ordinary start: nothing to say.
        Assert.Null(result.Summary());
        Assert.Equal(1, Version(connection));
    }

    // An older Armaria started on data a newer one has migrated.
    [Fact]
    public void NewerDatabase_IsRefusedAndLeftAsItIs()
    {
        using SqliteConnection connection = Open();
        new DbMigrator().Add(new Step(1, new List<int>())).Add(new Step(2, new List<int>())).Run(connection);
        List<int> ran = new List<int>();

        DatabaseTooNewException refused = Assert.Throws<DatabaseTooNewException>(
            () => new DbMigrator().Add(new Step(1, ran)).Run(connection));

        Assert.Equal(2, refused.DatabaseVersion);
        Assert.Equal(1, refused.KnownVersion);
        Assert.Contains("newer version of Armaria", refused.Message);
        Assert.Empty(ran);
        Assert.Equal(2, Version(connection));
    }

    private static SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static int Version(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM schema_version";
        return (int)(long)command.ExecuteScalar();
    }

    private sealed class Step : IMigration
    {
        private readonly List<int> _ran;

        public Step(int version, List<int> ran)
        {
            Version = version;
            _ran = ran;
        }

        public int Version { get; }

        public void Up(SqliteConnection connection)
        {
            _ran.Add(Version);
        }
    }
}
