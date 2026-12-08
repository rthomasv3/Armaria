namespace Armaria.Server.DataAccess.Data;

// An edition's editable metadata. The name isn't here: it follows the filename suffix.
public sealed class EditionMetadataData
{
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public string Isbn { get; set; }
    public string Language { get; set; }
    public int? PageCount { get; set; }
    // Set when the ISBN changed: the lookup starts over (pending, or no_isbn).
    public LookupState? NewLookupState { get; set; }
}
