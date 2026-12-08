namespace Armaria.Server.DataAccess.Data;

// A person's part in a book: who (matched by name) and in what MARC role.
public sealed class ContributorData
{
    // The person's id when read back (author page links); ignored when writing.
    public long Id { get; set; }
    public string Name { get; set; }
    // Used only when the person is new; an existing person keeps theirs.
    public string SortName { get; set; }
    public string Role { get; set; }
}
