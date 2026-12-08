namespace Armaria.Server.DataAccess.Data;

// The progress.anchor_kind column ('none', 'cfi', 'koreader_xpointer'): what kind of
// precise spot the anchor holds. The server never parses it (only the KOReader layer will).
public enum AnchorKind
{
    None,
    Cfi,
    KoReaderXPointer,
}
