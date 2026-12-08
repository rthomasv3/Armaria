namespace Armaria.Server.Formats.Models;

public sealed class CoverImage
{
    public byte[] Data { get; set; }
    // From the file's own declaration where there is one ("image/jpeg"); may be null.
    public string MediaType { get; set; }
}
