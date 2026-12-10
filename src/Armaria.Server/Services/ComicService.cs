using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Services;

public sealed class ComicService : IComicService
{
    private readonly IComicRepository _comics;
    private readonly ILibraryRepository _libraries;
    private readonly ILiveHints _hints;

    public ComicService(IComicRepository comics, ILibraryRepository libraries, ILiveHints hints)
    {
        _comics = comics;
        _libraries = libraries;
        _hints = hints;
    }

    public ComicSeriesPageData ListSeries(ComicSeriesQuery query, UserData user)
    {
        query.UserId = user.Id;
        LibraryData library = _libraries.GetVisible(query.LibraryId, user.Id);
        return library?.Type == LibraryType.Comics ? _comics.ListSeries(query) : null;
    }

    public ComicSeriesDetailsData GetSeries(long seriesId, UserData user)
    {
        return _comics.GetSeries(seriesId, user.Id);
    }

    public bool SetReadingDirection(long seriesId, long seriesEditionId, ReadingDirection? direction, UserData user)
    {
        List<long> books = _comics.SetReadingDirection(seriesId, seriesEditionId, direction, user.Id);
        if (books != null)
        {
            _hints.BooksUpdated(books);
        }
        return books != null;
    }
}
