namespace Armaria.Server.Services.Models;

// A place to send KOReader for a document.
public sealed class KoSyncPosition
{
    public string Progress { get; set; }
    // Our total progression, 0-1 (0 before the file has a resource index).
    public double Percentage { get; set; }
    // The name of the device that read it ("Phone", "Kobo"), shown in KOReader's prompt,
    // and a stable id for it.
    public string Device { get; set; }
    public string DeviceId { get; set; }
    // When it was read, Unix seconds (server clock).
    public long Timestamp { get; set; }
}
