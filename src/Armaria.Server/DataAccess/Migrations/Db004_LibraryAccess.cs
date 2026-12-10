using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// Which libraries each user can see, set by an admin. A user sees every library while
// all_libraries is on, which it is for everyone at the upgrade and for new users; with it
// off, only the libraries ticked for them in user_library. Admins see every library,
// whatever theirs says (BookVisibility decides).
//
// The ticks are kept while all_libraries is on, so switching it off again brings them
// back. They go with the user, and with the library.
public sealed class Db004_LibraryAccess : IMigration
{
    public int Version => 4;

    public void Up(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = @"
            ALTER TABLE app_user
                ADD COLUMN all_libraries INTEGER NOT NULL DEFAULT 1 CHECK (all_libraries IN (0, 1));

            CREATE TABLE user_library (
                user_id    INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
                library_id INTEGER NOT NULL REFERENCES library (id) ON DELETE CASCADE,
                PRIMARY KEY (user_id, library_id)
            ) WITHOUT ROWID;

            -- For the library cascade: without it, deleting a library reads every tick.
            CREATE INDEX idx_user_library_library ON user_library (library_id);
        ";
        command.ExecuteNonQuery();
    }
}
