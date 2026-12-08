namespace Armaria.Server.DataAccess.Data;

public sealed class LibraryData
{
    public long Id { get; set; }
    public string Name { get; set; }
    // Absolute path of the library's root folder inside the container.
    public string RootPath { get; set; }
    public LibraryType Type { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
}
