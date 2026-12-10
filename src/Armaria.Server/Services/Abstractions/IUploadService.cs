using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Files added to a library from the app. A file is first staged in the library's own
// .armaria-uploads folder, sent in pieces; nothing of it is in the library until it's added.
public interface IUploadService
{
    // Tries a real write in the library's .armaria-uploads folder (made if it's missing): an
    // empty file, written and removed again. Run fresh every time a library is chosen. Not
    // found when there's no such library, or this user can't see it.
    UploadCheck Check(UserData user, long libraryId);

    // Starts an upload of one file into a library and makes its empty staged file. A device
    // has one upload at a time: its earlier one, if any, is cancelled.
    UploadResult Start(UserData user, long deviceId, long libraryId, string fileName, long size);

    // The user's own upload, or null. One whose library is gone, or is no longer one this
    // user can see, ends here: it's dropped with its staged file, and null is returned.
    StagedUpload Get(UserData user, string id);

    // Appends a piece that starts at offset. A piece that has already arrived (a retry whose
    // answer was lost) changes nothing and succeeds; Upload.Received says where to go on.
    Task<UploadResult> Append(UserData user, string id, long offset, Stream content, CancellationToken token);

    // Deletes the staged file. False when there's no such upload of this user's.
    bool Cancel(UserData user, string id);

    // Deletes what's been left in a library's .armaria-uploads folder for a day: uploads
    // nobody finished or cancelled, and anything else in there.
    void Sweep(LibraryData library);
}
