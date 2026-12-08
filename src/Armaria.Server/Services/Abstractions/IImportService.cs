using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

public interface IImportService
{
    // Reads, hashes and records one file.
    // Embedded metadata only; an ISBN queues the edition for LookupWorker's online lookup.
    ImportResult ImportFile(ImportRequest request);

    // ImportFile in two steps, so a caller can look at the hash in between (the scanner
    // checks for moves). Reading never writes anything.
    FileRead ReadFile(LibraryData library, string relativePath);

    // ComicInfo's Series, Volume and Number of a comic already known (the scanner needs them
    // again for loose files and files without numbers). Null for a PDF, a CBZ without
    // ComicInfo, or a file that can't be read.
    ComicInfoNames ReadComicInfo(LibraryData library, string relativePath);

    // Writes a readable FileRead (Status Imported) of the request's path.
    ImportResult Import(ImportRequest request, FileRead read);

    // Processes and writes the read's embedded cover now and drops its bytes, so a caller
    // holding many reads (the scanner) doesn't hold every cover image. Import then uses the
    // stored cover; if the import doesn't need one (another format of an edition), the
    // files are left for the orphan cover cleanup.
    void StoreCover(FileRead read);
}
