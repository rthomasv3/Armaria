using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeComicService : IComicService
{
    public ComicSeriesPageData Page { get; set; }
    public ComicSeriesDetailsData Series { get; set; }

    public ComicSeriesPageData ListSeries(ComicSeriesQuery query, UserData user) => Page;

    public ComicSeriesDetailsData GetSeries(long seriesId, UserData user) => Series;

    public bool SetReadingDirection(long seriesId, long seriesEditionId, ReadingDirection? direction, UserData user) => Series != null;
}
