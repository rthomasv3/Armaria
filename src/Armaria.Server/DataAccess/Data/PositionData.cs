namespace Armaria.Server.DataAccess.Data;

// One progress row: a user's place in one edition.
public sealed class PositionData
{
    public long EditionId { get; set; }
    public long FileId { get; set; }
    // EPUB spine item, MOBI/AZW3 section, PDF/CBZ page.
    public int ResourceIndex { get; set; }
    // 0-1 within the resource; always 0 for pages.
    public double Progression { get; set; }
    // 0-1 through the whole file, computed by the server; null until the file has a
    // resource index (MOBI/AZW3 before their first open).
    public double? TotalProgression { get; set; }
    public AnchorKind AnchorKind { get; set; }
    public string Anchor { get; set; }
    // When the reading happened, Unix ms.
    public long ReadAt { get; set; }
    public long? DeviceId { get; set; }
    // Read back only: the device's name ("Phone", "Kobo"); null once the device is removed.
    public string DeviceName { get; set; }
    // Read back only: the file's characters of text (estimated by the web reader), for time
    // left; null until the file has been opened there.
    public long? TextLength { get; set; }
}
