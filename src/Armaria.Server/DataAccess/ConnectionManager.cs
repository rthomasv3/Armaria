using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Migrations;

namespace Armaria.Server.DataAccess;

// Owns the connection string and hands out open connections; repositories open one
// per operation. The database must live on local disk (never a network share):
// SQLite locking is unreliable over SMB/NFS and WAL doesn't work there at all.
public sealed class ConnectionManager
{
    private SqliteConnection _inMemoryKeeper;

    public string ConnectionString { get; private set; }

    // Returns what the migrations did: the schema version found (0: an empty database,
    // whose schema this call created) and the version it's at now.
    public MigrationResult Open(string databasePath, IReadOnlyList<IMigration> migrations)
    {
        SqliteConnectionStringBuilder builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
        };
        ConnectionString = builder.ToString();

        using SqliteConnection connection = CreateConnection();
        using (SqliteCommand journal = connection.CreateCommand())
        {
            // Persistent per database file: concurrent readers alongside one writer.
            journal.CommandText = "PRAGMA journal_mode=WAL";
            journal.ExecuteNonQuery();
        }

        return Migrate(connection, migrations);
    }

    // Named shared-cache in-memory database for unit tests: no disk involved. It lives
    // as long as one connection stays open, so the manager holds a keeper until Close().
    public void OpenInMemory(string name, IReadOnlyList<IMigration> migrations)
    {
        SqliteConnectionStringBuilder builder = new SqliteConnectionStringBuilder
        {
            DataSource = name,
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
        };
        ConnectionString = builder.ToString();

        _inMemoryKeeper = CreateConnection();
        Migrate(_inMemoryKeeper, migrations);
    }

    public SqliteConnection CreateConnection()
    {
        SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();

        // Per-connection setting: with WAL, NORMAL is durable against app crashes and
        // only risks the last transactions on power loss - the usual WAL trade-off.
        using SqliteCommand pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA synchronous=NORMAL";
        pragma.ExecuteNonQuery();

        // Per-connection too: the function the listings' text filter calls.
        NameFilter.Register(connection);

        return connection;
    }

    public void Close()
    {
        if (_inMemoryKeeper != null)
        {
            _inMemoryKeeper.Dispose();
            _inMemoryKeeper = null;
        }

        // Only this database's pool: ClearAllPools would also close connections that
        // other databases in the process (parallel tests) are just taking from theirs.
        using (SqliteConnection pooled = new SqliteConnection(ConnectionString))
        {
            SqliteConnection.ClearPool(pooled);
        }
        ConnectionString = null;
    }

    private static MigrationResult Migrate(SqliteConnection connection, IReadOnlyList<IMigration> migrations)
    {
        DbMigrator migrator = new DbMigrator();
        foreach (IMigration migration in migrations)
        {
            migrator.Add(migration);
        }
        return migrator.Run(connection);
    }
}
