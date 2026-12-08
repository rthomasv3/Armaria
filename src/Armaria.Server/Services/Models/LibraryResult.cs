using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class LibraryResult
{
    public LibraryStatus Status { get; set; }
    // The saved library. Null unless Success.
    public LibraryData Library { get; set; }
}
