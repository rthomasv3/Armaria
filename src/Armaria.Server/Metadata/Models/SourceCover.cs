namespace Armaria.Server.Metadata.Models;

// One cover a metadata source offers for an edition.
public sealed class SourceCover
{
    // The source's id for the image (Open Library: the numeric cover id).
    public string Id { get; set; }
    // The matched edition's own cover; false = from another edition of the same work.
    public bool FromEdition { get; set; }
    // A small preview straight from the source.
    public string PreviewUrl { get; set; }
}
