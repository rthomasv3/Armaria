namespace Armaria.Server.Services.Models;

// An edition's metadata as the user wants it, before validation. Replaces every field.
public sealed class EditionEdit
{
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public string Isbn { get; set; }
    public string Language { get; set; }
    public int? PageCount { get; set; }
}
