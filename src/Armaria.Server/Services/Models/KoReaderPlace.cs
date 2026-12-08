namespace Armaria.Server.Services.Models;

// A KOReader position turned into ours: the chapter and how far through it, and the web
// reader's CFI for it when the pointer lands in the chapter's XHTML.
public sealed class KoReaderPlace
{
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    public string Cfi { get; set; }
}
