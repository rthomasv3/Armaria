namespace Armaria.Server.Metadata.Models;

// A downloaded cover: the bytes, or none because the source has no such image (Failed
// false) or the download didn't work (Failed true, worth retrying).
public sealed class CoverDownload
{
    public byte[] Bytes { get; set; }

    public bool Failed { get; set; }
}
