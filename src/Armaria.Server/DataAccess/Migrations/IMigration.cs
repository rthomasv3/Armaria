using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

public interface IMigration
{
    int Version { get; }
    void Up(SqliteConnection connection);

    // True for a migration that rebuilds a table other tables point at. Dropping such a
    // table with foreign keys on deletes its rows first, and that delete cascades into the
    // tables that reference it. The migrator runs these the way SQLite documents: foreign
    // keys off, the whole migration in one transaction, then a check that every reference
    // still finds its row before anything is committed.
    bool WithoutForeignKeys => false;
}
