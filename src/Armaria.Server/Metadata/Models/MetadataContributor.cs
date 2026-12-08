namespace Armaria.Server.Metadata.Models;

// A non-author contributor on an edition, with the source's role mapped to a MARC code.
public sealed class MetadataContributor
{
    public string Name { get; set; }
    public string Role { get; set; }
}
