using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Search;

// Library search: what's typed is one phrase that must appear in a single name, and
// results are one list in a simple order.
//
//   Matching: the query and every name go through SearchText (folded, punctuation as
//   spaces), and a name matches when it contains the query. Names are a book's title
//   or subtitle, an author's name or sort name, a series' name.
//   Order: the name is the query, then starts with it, then contains it (a book's
//   subtitle comes after its title); on a tie authors, then series, then books; then
//   alphabetical by sort name.
//   Visibility: books, names and links are read unfiltered, then every matched book and
//   every book an author or series is counted by goes through the visibility filter.
//   Nothing is shown or counted that the user can't see.
//   Kinds: only the kinds asked for are read, so an author search never reads the books.
public sealed class SearchService : ISearchService
{
    public const int MaxLimit = 100;

    // How a name matched, best first.
    private const int Exact = 0;
    private const int Starts = 1;
    private const int Contains = 2;
    private const int InSubtitle = 3;

    private readonly ISearchRepository _search;
    private readonly IBookRepository _books;

    public SearchService(ISearchRepository search, IBookRepository books)
    {
        _search = search;
        _books = books;
    }

    public SearchPageData Search(SearchQuery query, UserData user)
    {
        SearchPageData page = new SearchPageData();
        string phrase = SearchText.Of(query.Text?.Trim());
        if (phrase.Length == 0 || query.Kinds == SearchKinds.None)
        {
            return page;
        }

        List<Candidate> books = query.Kinds.HasFlag(SearchKinds.Books) ? MatchBooks(phrase) : new List<Candidate>();
        bool anyNames = query.Kinds.HasFlag(SearchKinds.Authors) || query.Kinds.HasFlag(SearchKinds.Series);
        SearchNamesData names = anyNames ? _search.ReadNames() : new SearchNamesData();
        List<Candidate> authors = query.Kinds.HasFlag(SearchKinds.Authors)
            ? MatchNames(phrase, names.People, SearchHitKind.Author, true)
            : new List<Candidate>();
        List<Candidate> series = query.Kinds.HasFlag(SearchKinds.Series)
            ? MatchNames(phrase, names.Series, SearchHitKind.Series, false)
            : new List<Candidate>();

        // Every book anything here would show or count, through the filter at once.
        List<SearchLinkData> authorLinks = _search.ReadLinks(SearchLinkKind.Author, authors.ConvertAll(c => c.Id));
        List<SearchLinkData> seriesLinks = _search.ReadLinks(SearchLinkKind.Series, series.ConvertAll(c => c.Id));
        HashSet<long> needed = new HashSet<long>();
        books.ForEach(c => needed.Add(c.Id));
        authorLinks.ForEach(l => needed.Add(l.BookId));
        seriesLinks.ForEach(l => needed.Add(l.BookId));
        HashSet<long> visible = _search.VisibleBooks(needed, user.Id);

        List<Candidate> all = new List<Candidate>();
        all.AddRange(books.FindAll(c => visible.Contains(c.Id)));
        all.AddRange(CountAuthors(authors, authorLinks, visible));
        all.AddRange(GroupSeries(series, seriesLinks, visible));

        page.Total = all.Count;
        int offset = Math.Clamp(query.Offset, 0, all.Count);
        int count = Math.Min(Math.Clamp(query.Limit, 1, MaxLimit), all.Count - offset);
        List<Candidate> ranked = Best(all, offset + count);
        page.Hits.AddRange(Describe(ranked.GetRange(offset, count), phrase, names, user.Id));
        return page;
    }

    // The best `count` candidates in order. A broad search matches most of the library,
    // and a page only needs the order up to its own end, so this keeps a heap of that
    // many instead of sorting everything.
    private static List<Candidate> Best(List<Candidate> all, int count)
    {
        // Worst first, so the head is the one to drop.
        PriorityQueue<Candidate, Candidate> kept = new PriorityQueue<Candidate, Candidate>(count + 1, Comparer<Candidate>.Create((a, b) => BestFirst(b, a)));
        foreach (Candidate candidate in all)
        {
            if (kept.Count < count)
            {
                kept.Enqueue(candidate, candidate);
            }
            else if (count > 0 && BestFirst(candidate, kept.Peek()) < 0)
            {
                kept.DequeueEnqueue(candidate, candidate);
            }
        }
        List<Candidate> best = new List<Candidate>(kept.Count);
        while (kept.Count > 0)
        {
            best.Add(kept.Dequeue());
        }
        best.Reverse();
        return best;
    }

    // A match and its place in the list.
    private sealed class Candidate
    {
        public SearchHitKind Kind { get; init; }
        public long Id { get; set; }
        public int Quality { get; set; }
        public string Name { get; set; }
        public string SortName { get; set; }
        public SearchMatchField Field { get; init; }
        public string Subtitle { get; init; }
        public int BookCount { get; set; }
        // Series: the visible books counted, across same-named series.
        public HashSet<long> Books { get; init; }
    }

    private static readonly Comparison<Candidate> BestFirst = (a, b) =>
    {
        int order = a.Quality.CompareTo(b.Quality);
        if (order == 0)
        {
            order = a.Kind.CompareTo(b.Kind);
        }
        if (order == 0)
        {
            order = string.Compare(a.SortName, b.SortName, StringComparison.OrdinalIgnoreCase);
        }
        return order == 0 ? a.Id.CompareTo(b.Id) : order;
    };

    // -1 when the name doesn't contain the phrase.
    private static int Quality(string name, string phrase)
    {
        int at = name.IndexOf(phrase, StringComparison.Ordinal);
        if (at < 0)
        {
            return -1;
        }
        return name.Length == phrase.Length ? Exact : at == 0 ? Starts : Contains;
    }

    private List<Candidate> MatchBooks(string phrase)
    {
        List<Candidate> matched = new List<Candidate>();
        foreach (SearchableBookData book in _search.ReadBooks())
        {
            int quality = Quality(SearchText.Of(book.Title), phrase);
            SearchMatchField field = SearchMatchField.Name;
            if (quality < 0 && book.Subtitle != null && Quality(SearchText.Of(book.Subtitle), phrase) >= 0)
            {
                quality = InSubtitle;
                field = SearchMatchField.Subtitle;
            }
            if (quality >= 0)
            {
                matched.Add(new Candidate
                {
                    Kind = SearchHitKind.Book,
                    Id = book.Id,
                    Quality = quality,
                    Name = book.Title,
                    SortName = book.SortTitle,
                    Field = field,
                    Subtitle = field == SearchMatchField.Subtitle ? book.Subtitle : null,
                });
            }
        }
        return matched;
    }

    private static List<Candidate> MatchNames(string phrase, Dictionary<long, SearchableNameData> names, SearchHitKind kind, bool bySortName)
    {
        List<Candidate> matched = new List<Candidate>();
        foreach (KeyValuePair<long, SearchableNameData> name in names)
        {
            int quality = Quality(SearchText.Of(name.Value.Name), phrase);
            SearchMatchField field = SearchMatchField.Name;
            if (bySortName)
            {
                // Ranked by the better of the two ("drummond" starts "Drummond, Ada"), but
                // shown in the name whenever the name has it too.
                int bySort = Quality(SearchText.Of(name.Value.SortName), phrase);
                if (bySort >= 0 && (quality < 0 || bySort < quality))
                {
                    field = quality < 0 ? SearchMatchField.SortName : SearchMatchField.Name;
                    quality = bySort;
                }
            }
            if (quality >= 0)
            {
                matched.Add(new Candidate
                {
                    Kind = kind,
                    Id = name.Key,
                    Quality = quality,
                    Name = name.Value.Name,
                    SortName = name.Value.SortName,
                    Field = field,
                });
            }
        }
        return matched;
    }

    // Authors with at least one visible book, and how many.
    private static List<Candidate> CountAuthors(List<Candidate> authors, List<SearchLinkData> links, HashSet<long> visible)
    {
        Dictionary<long, int> counts = new Dictionary<long, int>();
        foreach (SearchLinkData link in links)
        {
            if (visible.Contains(link.BookId))
            {
                counts[link.Id] = counts.GetValueOrDefault(link.Id) + 1;
            }
        }
        List<Candidate> shown = new List<Candidate>();
        foreach (Candidate author in authors)
        {
            if (counts.TryGetValue(author.Id, out int count))
            {
                author.BookCount = count;
                shown.Add(author);
            }
        }
        return shown;
    }

    // Same-named series in different libraries are one result (a series page shows them
    // together), under the lowest id, counted like the series page: visible books in any
    // of them. Grouped as SQLite's NOCASE does (A-Z only), like that page. A series with no
    // book the user can see takes no part: one in a library they can't see never lends the
    // result its id or its spelling.
    private static List<Candidate> GroupSeries(List<Candidate> series, List<SearchLinkData> links, HashSet<long> visible)
    {
        Dictionary<long, HashSet<long>> booksOf = new Dictionary<long, HashSet<long>>();
        foreach (SearchLinkData link in links)
        {
            if (visible.Contains(link.BookId))
            {
                if (!booksOf.TryGetValue(link.Id, out HashSet<long> books))
                {
                    booksOf[link.Id] = books = new HashSet<long>();
                }
                books.Add(link.BookId);
            }
        }

        Dictionary<string, Candidate> groups = new Dictionary<string, Candidate>();
        foreach (Candidate one in series)
        {
            if (booksOf.TryGetValue(one.Id, out HashSet<long> books))
            {
                string key = AsciiLower(one.Name);
                if (!groups.TryGetValue(key, out Candidate group))
                {
                    groups[key] = group = new Candidate
                    {
                        Kind = SearchHitKind.Series,
                        Id = one.Id,
                        Quality = one.Quality,
                        Name = one.Name,
                        SortName = one.SortName,
                        Field = one.Field,
                        Books = new HashSet<long>(),
                    };
                }
                else if (one.Id < group.Id)
                {
                    group.Id = one.Id;
                    group.Name = one.Name;
                    group.SortName = one.SortName;
                }
                group.Books.UnionWith(books);
            }
        }
        List<Candidate> shown = new List<Candidate>();
        foreach (Candidate group in groups.Values)
        {
            group.BookCount = group.Books.Count;
            shown.Add(group);
        }
        return shown;
    }

    // The slice's results in full: book summaries, highlights, series authors.
    private List<SearchHitData> Describe(List<Candidate> slice, string phrase, SearchNamesData names, long userId)
    {
        List<long> bookIds = new List<long>();
        List<long> seriesBooks = new List<long>();
        foreach (Candidate candidate in slice)
        {
            if (candidate.Kind == SearchHitKind.Book)
            {
                bookIds.Add(candidate.Id);
            }
            else if (candidate.Kind == SearchHitKind.Series)
            {
                seriesBooks.AddRange(candidate.Books);
            }
        }
        Dictionary<long, BookSummaryData> summaries = new Dictionary<long, BookSummaryData>();
        foreach (BookSummaryData book in _books.ListSummaries(bookIds, userId))
        {
            summaries[book.Id] = book;
        }
        Dictionary<long, List<long>> authorsOf = new Dictionary<long, List<long>>();
        foreach (SearchLinkData link in _search.ReadAuthorsOf(seriesBooks))
        {
            if (!authorsOf.TryGetValue(link.BookId, out List<long> people))
            {
                authorsOf[link.BookId] = people = new List<long>();
            }
            people.Add(link.Id);
        }

        List<SearchHitData> hits = new List<SearchHitData>();
        foreach (Candidate candidate in slice)
        {
            SearchHitData hit = new SearchHitData
            {
                Kind = candidate.Kind,
                Id = candidate.Id,
                Name = candidate.Name,
                MatchField = candidate.Field,
                BookCount = candidate.BookCount,
            };
            string matched = candidate.Field switch
            {
                SearchMatchField.Subtitle => candidate.Subtitle,
                SearchMatchField.SortName => candidate.SortName,
                _ => candidate.Name,
            };
            if (SearchText.Find(matched, phrase) is (int start, int length))
            {
                hit.MatchStart = start;
                hit.MatchLength = length;
            }

            if (candidate.Kind == SearchHitKind.Book)
            {
                // Missing only if it was removed since the search read it.
                if (!summaries.TryGetValue(candidate.Id, out BookSummaryData book))
                {
                    continue;
                }
                hit.Book = book;
                hit.Subtitle = candidate.Subtitle;
            }
            else if (candidate.Kind == SearchHitKind.Author)
            {
                hit.SortName = candidate.Field == SearchMatchField.SortName ? candidate.SortName : null;
            }
            else
            {
                hit.Authors.AddRange(SeriesAuthors(candidate.Books, authorsOf, names));
            }
            hits.Add(hit);
        }
        return hits;
    }

    // Who wrote a series' books, most books first, then by sort name, like the series page.
    private static List<PersonRefData> SeriesAuthors(HashSet<long> books, Dictionary<long, List<long>> authorsOf, SearchNamesData names)
    {
        Dictionary<long, int> counts = new Dictionary<long, int>();
        foreach (long book in books)
        {
            if (authorsOf.TryGetValue(book, out List<long> people))
            {
                foreach (long person in people)
                {
                    counts[person] = counts.GetValueOrDefault(person) + 1;
                }
            }
        }
        List<KeyValuePair<long, int>> ordered = new List<KeyValuePair<long, int>>(counts);
        ordered.Sort((a, b) =>
        {
            int order = b.Value.CompareTo(a.Value);
            return order == 0
                ? string.Compare(names.People[a.Key].SortName, names.People[b.Key].SortName, StringComparison.OrdinalIgnoreCase)
                : order;
        });
        return ordered.ConvertAll(pair => new PersonRefData { Id = pair.Key, Name = names.People[pair.Key].Name });
    }

    private static string AsciiLower(string text)
    {
        char[] chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= 'A' && chars[i] <= 'Z')
            {
                chars[i] = (char)(chars[i] + ('a' - 'A'));
            }
        }
        return new string(chars);
    }
}
