using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// Uploading files from the app: who may (a switch per user, set by an admin; admins always
// may, whatever theirs says), and who uploaded a file.
//
// The uploader is on stored_file, the bytes on disk, because that row survives a scan
// regrouping a book; stored_file.created_at is already when the file was added. It's NULL
// for scanned files, and cleared (inside the same DELETE) when the user is deleted.
public sealed class Db002_Uploads : IMigration
{
    public int Version => 2;

    public void Up(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = @"
            ALTER TABLE app_user
                ADD COLUMN can_upload INTEGER NOT NULL DEFAULT 0 CHECK (can_upload IN (0, 1));

            ALTER TABLE stored_file
                ADD COLUMN uploaded_by_user_id INTEGER REFERENCES app_user (id) ON DELETE SET NULL;

            -- For the user cascade: without it, deleting a user reads every stored file.
            CREATE INDEX idx_stored_file_uploaded_by ON stored_file (uploaded_by_user_id) WHERE uploaded_by_user_id IS NOT NULL;
        ";
        command.ExecuteNonQuery();
    }
}
