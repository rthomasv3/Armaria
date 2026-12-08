using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// GET /api/libraries/v1/{id}/series: a Comics library grid's tiles.
[GaldrJsonSerializable]
public sealed class ListComicSeriesResponse
{
    // Only on the first slice (offset 0); null after.
    public int? Total { get; set; }
    public List<ComicSeriesTileResponse> Series { get; set; }
}

[GaldrJsonSerializable]
public sealed class ComicSeriesTileResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // The Standard series edition's numbered books (or every book in it, with none numbered).
    public int BookCount { get; set; }
    // "volume", "issue", "chapter" or "book" (mixed).
    public string Unit { get; set; }
    public int FinishedCount { get; set; }
    public bool Started { get; set; }
    // Every visible book, Specials and other series editions included: 1 = show the book.
    public int AllBooks { get; set; }
    // The first book in reading order: the tile's cover, and the card for a series of one.
    public BookSummaryResponse Book { get; set; }
}

// The comic part of GET /api/series/v1/{id}: series editions (Standard first), each with
// its books in reading order, Specials last.
[GaldrJsonSerializable]
public sealed class ComicSeriesResponse
{
    public List<ComicSeriesEditionResponse> SeriesEditions { get; set; }
}

[GaldrJsonSerializable]
public sealed class ComicSeriesEditionResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // "ltr", "rtl", "vertical"; null = not set.
    public string ReadingDirection { get; set; }
    public List<ComicBookResponse> Books { get; set; }
}

[GaldrJsonSerializable]
public sealed class ComicBookResponse
{
    public BookSummaryResponse Book { get; set; }
    // Both null: a Special.
    public double? VolumeNumber { get; set; }
    // "volume" or "issue"; null without a volume number.
    public string VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
    public int? PageCount { get; set; }
    // Unix ms; null = never read.
    public long? LastReadAt { get; set; }
}

// A comic's place on its book page.
[GaldrJsonSerializable]
public sealed class ComicPlaceResponse
{
    public long SeriesId { get; set; }
    public string SeriesName { get; set; }
    // Visible books in the whole series: 1 = a one-shot (no series line).
    public int SeriesBookCount { get; set; }
    public long SeriesEditionId { get; set; }
    public string SeriesEditionName { get; set; }
    public double? VolumeNumber { get; set; }
    public string VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
    // The book's own, and its series edition's; null = not set.
    public string ReadingDirection { get; set; }
    public string SeriesEditionReadingDirection { get; set; }
    public ComicNeighbourResponse Previous { get; set; }
    public ComicNeighbourResponse Next { get; set; }
}

[GaldrJsonSerializable]
public sealed class ComicNeighbourResponse
{
    public long Id { get; set; }
    public double? VolumeNumber { get; set; }
    public string VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
}
