namespace Armaria.Server.Storage;

public sealed class FileDetails
{
    // The file name alone, without its folder.
    public string Name { get; set; }
    public long SizeBytes { get; set; }
    // Unix milliseconds UTC.
    public long ModifiedAt { get; set; }
}
