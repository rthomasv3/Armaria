using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A user's reading state for one book: the status (null = never touched) and a position
// per edition they've read, newest first (the first is what Continue reading opens).
public sealed class BookProgressData
{
    public ReadingStateData State { get; set; }
    public List<PositionData> Positions { get; set; } = new List<PositionData>();
    // The user's reading speed; null until the web reader has measured some.
    public ReadingSpeedData Speed { get; set; }
}
