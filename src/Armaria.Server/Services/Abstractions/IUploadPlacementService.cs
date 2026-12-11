using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Where a staged upload belongs in its library. The file's path is worked out first, by the
// naming conventions the scanner reads; what happens to it (a new book, another format of
// one that's there...) is then whatever the scanner would make of a file at that path, so
// an upload and the next scan never disagree.
public interface IUploadPlacementService
{
    // Reads the file (the first time) and plans it. fields null: the file's own details,
    // by the scanner's rules. bookId set: the file is meant for that book, whose own name
    // and folder are used.
    UploadPreview Preview(UserData user, string id, long? bookId, UploadFields fields);

    // Plans the upload the same way and, when the plan is to add it, carries it out: the
    // file leaves staging for its place in the library (never replacing a file), is
    // imported at once with the given details and its uploader, and the upload is over.
    // When the move fails the file stays staged, so Add can be tried again.
    UploadAddResult Add(UserData user, string id, long? bookId, UploadFields fields);

    // "Add a file" on a book, before anything is sent: whether that book can take a file.
    // A Books library's book whose file isn't in a folder of its own can't.
    UploadBookCheck CheckBook(UserData user, long libraryId, long bookId);

    // The file's own cover, small; null when it has none, or before the first Preview.
    UploadCover GetCover(UserData user, string id);
}
