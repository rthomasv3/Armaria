namespace Armaria.Server.Services.Models;

public enum ImportStatus
{
    Imported,
    // No file at that path.
    Missing,
    // Not a format Armaria reads (yet).
    Unsupported,
    // A supported format with a broken structure.
    Broken,
    // DRM or a PDF password: never imported (Armaria doesn't break DRM).
    Protected,
}
