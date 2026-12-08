namespace Armaria.Server.Formats.Models;

// The ComicInfo.xml values the Comics naming convention can fall back on, as written in the
// file (Volume and Number are text there). Null when the file doesn't have them.
public sealed class ComicInfoNames
{
    public string Series { get; set; }
    public string Volume { get; set; }
    public string Number { get; set; }
}
