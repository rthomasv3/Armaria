using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class CoverChangeResult
{
    public CoverStatus Status { get; set; }
    // The book as the user now sees it, with the new cover in place.
    public BookDetailsData Book { get; set; }
    // GetEmbedded: the image as it is inside the file.
    public byte[] Image { get; set; }
    public string ContentType { get; set; }
}
