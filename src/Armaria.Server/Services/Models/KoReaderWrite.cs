namespace Armaria.Server.Services.Models;

// A KOReader push to save: KOReader's string (kept as it is; null for a page) and where it
// is in our terms. A MOBI's place is only KOReader's share of the whole file (FileShare),
// which the server lays over the file's sections once the web reader has reported them.
public sealed class KoReaderWrite
{
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    public string Anchor { get; set; }
    public double? FileShare { get; set; }
}
