namespace Armaria.Server.Formats.Models;

public sealed class ReadResult
{
    public ReadStatus Status { get; set; }
    public BookFileInfo Info { get; set; }
    // Why it's unsupported or broken, for the admin's file list.
    public string Problem { get; set; }
}
