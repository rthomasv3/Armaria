using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// The one write path for book and edition metadata: manual edits and Identify both save
// through here.
public interface IMetadataRepository
{
    // The book with only the editions this user can see; null when it doesn't exist or
    // they can see none of its editions.
    BookDetailsData GetVisible(long bookId, long userId);

    // Replaces the book's metadata in one transaction, then deletes people, series, genres
    // and tags no book uses any more. False when the book is gone.
    bool UpdateBook(long bookId, BookMetadataData metadata, long now);

    // False when the edition is gone.
    bool UpdateEdition(long editionId, EditionMetadataData metadata, long now);

    // The cover picker: the edition's cover becomes this one (already processed), or none
    // when cover is null. The old cover's row and files go with the orphan cleanup. False
    // when the edition is gone.
    bool SetCover(long editionId, CoverData cover, long now);

    // The edition's files with their library's root, by file id.
    System.Collections.Generic.List<EditionFileData> GetFiles(long editionId);

    // Identify and Refresh: the book's and one edition's metadata together, in one
    // transaction. The edition becomes matched to openLibraryKey; a cover (original already
    // in covers/pending) replaces the edition's. False when the book or edition is gone.
    bool SaveMatch(long bookId, BookMetadataData book, long editionId, EditionMetadataData edition, string openLibraryKey,
        CoverData cover, long now);
}
