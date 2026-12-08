namespace Armaria.Server.DataAccess.Data;

// One section of a grouped listing. Key matches the rows' GroupKey; the books with no
// series / author / genre form the last group, whose Key is "none" and Id and Name null.
public sealed class BookGroupData
{
    public string Key { get; set; }
    // The series, person or genre to link to (for a series group, one of the same-named
    // series).
    public long? Id { get; set; }
    public string Name { get; set; }
    public int Count { get; set; }
}
