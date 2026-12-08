using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Reading and editing book metadata. Anyone who can see a book can edit it; a book or
// edition they can't see is NotFound.
public interface IMetadataService
{
    BookDetailsData GetBook(long bookId, UserData user);

    MetadataResult UpdateBook(long bookId, UserData user, BookEdit edit);

    MetadataResult UpdateEdition(long bookId, long editionId, UserData user, EditionEdit edit);

    // Identify and Refresh: both edits validated and saved together, the edition marked as
    // matched to openLibraryKey, and an optional new cover (original already stored).
    MetadataResult SaveMatch(long bookId, long editionId, UserData user, BookEdit book, EditionEdit edition, string openLibraryKey,
        CoverData cover);
}
