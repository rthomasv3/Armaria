namespace Armaria.Server.DataAccess;

// The visibility rule: a user sees a book when at least
// one of its editions is shared or private to them. Every book read uses this filter
// (book lists, pages and search). Each fragment expects @userId, and VisibleBook also
// @includeMissing, with the book aliased b.
internal static class BookVisibility
{
    public const string VisibleEdition = "(e.private_to_user_id IS NULL OR e.private_to_user_id = @userId)";

    public const string HasPresentFile = @"EXISTS (
        SELECT 1 FROM file f JOIN stored_file s ON s.id = f.stored_file_id
        WHERE f.edition_id = e.id AND s.missing_since IS NULL)";

    // Visible, and (unless includeMissing) with a file that's still there. Books whose
    // visible files are all missing are hidden by default (the Show Missing filter).
    public const string VisibleBook = @"EXISTS (SELECT 1 FROM edition e WHERE e.book_id = b.id
        AND " + VisibleEdition + " AND (@includeMissing = 1 OR " + HasPresentFile + "))";
}
