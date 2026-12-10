namespace Armaria.Server.Services.Models;

public enum UploadPreviewStatus
{
    Success,
    // No such upload of this user's, or its staged file is gone.
    NotFound,
    // Not every piece has arrived yet.
    Incomplete,
    // The book the file was meant for isn't in this library.
    BookNotFound,
    // A field is too long, or a list has too many entries.
    InvalidFields,
}
