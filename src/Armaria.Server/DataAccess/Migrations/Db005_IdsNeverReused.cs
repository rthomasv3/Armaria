using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// An id is never given out twice. SQLite gives a plain INTEGER PRIMARY KEY the highest id in
// the table plus one, so once the newest rows are deleted their ids come back: a library
// removed and added again handed its books' ids to other books, and a phone that had
// downloaded one, or had a reading place waiting to be sent, applied it to whichever book
// held the id now. With AUTOINCREMENT SQLite remembers the highest id it has ever given out
// in each table and carries on from there.
//
// From here on, every table with an id of its own declares it
// INTEGER PRIMARY KEY AUTOINCREMENT.
//
// SQLite can't add the keyword to a table that exists, so each one is rebuilt the way its
// documentation sets out: a new table, the rows copied with their ids, the old one dropped,
// the new one given its name, its indexes made again. The new table's definition is the old
// one as this database has it, with the keyword put in and nothing else touched, so columns
// added since by ALTER TABLE come along as they are. A definition that doesn't read as
// expected stops the upgrade before anything is changed.
//
// The counter starts from the highest id in the table now. An id freed before this upgrade
// isn't remembered, and can come back once.
public sealed partial class Db005_IdsNeverReused : IMigration
{
    // Every table with an id of its own.
    public static readonly IReadOnlyList<string> Tables = new[]
    {
        "app_user", "device", "session", "library", "series", "series_edition", "cover", "book", "edition",
        "stored_file", "file", "person", "genre", "tag", "bookmark",
    };

    public int Version => 5;

    // Other tables point at these: dropping one with foreign keys on would delete what
    // points at it (see IMigration).
    public bool WithoutForeignKeys => true;

    public void Up(SqliteConnection connection)
    {
        foreach (string table in Tables)
        {
            Rebuild(connection, table);
        }
    }

    private static void Rebuild(SqliteConnection connection, string table)
    {
        string rebuilt = $"{table}_rebuilt";
        string definition = WithAutoincrement(table, rebuilt, Definition(connection, table));
        // Indexes go with the table that's dropped. (The ones SQLite makes itself for a
        // UNIQUE column have no definition here and come back with the new table.)
        List<string> indexes = IndexDefinitions(connection, table);

        Execute(connection, definition);
        // Column for column: the two tables have the same columns in the same order.
        Execute(connection, $"INSERT INTO {rebuilt} SELECT * FROM {table}");
        Execute(connection, $"DROP TABLE {table}");
        Execute(connection, $"ALTER TABLE {rebuilt} RENAME TO {table}");
        foreach (string index in indexes)
        {
            Execute(connection, index);
        }
    }

    // The table's definition with its name changed and AUTOINCREMENT after its id's
    // INTEGER PRIMARY KEY.
    public static string WithAutoincrement(string table, string newName, string definition)
    {
        Match name = TableName().Match(definition);
        MatchCollection ids = IdColumn().Matches(definition);
        if (!name.Success || name.Groups["name"].Value != table || ids.Count != 1
            || definition.Contains("AUTOINCREMENT", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The {table} table isn't defined the way this upgrade expects, so the upgrade stopped: {definition}");
        }

        Match id = ids[0];
        string withKeyword = definition.Substring(0, id.Index + id.Length) + " AUTOINCREMENT" + definition.Substring(id.Index + id.Length);
        return $"CREATE TABLE {newName}" + withKeyword.Substring(name.Length);
    }

    private static string Definition(SqliteConnection connection, string table)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = @name";
        command.Parameters.AddWithValue("@name", table);
        string definition = command.ExecuteScalar() as string;
        if (definition == null)
        {
            throw new InvalidOperationException($"The {table} table isn't in this database.");
        }
        return definition;
    }

    private static List<string> IndexDefinitions(SqliteConnection connection, string table)
    {
        List<string> indexes = new List<string>();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'index' AND tbl_name = @name AND sql IS NOT NULL ORDER BY name";
        command.Parameters.AddWithValue("@name", table);
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            indexes.Add(reader.GetString(0));
        }
        return indexes;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    // "CREATE TABLE book" as SQLite keeps it, the name in quotes or not.
    [GeneratedRegex(@"^\s*CREATE\s+TABLE\s+""?(?<name>\w+)""?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TableName();

    // The id column: "id INTEGER PRIMARY KEY", at the start of a column definition.
    [GeneratedRegex(@"(?<=[(,]\s*)id\s+INTEGER\s+PRIMARY\s+KEY\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IdColumn();
}
