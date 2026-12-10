namespace Armaria.Server.DataAccess;

// What a user can see. A library: every one for an admin or a user whose "all libraries"
// switch is on, otherwise the ones ticked for them (user_library). A book: one in a library
// they can see. Every read of books, or of anything reached through a book, uses one of
// these; each expects @userId.
internal static class BookVisibility
{
    // The same answer for every row, so SQLite works it out once per query.
    private const string SeesEveryLibrary =
        "EXISTS (SELECT 1 FROM app_user u WHERE u.id = @userId AND (u.role = 'admin' OR u.all_libraries = 1))";

    // The library with this id is ticked for the user (the id's SQL and "))" follow).
    private const string Ticked = "EXISTS (SELECT 1 FROM user_library ul WHERE ul.user_id = @userId AND ul.library_id = ";

    // The book aliased b is in a library the user can see.
    public const string VisibleLibrary = "(" + SeesEveryLibrary + " OR " + Ticked + "b.library_id))";

    // The library aliased l is one the user can see.
    public const string VisibleLibraryRow = "(" + SeesEveryLibrary + " OR " + Ticked + "l.id))";

    // The edition aliased e is of a book in a library the user can see: for reads that reach
    // a file or an edition by its id, without the book as b.
    public const string VisibleLibraryOfEdition = "EXISTS (SELECT 1 FROM book vb WHERE vb.id = e.book_id AND ("
        + SeesEveryLibrary + " OR " + Ticked + "vb.library_id)))";

    public const string HasPresentFile = @"EXISTS (
        SELECT 1 FROM file f JOIN stored_file s ON s.id = f.stored_file_id
        WHERE f.edition_id = e.id AND s.missing_since IS NULL)";

    // What a list, page or search shows: a book (aliased b) in a library the user can see,
    // with a file that's still there unless includeMissing (books whose files are all
    // missing are hidden by default: the Show Missing filter). Also expects @includeMissing.
    public const string VisibleBook = "(" + VisibleLibrary + @" AND EXISTS (SELECT 1 FROM edition e WHERE e.book_id = b.id
        AND (@includeMissing = 1 OR " + HasPresentFile + ")))";
}
