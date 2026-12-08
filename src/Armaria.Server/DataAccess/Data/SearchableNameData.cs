namespace Armaria.Server.DataAccess.Data;

// A person's or series' name and sort name ("Brandon Sanderson" / "Sanderson, Brandon").
public sealed class SearchableNameData
{
    public string Name { get; set; }
    public string SortName { get; set; }
}
