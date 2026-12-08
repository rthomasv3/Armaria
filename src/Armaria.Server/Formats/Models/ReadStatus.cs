namespace Armaria.Server.Formats.Models;

public enum ReadStatus
{
    // Read; Info is set (and may say the file is protected).
    Read,
    // Not a format Armaria reads (yet): goes on the unsupported-files list.
    Unsupported,
    // Looks like a supported format but its structure is broken.
    Broken,
}
