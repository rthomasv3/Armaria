using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// What's already in a library, for working out where an upload goes. Read-only: the upload
// itself is written by IImportRepository.
public interface IUploadRepository
{
    // The library's stored files with exactly these bytes that are still there.
    List<UploadMatchFileData> FindSameFile(long libraryId, string sha256);

    // The library's books with this title, ignoring case, oldest first.
    List<UploadMatchBookData> FindBooksByTitle(long libraryId, string title);

    // Null when there's no such book.
    UploadMatchBookData GetBook(long bookId);

    // The library's stored files directly in a folder ("Frank Herbert/Dune"), not the ones
    // in folders below it.
    List<UploadMatchFileData> GetFilesInFolder(long libraryId, string folder);

    // A Comics library's series by name, ignoring case: its name as stored, or null.
    string FindSeriesName(long libraryId, string name);

    // The books of one series edition with exactly these numbers (null = without that
    // number), oldest first. Names match ignoring case.
    List<UploadMatchBookData> FindComics(long libraryId, string seriesName, string seriesEditionName, double? volumeNumber, double? chapterNumber);
}
