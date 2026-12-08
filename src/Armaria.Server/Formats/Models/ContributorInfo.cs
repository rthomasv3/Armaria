namespace Armaria.Server.Formats.Models;

public sealed class ContributorInfo
{
    public string Name { get; set; }
    // "Sanderson, Brandon" when the file says; null otherwise (derived at import).
    public string SortName { get; set; }
    // MARC relator code: aut, ill, trl, ctb, ...
    public string Role { get; set; }
}
