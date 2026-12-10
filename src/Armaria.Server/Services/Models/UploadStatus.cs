namespace Armaria.Server.Services.Models;

public enum UploadStatus
{
    Success,
    // No such library, or no such upload of this user's (never started, cancelled, replaced
    // by a newer one, or swept after a day without activity).
    NotFound,
    InvalidFileName,
    // The library doesn't take this kind of file (UploadResult.Detail says why).
    WrongFormat,
    // Empty, or over the size limit.
    InvalidSize,
    // The library's folder couldn't be written to (UploadResult.Problem says why).
    NotWritable,
    // The piece starts past what has arrived: the sender lost its place.
    WrongOffset,
    // A piece over the piece size, or running past the size the upload was started with.
    PieceTooLarge,
}
