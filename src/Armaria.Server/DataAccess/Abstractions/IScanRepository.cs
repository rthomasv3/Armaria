using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// What the scanner reads and changes. Imports go through IImportRepository.
public interface IScanRepository
{
    // Every stored file in the library, with the file rows that use it.
    List<ScannedFileData> GetStoredFiles(long libraryId);

    void MarkPresent(long storedFileId);

    void MarkMissing(long storedFileId, long now);

    // The same bytes at a new path. Rows, progress and metadata are kept; clears missing.
    void MoveStoredFile(long storedFileId, string relativePath, long sizeBytes, long modifiedAt);

    // New hashes, size, modified time, format and resource index; rows, progress and
    // metadata are kept; clears missing. One transaction.
    void UpdateChangedFile(ChangedFileData change);

    // The stored file and every file row using it (their progress goes with them).
    void RemoveStoredFile(long storedFileId);

    // Removes the library's stored files missing since this time or earlier, with their
    // file rows (and those rows' progress). Returns how many went, and their books.
    RemovedFilesData RemoveMissingSince(long libraryId, long missingSince);

    // Deletes the library's editions with no file rows, then its books with no editions.
    // Returns the deleted books' ids.
    List<long> DeleteEmptyEditionsAndBooks(long libraryId);

    // Comics: moves each book to its series edition (found or created by name) and sets its
    // numbers, unless the placement has none (a Special keeps numbers set by hand). Returns the
    // books that changed. One transaction.
    List<long> PlaceComics(long libraryId, List<ComicBookPlacement> placements);

    // After books go: the library's series editions with no books, its series with neither
    // books nor series editions, then people, genres and tags no book uses. One transaction.
    void DeleteUnusedNames(long libraryId);
}
