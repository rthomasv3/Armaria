using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

public interface ICoverService
{
    // Writes the original image under a new random public id, to be made into the three
    // sizes later by the cover worker (MakeSizes); only its header is read now, for the
    // size. Returns the cover's record, unprocessed and not yet in the database (the caller
    // saves it with whatever uses it), or null when it isn't an image Skia can open.
    CoverData StoreCover(byte[] image, CoverSource source);

    // Makes the three JPEG sizes from a stored original, then deletes the original. False
    // when the original is gone or can't be decoded (it's deleted then too).
    bool MakeSizes(string publicId);

    // The file for a cover URL, or null for a malformed id or a missing file.
    string GetCoverFile(string publicId, CoverSize size);

    // Deletes cover rows no edition uses, then cover files and waiting originals with no
    // row. Files younger than an hour are left alone: an import writes the original before
    // its transaction.
    // Returns how many covers' files were deleted.
    int RemoveOrphans();
}
