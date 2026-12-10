using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// Private editions are gone: an edition could be marked private to one user, but nothing
// ever set it (no release could make one), so the column is empty everywhere. The index
// goes first, since SQLite won't drop a column an index still names.
public sealed class Db003_NoPrivateEditions : IMigration
{
    public int Version => 3;

    public void Up(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = @"
            DROP INDEX idx_edition_private_to;

            ALTER TABLE edition DROP COLUMN private_to_user_id;
        ";
        command.ExecuteNonQuery();
    }
}
