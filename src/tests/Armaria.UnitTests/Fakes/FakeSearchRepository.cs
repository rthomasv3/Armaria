using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

// Books, names and links in memory; Hidden books fail the visibility filter.
public sealed class FakeSearchRepository : ISearchRepository
{
    public List<SearchableBookData> Books { get; } = new List<SearchableBookData>();
    public SearchNamesData Names { get; } = new SearchNamesData();
    public List<SearchLinkData> AuthorLinks { get; } = new List<SearchLinkData>();
    public List<SearchLinkData> SeriesLinks { get; } = new List<SearchLinkData>();
    public HashSet<long> Hidden { get; } = new HashSet<long>();
    public int BookReads { get; private set; }
    public int NameReads { get; private set; }

    public void AddBook(long id, string title, string subtitle = null, string sortTitle = null)
    {
        Books.Add(new SearchableBookData { Id = id, Title = title, Subtitle = subtitle, SortTitle = sortTitle ?? title });
    }

    public void AddAuthor(long bookId, long personId, string name, string sortName = null)
    {
        AuthorLinks.Add(new SearchLinkData(bookId, personId));
        Names.People[personId] = new SearchableNameData { Name = name, SortName = sortName ?? name };
    }

    public void AddSeries(long bookId, long seriesId, string name)
    {
        SeriesLinks.Add(new SearchLinkData(bookId, seriesId));
        Names.Series[seriesId] = new SearchableNameData { Name = name, SortName = name };
    }

    public List<SearchableBookData> ReadBooks()
    {
        BookReads++;
        return Books;
    }

    public SearchNamesData ReadNames()
    {
        NameReads++;
        return Names;
    }

    public List<SearchLinkData> ReadLinks(SearchLinkKind kind, List<long> ids)
    {
        return (kind == SearchLinkKind.Author ? AuthorLinks : SeriesLinks).FindAll(link => ids.Contains(link.Id));
    }

    public List<SearchLinkData> ReadAuthorsOf(List<long> bookIds)
    {
        return AuthorLinks.FindAll(link => bookIds.Contains(link.BookId));
    }

    public HashSet<long> VisibleBooks(ICollection<long> bookIds, long userId)
    {
        HashSet<long> visible = new HashSet<long>(bookIds);
        visible.ExceptWith(Hidden);
        return visible;
    }
}
