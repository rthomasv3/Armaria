using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// Applies numbered migrations in order, each in its own transaction, and records the
// version reached in schema_version. A database already past the newest migration here was
// migrated by a newer version: it's left untouched and refused (DatabaseTooNewException).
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
                using SqliteTransaction transaction = connection.BeginTransaction();
                migration.Up(connection);

                using SqliteCommand update = connection.CreateCommand();
                update.CommandText = "UPDATE schema_version SET version = @version";
                update.Parameters.AddWithValue("@version", migration.Version);
                update.ExecuteNonQuery();

                transaction.Commit();
                reached = migration.Version;
            }
        }

        return new MigrationResult(current, reached);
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
