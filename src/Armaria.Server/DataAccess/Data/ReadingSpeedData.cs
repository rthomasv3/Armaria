namespace Armaria.Server.DataAccess.Data;

// A user's reading speed as the web reader measures it: characters of text a minute, a
// running average over the reading time behind it.
public sealed class ReadingSpeedData
{
    public double CharsPerMinute { get; set; }
    // Minutes of reading measured so far.
    public double Minutes { get; set; }
    public long UpdatedAt { get; set; }
}
