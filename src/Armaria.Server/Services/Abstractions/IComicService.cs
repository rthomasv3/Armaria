using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Abstractions;

// Comics browsing, limited to what the user can see.
public interface IComicService
{
    // A Comics library's series tiles; null when there's no such library or it isn't a
    // Comics library.
    ComicSeriesPageData ListSeries(ComicSeriesQuery query, UserData user);

    // Null when it isn't a comic series or the user can see none of its books.
    ComicSeriesDetailsData GetSeries(long seriesId, UserData user);

    // Sets (null: clears) a series edition's reading direction and tells pages showing its
    // books. False when there's no such series edition the user can see.
    bool SetReadingDirection(long seriesId, long seriesEditionId, ReadingDirection? direction, UserData user);
}
