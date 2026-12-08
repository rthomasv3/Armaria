using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

public interface IMigration
{
    int Version { get; }
    void Up(SqliteConnection connection);
}
