namespace Armaria.Server.Imaging;

// A cover in its three stored sizes, all JPEG.
public sealed class ProcessedCover
{
    // Full size (capped at CoverProcessor.MaxFullHeight).
    public byte[] Full { get; set; }
    public byte[] Medium { get; set; }
    public byte[] Small { get; set; }
    // The full-size image's pixel size (stored on the cover row).
    public int Width { get; set; }
    public int Height { get; set; }
}
