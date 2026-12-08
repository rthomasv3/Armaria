namespace Armaria.Server.Services.Models;

public enum LibraryStatus
{
    Success,
    NotFound,
    InvalidName,
    NameTaken,
    InvalidRootPath,
    RootNotFound,
    // Same as, inside, or containing another library's root or the data folder.
    RootOverlaps,
}
