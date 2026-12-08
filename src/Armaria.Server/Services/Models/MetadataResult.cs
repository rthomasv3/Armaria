using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class MetadataResult
{
    public MetadataStatus Status { get; set; }
    // The book as the user now sees it. Null unless Success.
    public BookDetailsData Book { get; set; }
}
