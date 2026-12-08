namespace Armaria.Server.Scanning.Models;

public enum FoundFileKind
{
    // .epub, .mobi, .azw3, .pdf
    Book,
    // A known format Armaria doesn't read (problems list).
    Unsupported,
}
