namespace Armaria.Server.Services.Models;

// An uploaded file's own cover, made small for the upload dialog. Never stored.
public sealed class UploadCover
{
    public byte[] Jpeg { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
