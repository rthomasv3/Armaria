namespace Armaria.Server.DataAccess.Data;

// A stored cover image. The files live on disk (ServerConfig.CoversDirectory); this is
// their record.
public sealed class CoverData
{
    public long Id { get; set; }
    // Random 128-bit, 32 lowercase hex characters: the only id in cover URLs.
    public string PublicId { get; set; }
    public CoverSource Source { get; set; }
    // The full-size file's pixel size.
    public int Width { get; set; }
    public int Height { get; set; }
    // Null until the cover worker has made the three sizes (Unix ms).
    public long? ProcessedAt { get; set; }
    public long CreatedAt { get; set; }
}
