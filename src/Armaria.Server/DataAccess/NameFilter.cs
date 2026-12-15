using System;
using Armaria.Server.Services.Search;
using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess;

// The library Filter box's match, shared by the book and comic listings: a name contains
// what was typed, ignoring case and accents the way library search folds text
// (TextFolding), so "bronte" finds "Brontë". Punctuation counts, as typed.
//
// SQLite's LIKE only ignores case for ASCII letters. So LIKE decides for a plain ASCII
// name, which is nearly every name, and a name with anything outside ASCII (it has more
// bytes than characters) is also folded in C#, through a function registered on every
// connection. Asking C# about every name instead took nearly twice as long at 50,000
// books; this way only the names that need it pay, and nothing folded is stored that
// would have to follow every edit and scan.
public static class NameFilter
{
    private const string Function = "fold_has";

    // The SQL that is true when `column` contains the typed text. The command needs
    // @text (Like) and @folded (Folded).
    public static string Sql(string column)
    {
        return $@"({column} LIKE @text ESCAPE '\' OR (octet_length({column}) <> length({column}) AND {Function}({column}, @folded)))";
    }

    // What was typed, folded: what a folded name is searched for.
    public static string Folded(string typed)
    {
        return TextFolding.Fold(typed.Trim());
    }

    // The same as a LIKE pattern, its wildcards taken literally.
    public static string Like(string typed)
    {
        return "%" + Folded(typed).Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    }

    public static bool Has(string name, string folded)
    {
        return name != null && folded != null && TextFolding.Fold(name).Contains(folded, StringComparison.Ordinal);
    }

    // Every connection gets the function (ConnectionManager), since any of them may run a
    // listing.
    public static void Register(SqliteConnection connection)
    {
        connection.CreateFunction<string, string, bool>(Function, Has, isDeterministic: true);
    }
}
