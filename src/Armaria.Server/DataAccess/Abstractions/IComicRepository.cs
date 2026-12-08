using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// Comics browsing. A comic belongs to its series through book.series_edition_id (with its
// volume / chapter numbers), never book_series, so these are the comics branches of the
// series features. Every read is limited to the books
// the user can see.
public interface IComicRepository
{
    // A Comics library's series as tiles, one slice in the query's order.
    ComicSeriesPageData ListSeries(ComicSeriesQuery query);

    // A comic series' page; null when it isn't a series in a Comics library or the user can
    // see none of its books.
    ComicSeriesDetailsData GetSeries(long seriesId, long userId);

    // Sets a series edition's reading direction (null clears it). Returns the visible books
    // in it (for the live-updates hint); null when there's no such series edition in that
    // series or the user can see none of its books.
    List<long> SetReadingDirection(long seriesId, long seriesEditionId, ReadingDirection? direction, long userId);
}
