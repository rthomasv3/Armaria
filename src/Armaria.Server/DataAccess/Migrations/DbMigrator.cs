using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// Applies numbered migrations in order, each in its own transaction, and records the
// version reached in schema_version. A database already past the newest migration here was
// migrated by a newer version: it's left untouched and refused (DatabaseTooNewException).
//
// A migration that asks for it (IMigration.WithoutForeignKeys) runs with foreign keys off.
// SQLite ignores that switch inside a transaction, so it's changed before the transaction
// begins and put back after it ends. In between nothing enforces the references, so before
// committing the migrator asks SQLite for every row whose reference finds nothing
// (PRAGMA foreign_key_check): one the migration caused fails it, and the transaction is
// rolled back. One that was already there is not the migration's doing and doesn't stop the
// upgrade.
public sealed class DbMigrator
{
    private readonly List<IMigration> _migrations = new List<IMigration>();

    public DbMigrator Add(IMigration migration)
    {
        _migrations.Add(migration);
        return this;
    }

    // Returns the version the database was at (0: a new one) and the version it's at now.
    public MigrationResult Run(SqliteConnection connection)
    {
        if (connection.State != ConnectionState.Open)
        {
            connection.Open();
        }

        EnsureVersionTable(connection);
        int current = GetCurrentVersion(connection);
        int reached = current;

        _migrations.Sort((a, b) => a.Version.CompareTo(b.Version));
        int newest = _migrations.Count == 0 ? 0 : _migrations[_migrations.Count - 1].Version;
        if (current > newest)
        {
            throw new DatabaseTooNewException(current, newest);
        }

        foreach (IMigration migration in _migrations)
        {
            if (migration.Version > current)
            {
                Apply(connection, migration);
                reached = migration.Version;
            }
        }

        return new MigrationResult(current, reached);
    }

    private static void Apply(SqliteConnection connection, IMigration migration)
    {
        bool switchedOff = migration.WithoutForeignKeys && ForeignKeysOn(connection);
        if (switchedOff)
        {
            SetForeignKeys(connection, false);
        }
        try
        {
            using SqliteTransaction transaction = connection.BeginTransaction();
            HashSet<string> brokenBefore = migration.WithoutForeignKeys ? BrokenReferences(connection) : null;

            migration.Up(connection);

            if (migration.WithoutForeignKeys)
            {
                HashSet<string> broken = BrokenReferences(connection);
                broken.ExceptWith(brokenBefore);
                if (broken.Count > 0)
                {
                    // Leaving the using block without a commit rolls the migration back.
                    List<string> list = new List<string>(broken);
                    list.Sort(StringComparer.Ordinal);
                    throw new InvalidOperationException(
                        $"Migration {migration.Version} left {list.Count} row(s) pointing at rows that aren't there "
                        + $"(the first: {list[0]}). Nothing was changed.");
                }
            }

            using SqliteCommand update = connection.CreateCommand();
            update.CommandText = "UPDATE schema_version SET version = @version";
            update.Parameters.AddWithValue("@version", migration.Version);
            update.ExecuteNonQuery();

            transaction.Commit();
        }
        finally
        {
            if (switchedOff)
            {
                SetForeignKeys(connection, true);
            }
        }
    }

    private static bool ForeignKeysOn(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys";
        return (long)command.ExecuteScalar() == 1;
    }

    private static void SetForeignKeys(SqliteConnection connection, bool on)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = on ? "PRAGMA foreign_keys = ON" : "PRAGMA foreign_keys = OFF";
        command.ExecuteNonQuery();
    }

    // Every row whose reference finds no row, as "table row N -> parent table (reference K)":
    // the same text before and after a migration that keeps the rows' ids.
    private static HashSet<string> BrokenReferences(SqliteConnection connection)
    {
        HashSet<string> broken = new HashSet<string>();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_key_check";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            // No row id for a table without one (WITHOUT ROWID).
            string row = reader.IsDBNull(1) ? "?" : reader.GetInt64(1).ToString(CultureInfo.InvariantCulture);
            broken.Add($"{reader.GetString(0)} row {row} -> {reader.GetString(2)} (reference {reader.GetInt64(3)})");
        }
        return broken;
    }

    private static void EnsureVersionTable(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);" +
            "INSERT INTO schema_version (version) SELECT 0 WHERE NOT EXISTS (SELECT 1 FROM schema_version);";
        command.ExecuteNonQuery();
    }

    private static int GetCurrentVersion(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM schema_version LIMIT 1";
        return (int)(long)command.ExecuteScalar();
    }
}
