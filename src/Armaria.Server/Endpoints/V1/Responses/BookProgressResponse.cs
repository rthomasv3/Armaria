using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// The signed-in user's reading state for a book.
[GaldrJsonSerializable]
public sealed class BookProgressResponse
{
    // "unread", "in_progress" or "finished".
    public string Status { get; set; }
    public long? StartedAt { get; set; }
    // When it was finished; null unless finished.
    public long? FinishedAt { get; set; }
    // One per edition read, newest first: the first is what Continue reading opens.
    public List<PositionResponse> Positions { get; set; }
    // The user's measured reading speed, so the reader carries on from it; null until the
    // web reader has measured some.
    public ReadingSpeedResponse ReadingSpeed { get; set; }
}

[GaldrJsonSerializable]
public sealed class ReadingSpeedResponse
{
    // Characters of text a minute.
    public double CharsPerMinute { get; set; }
    // Minutes of reading measured behind it.
    public double Minutes { get; set; }
}
