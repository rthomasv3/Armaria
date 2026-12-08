namespace Armaria.Server.Services.Models;

public enum CoverStatus
{
    Success,
    // No such book or edition, or none the user can see.
    NotFound,
    // Not "embedded" or "openlibrary".
    InvalidSource,
    // Not one of the source's cover ids.
    InvalidCoverId,
    // None of the edition's (present, readable) files has a cover inside.
    NoEmbeddedCover,
    // The source has no such image.
    NotAtSource,
    SourceUnavailable,
    // AVIF, HEIC, GIF, BMP... - only JPEG, PNG and WebP are accepted.
    UnsupportedFormat,
    // Not decodable, or over the pixel limit.
    InvalidImage,
    TooLarge,
}
