using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.V1.Responses;

namespace Armaria.Server.Endpoints.V1;

// Comic data to its responses.
internal static class ComicMapping
{
    public static ComicSeriesTileResponse ToTile(ComicSeriesTileData tile)
    {
        return new ComicSeriesTileResponse
        {
            Id = tile.Id,
            Name = tile.Name,
            BookCount = tile.BookCount,
            Unit = tile.Unit,
            FinishedCount = tile.FinishedCount,
            Started = tile.Started,
            AllBooks = tile.AllBooks,
            Book = BookEndpoints.ToSummaries(new List<BookSummaryData> { tile.First })[0],
        };
    }

    public static ComicSeriesResponse ToSeries(ComicSeriesDetailsData series)
    {
        List<ComicSeriesEditionResponse> editions = new List<ComicSeriesEditionResponse>();
        foreach (ComicSeriesEditionData edition in series.Editions)
        {
            List<BookSummaryResponse> summaries = BookEndpoints.ToSummaries(edition.Books.ConvertAll(b => b.Book));
            List<ComicBookResponse> books = new List<ComicBookResponse>();
            for (int i = 0; i < edition.Books.Count; i++)
            {
                ComicBookData book = edition.Books[i];
                books.Add(new ComicBookResponse
                {
                    Book = summaries[i],
                    VolumeNumber = book.VolumeNumber,
                    VolumeKind = ImportRepository.VolumeKindToDbValue(book.VolumeKind),
                    ChapterNumber = book.ChapterNumber,
                    PageCount = book.PageCount,
                    LastReadAt = book.LastReadAt,
                });
            }
            editions.Add(new ComicSeriesEditionResponse
            {
                Id = edition.Id,
                Name = edition.Name,
                ReadingDirection = ImportRepository.ReadingDirectionToDbValue(edition.ReadingDirection),
                Books = books,
            });
        }
        return new ComicSeriesResponse { SeriesEditions = editions };
    }

    public static ComicPlaceResponse ToPlace(ComicPlaceData place)
    {
        return place == null ? null : new ComicPlaceResponse
        {
            SeriesId = place.SeriesId,
            SeriesName = place.SeriesName,
            SeriesBookCount = place.SeriesBookCount,
            SeriesEditionId = place.SeriesEditionId,
            SeriesEditionName = place.SeriesEditionName,
            VolumeNumber = place.VolumeNumber,
            VolumeKind = ImportRepository.VolumeKindToDbValue(place.VolumeKind),
            ChapterNumber = place.ChapterNumber,
            ReadingDirection = ImportRepository.ReadingDirectionToDbValue(place.ReadingDirection),
            SeriesEditionReadingDirection = ImportRepository.ReadingDirectionToDbValue(place.SeriesEditionReadingDirection),
            Previous = ToNeighbour(place.Previous),
            Next = ToNeighbour(place.Next),
        };
    }

    // "ltr" / "rtl" / "vertical" / null; false for anything else.
    public static bool TryParseDirection(string value, out ReadingDirection? direction)
    {
        direction = ImportRepository.ReadingDirectionFromDbValue(value);
        return value == null || direction != null;
    }

    private static ComicNeighbourResponse ToNeighbour(ComicNeighbourData neighbour)
    {
        return neighbour == null ? null : new ComicNeighbourResponse
        {
            Id = neighbour.Id,
            VolumeNumber = neighbour.VolumeNumber,
            VolumeKind = ImportRepository.VolumeKindToDbValue(neighbour.VolumeKind),
            ChapterNumber = neighbour.ChapterNumber,
        };
    }
}
