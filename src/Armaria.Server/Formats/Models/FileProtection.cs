namespace Armaria.Server.Formats.Models;

public enum FileProtection
{
    None,
    // Encrypted by a store (MOBI encryption flag, EPUB encryption.xml). Never bypassed.
    Drm,
    // A PDF that needs a password to open at all (owner-only restrictions don't count).
    Password,
}
