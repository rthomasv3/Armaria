using System;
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

    [Fact]
    public void AMigrationThatAsks_RunsWithForeignKeysOff_AndTheyAreBackOnAfter()
    {
        using SqliteConnection connection = Open(foreignKeys: true);
        List<long> seen = new List<long>();

        new DbMigrator()
            .Add(new Change(1, c => seen.Add(ForeignKeys(c))))
            .Add(new Change(2, c => seen.Add(ForeignKeys(c)), withoutForeignKeys: true))
            .Add(new Change(3, c => seen.Add(ForeignKeys(c))))
            .Run(connection);

        Assert.Equal(new[] { 1L, 0L, 1L }, seen);
        Assert.Equal(1L, ForeignKeys(connection));
        Assert.Equal(3, Version(connection));
    }

    // Dropping a table other rows point at, the reason such a migration exists: with foreign
    // keys on the drop would delete those rows too.
    [Fact]
    public void WithForeignKeysOff_ATableCanBeRebuilt_AndWhatPointsAtItStays()
    {
        using SqliteConnection connection = Open(foreignKeys: true);
        new DbMigrator().Add(new Change(1, ParentAndChild)).Run(connection);

        new DbMigrator().Add(new Change(1, ParentAndChild)).Add(new Change(2, RebuildParent, withoutForeignKeys: true)).Run(connection);

        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM child"));
        Assert.Equal(2, Version(connection));
        // And the reference holds again afterwards.
        Assert.Throws<SqliteException>(() => Execute(connection, "INSERT INTO child (parent_id) VALUES (99)"));
        Execute(connection, "DELETE FROM parent WHERE id = 1");
        Assert.Equal(1L, Scalar(connection, "SELECT COUNT(*) FROM child"));
    }

    [Fact]
    public void TheSameRebuild_WithForeignKeysOn_WouldDeleteWhatPointsAtIt()
    {
        using SqliteConnection connection = Open(foreignKeys: true);
        new DbMigrator().Add(new Change(1, ParentAndChild)).Run(connection);

        new DbMigrator().Add(new Change(1, ParentAndChild)).Add(new Change(2, RebuildParent)).Run(connection);

        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM child"));
    }

    [Fact]
    public void AMigrationThatLeavesARowPointingAtNothing_FailsAndChangesNothing()
    {
        using SqliteConnection connection = Open(foreignKeys: true);
        new DbMigrator().Add(new Change(1, ParentAndChild)).Run(connection);

        InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() => new DbMigrator()
            .Add(new Change(1, ParentAndChild))
            .Add(new Change(2, c => Execute(c, "DELETE FROM parent WHERE id = 2"), withoutForeignKeys: true))
            .Run(connection));

        Assert.Contains("Migration 2 left 1 row(s) pointing at rows that aren't there", failed.Message);
        Assert.Contains("child row 2 -> parent", failed.Message);
        Assert.Equal(1, Version(connection));
        Assert.Equal(2L, Scalar(connection, "SELECT COUNT(*) FROM parent"));
        Assert.Equal(1L, ForeignKeys(connection));
    }

    [Fact]
    public void ARowThatAlreadyPointedAtNothing_DoesNotStopTheUpgrade()
    {
        using SqliteConnection connection = Open(foreignKeys: false);
        new DbMigrator().Add(new Change(1, ParentAndChild)).Run(connection);
        Execute(connection, "INSERT INTO child (parent_id) VALUES (99)");
        Execute(connection, "PRAGMA foreign_keys = ON");

        new DbMigrator().Add(new Change(1, ParentAndChild)).Add(new Change(2, RebuildParent, withoutForeignKeys: true)).Run(connection);

        Assert.Equal(2, Version(connection));
        Assert.Equal(3L, Scalar(connection, "SELECT COUNT(*) FROM child"));
    }

    [Fact]
    public void AMigrationThatThrows_StillLeavesForeignKeysOn()
    {
        using SqliteConnection connection = Open(foreignKeys: true);

        Assert.Throws<SqliteException>(() => new DbMigrator()
            .Add(new Change(1, c => Execute(c, "NOT SQL"), withoutForeignKeys: true))
            .Run(connection));

        Assert.Equal(1L, ForeignKeys(connection));
        Assert.Equal(0, Version(connection));
    }

    // A connection that came with foreign keys off (nothing in Armaria does) keeps them off.
    [Fact]
    public void AConnectionWithForeignKeysOff_IsLeftThatWay()
    {
        using SqliteConnection connection = Open(foreignKeys: false);

        new DbMigrator().Add(new Change(1, ParentAndChild, withoutForeignKeys: true)).Run(connection);

        Assert.Equal(0L, ForeignKeys(connection));
    }

    // Two parents, each with one row pointing at it; the rows go with their parent.
    private static void ParentAndChild(SqliteConnection connection)
    {
        Execute(connection, @"
            CREATE TABLE parent (id INTEGER PRIMARY KEY, name TEXT);
            CREATE TABLE child (id INTEGER PRIMARY KEY, parent_id INTEGER NOT NULL REFERENCES parent (id) ON DELETE CASCADE);
            INSERT INTO parent (id, name) VALUES (1, 'a'), (2, 'b');
            INSERT INTO child (id, parent_id) VALUES (1, 1), (2, 2);");
    }

    // SQLite's way to change a table's definition: a new one, the rows, the old one dropped.
    private static void RebuildParent(SqliteConnection connection)
    {
        Execute(connection, @"
            CREATE TABLE parent_rebuilt (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT);
            INSERT INTO parent_rebuilt SELECT * FROM parent;
            DROP TABLE parent;
            ALTER TABLE parent_rebuilt RENAME TO parent;");
    }

    private static SqliteConnection Open(bool foreignKeys = false)
    {
        SqliteConnection connection = new SqliteConnection(foreignKeys ? "Data Source=:memory:;Foreign Keys=True" : "Data Source=:memory:;Foreign Keys=False");
        connection.Open();
        return connection;
    }

    private static long ForeignKeys(SqliteConnection connection)
    {
        return (long)Scalar(connection, "PRAGMA foreign_keys");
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

    private static int Version(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM schema_version";
        return (int)(long)command.ExecuteScalar();
    }

    // A migration that does what it's given.
    private sealed class Change : IMigration
    {
        private readonly Action<SqliteConnection> _up;

        public Change(int version, Action<SqliteConnection> up, bool withoutForeignKeys = false)
        {
            Version = version;
            _up = up;
            WithoutForeignKeys = withoutForeignKeys;
        }

        public int Version { get; }

        public bool WithoutForeignKeys { get; }

        public void Up(SqliteConnection connection)
        {
            _up(connection);
        }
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
