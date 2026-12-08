namespace Armaria.Server.Services.Models;

public enum IdentifyStatus
{
    Success,
    // No such book or edition, or none the user can see.
    NotFound,
    // No title (and no ISBN), a title or author that's too long, or an invalid ISBN.
    InvalidSearch,
    // Not an Open Library edition key ("/books/OL3418158M").
    InvalidKey,
    // The book has more than one edition and none was named.
    EditionRequired,
    // Refresh: the edition has no ISBN and was never matched or identified.
    NothingToRefresh,
    // The source has no such record (any more).
    NotAtSource,
    // The source couldn't be reached, or sent something unreadable. Nothing was changed.
    SourceUnavailable,
    // The source's data didn't pass validation (see MetadataStatus).
    InvalidMetadata,
}
