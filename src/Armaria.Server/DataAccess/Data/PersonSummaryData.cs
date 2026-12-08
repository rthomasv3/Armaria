namespace Armaria.Server.DataAccess.Data;

// An author page's header: counted over the books this user can see, in every library.
public sealed class PersonSummaryData
{
    public long Id { get; set; }
    public string Name { get; set; }
    public int BookCount { get; set; }
}
