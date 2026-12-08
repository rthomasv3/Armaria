using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// KOReader's EPUB pointers <-> the web reader's CFIs, against the file's own XHTML
// (Positions/EpubPositions).
public interface IKoReaderConverter
{
    // Where a KOReader pointer is in an EPUB file: its chapter, the share of the chapter's
    // text before it, and the CFI. Null when the file isn't an EPUB on disk or the pointer
    // isn't one; a pointer whose chapter can't be read or that lands nowhere keeps its
    // chapter, at its start, with no CFI.
    KoReaderPlace FromKoReader(long fileId, string xpointer);

    // KOReader's pointer for a web reader CFI in chapter `resourceIndex`: the exact
    // character, else the element, else the chapter's start. Null when the file isn't an
    // EPUB on disk or the chapter doesn't exist.
    string ToKoReader(long fileId, int resourceIndex, string cfi);
}
