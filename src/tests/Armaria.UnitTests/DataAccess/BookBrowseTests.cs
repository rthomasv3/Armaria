using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Browsing queries: sorting, filtering, paging, grouping, author / series scopes, Discover,
// library stats and downloads. Visibility itself is covered in BookRepositoryTests.
public sealed class BookBrowseTests
{
    [Fact]
    public void ListPage_SortsByTitleEitherWay()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Beta");
        Add(db, library, "alpha");
        Add(db, library, "Gamma");

        Assert.Equal(new[] { "alpha", "Beta", "Gamma" }, Titles(db, new BookQuery { LibraryId = library }));
        Assert.Equal(new[] { "Gamma", "Beta", "alpha" }, Titles(db, new BookQuery { LibraryId = library, Descending = true }));
    }

    [Fact]
    public void ListPage_SortsByFirstAuthorWithNoAuthorLast()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "One", authors: new[] { "Zed" });
        Add(db, library, "Two", authors: new[] { "Abe", "Zed" });
        Add(db, library, "Three", authors: new string[0]);

        Assert.Equal(new[] { "Two", "One", "Three" }, Titles(db, new BookQuery { LibraryId = library, Sort = BookSort.Author }));
        Assert.Equal(new[] { "One", "Two", "Three" }, Titles(db, new BookQuery { LibraryId = library, Sort = BookSort.Author, Descending = true }));
    }

    [Fact]
    public void ListPage_SortsByPublishedAndAdded()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Old", year: 1902, addedAt: 3);
        Add(db, library, "Undated", addedAt: 1);
        Add(db, library, "New", year: 2020, addedAt: 2);

        Assert.Equal(new[] { "Old", "New", "Undated" }, Titles(db, new BookQuery { LibraryId = library, Sort = BookSort.Published }));
        Assert.Equal(new[] { "New", "Old", "Undated" }, Titles(db, new BookQuery { LibraryId = library, Sort = BookSort.Published, Descending = true }));
        Assert.Equal(new[] { "Old", "New", "Undated" }, Titles(db, new BookQuery { LibraryId = library, Sort = BookSort.Added, Descending = true }));
    }

    [Fact]
    public void ListPage_TextMatchesTitleAuthorOrSeries_AndTreatsWildcardsLiterally()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "The Final Empire", authors: new[] { "Brandon Sanderson" }, series: new[] { ("Mistborn", 1.0) });
        Add(db, library, "Dune", authors: new[] { "Frank Herbert" });
        Add(db, library, "100% Real", authors: new[] { "Someone" });

        Assert.Equal(new[] { "The Final Empire" }, Titles(db, new BookQuery { LibraryId = library, Text = "final" }));
        Assert.Equal(new[] { "Dune" }, Titles(db, new BookQuery { LibraryId = library, Text = "HERBERT" }));
        Assert.Equal(new[] { "The Final Empire" }, Titles(db, new BookQuery { LibraryId = library, Text = "mistborn" }));
        Assert.Equal(new[] { "100% Real" }, Titles(db, new BookQuery { LibraryId = library, Text = "0%" }));
    }

    // "bronte" finds "Brontë": the text is matched folded, the way library search folds it,
    // in a title, an author's name and a series' name, whichever of the two has the accent.
    [Fact]
    public void ListPage_TextIgnoresAccentsAndCaseOutsideAscii()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Jane Eyre", authors: new[] { "Charlotte Brontë" });
        Add(db, library, "Bronte Country", authors: new[] { "A Walker" });
        Add(db, library, "Łódź Stories", authors: new[] { "Someone" });
        Add(db, library, "The Philosopher’s Stone", authors: new[] { "Someone Else" });
        Add(db, library, "Fantine", authors: new[] { "Victor Hugo" }, series: new[] { ("Les Misérables", 1.0) });
        Add(db, library, "ДОМ", authors: new[] { "Кто-то" });

        Assert.Equal(new[] { "Bronte Country", "Jane Eyre" }, Titles(db, new BookQuery { LibraryId = library, Text = "bronte" }));
        Assert.Equal(new[] { "Bronte Country", "Jane Eyre" }, Titles(db, new BookQuery { LibraryId = library, Text = "BRONTË" }));
        Assert.Equal(new[] { "Łódź Stories" }, Titles(db, new BookQuery { LibraryId = library, Text = "lodz" }));
        Assert.Equal(new[] { "The Philosopher’s Stone" }, Titles(db, new BookQuery { LibraryId = library, Text = "philosopher's" }));
        Assert.Equal(new[] { "Fantine" }, Titles(db, new BookQuery { LibraryId = library, Text = "miserables" }));
        Assert.Equal(new[] { "ДОМ" }, Titles(db, new BookQuery { LibraryId = library, Text = "дом" }));
        Assert.Empty(Titles(db, new BookQuery { LibraryId = library, Text = "brontes" }));
    }

    // Punctuation is matched as typed (the filter isn't library search), and LIKE's
    // wildcards stay literal in a name with an accent too.
    [Fact]
    public void ListPage_TextKeepsPunctuationAndWildcardsLiteral()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Dune: Messiah", authors: new[] { "Frank Herbert" });
        Add(db, library, "Café 100%", authors: new[] { "Someone" });

        Assert.Empty(Titles(db, new BookQuery { LibraryId = library, Text = "dune messiah" }));
        Assert.Equal(new[] { "Dune: Messiah" }, Titles(db, new BookQuery { LibraryId = library, Text = "dune: m" }));
        Assert.Equal(new[] { "Café 100%" }, Titles(db, new BookQuery { LibraryId = library, Text = "cafe 100%" }));
        Assert.Empty(Titles(db, new BookQuery { LibraryId = library, Text = "caf_ 100" }));
        Assert.Empty(Titles(db, new BookQuery { LibraryId = library, Text = "%" + "zzz" }));
    }

    [Fact]
    public void ListPage_FiltersByGenreAndTag()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Space", genres: new[] { "Science Fiction" }, tags: new[] { "Favourite" });
        Add(db, library, "Dragons", genres: new[] { "Fantasy" });

        Assert.Equal(new[] { "Space" }, Titles(db, new BookQuery { LibraryId = library, Genre = "science fiction" }));
        Assert.Equal(new[] { "Space" }, Titles(db, new BookQuery { LibraryId = library, Tag = "Favourite" }));
        Assert.Empty(Titles(db, new BookQuery { LibraryId = library, Genre = "Horror" }));
    }

    [Fact]
    public void ListPage_Pages_WithTheTotalOnTheFirstPageOnly()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        foreach (string title in new[] { "A", "B", "C", "D", "E" })
        {
            Add(db, library, title);
        }

        BookRepository books = new BookRepository(db.ConnectionManager);
        BookPageData first = books.ListPage(new BookQuery { UserId = 1, LibraryId = library, Limit = 2 });
        BookPageData page = books.ListPage(new BookQuery { UserId = 1, LibraryId = library, Offset = 1, Limit = 2 });
        BookPageData grouped = books.ListPage(new BookQuery { UserId = 1, LibraryId = library, Group = BookGrouping.Author, Limit = 2 });

        Assert.Equal(5, first.Total);
        Assert.Null(page.Total);
        Assert.Equal(5, grouped.Total);
        Assert.Equal(new[] { "B", "C" }, page.Books.Select(b => b.Title));
    }

    [Fact]
    public void ListPage_OfASeriesThatIsntThere_IsEmptyWithACount()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        BookRepository books = new BookRepository(db.ConnectionManager);

        BookPageData first = books.ListPage(new BookQuery { UserId = 1, SeriesId = 999, Limit = 2 });
        BookPageData later = books.ListPage(new BookQuery { UserId = 1, SeriesId = 999, Offset = 2, Limit = 2 });

        Assert.Equal(0, first.Total);
        Assert.Empty(first.Books);
        Assert.Null(later.Total);
    }

    [Fact]
    public void GroupedBySeries_GroupsInNameOrderWithNoneLast_BooksInSeriesOrder()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Well of Ascension", series: new[] { ("Mistborn", 2.0) });
        Add(db, library, "Final Empire", series: new[] { ("Mistborn", 1.0) });
        Add(db, library, "Dune", series: new[] { ("Dune", 1.0) });
        Add(db, library, "Standalone");
        BookRepository books = new BookRepository(db.ConnectionManager);
        BookQuery query = new BookQuery { UserId = 1, LibraryId = library, Group = BookGrouping.Series, Sort = BookSort.Series, Limit = 50 };

        BookGroupsData groups = books.ListGroups(query);
        BookPageData page = books.ListPage(query);

        Assert.Equal(new[] { "Dune", "Mistborn", null }, groups.Groups.Select(g => g.Name));
        Assert.Equal(new[] { 1, 2, 1 }, groups.Groups.Select(g => g.Count));
        Assert.Equal(BookRepository.NoGroupKey, groups.Groups[2].Key);
        Assert.Equal(4, groups.Total);
        Assert.Equal(new[] { "Dune", "Final Empire", "Well of Ascension", "Standalone" }, page.Books.Select(b => b.Title));
        Assert.Equal(groups.Groups.SelectMany(g => Enumerable.Repeat(g.Key, g.Count)), page.Books.Select(b => b.GroupKey));
    }

    [Fact]
    public void GroupedByAuthor_ACoAuthoredBookAppearsUnderEach()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Good Omens", authors: new[] { "Terry Pratchett", "Neil Gaiman" });
        Add(db, library, "Mort", authors: new[] { "Terry Pratchett" });
        BookRepository books = new BookRepository(db.ConnectionManager);
        BookQuery query = new BookQuery { UserId = 1, LibraryId = library, Group = BookGrouping.Author, Limit = 50 };

        BookGroupsData groups = books.ListGroups(query);
        BookPageData page = books.ListPage(query);

        Assert.Equal(new[] { "Neil Gaiman", "Terry Pratchett" }, groups.Groups.Select(g => g.Name));
        Assert.Equal(3, page.Total);
        Assert.Equal(new[] { "Good Omens", "Good Omens", "Mort" }, page.Books.Select(b => b.Title));
        Assert.Equal(groups.Groups[0].Key, page.Books[0].GroupKey);
        Assert.Equal(groups.Groups[1].Key, page.Books[1].GroupKey);
    }

    [Fact]
    public void GroupedBySeries_PagingAcrossGroupsKeepsTheOrder()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        for (int i = 1; i <= 3; i++)
        {
            Add(db, library, $"A{i}", series: new[] { ("Alpha", (double)i) });
            Add(db, library, $"B{i}", series: new[] { ("Beta", (double)i) });
        }
        BookRepository books = new BookRepository(db.ConnectionManager);
        BookQuery query = new BookQuery { UserId = 1, LibraryId = library, Group = BookGrouping.Series, Sort = BookSort.Series, Offset = 2, Limit = 2 };

        Assert.Equal(new[] { "A3", "B1" }, books.ListPage(query).Books.Select(b => b.Title));
    }

    [Fact]
    public void SeriesOfTheSameNameInTwoLibraries_AreOneSeries()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long first = ImportRepositoryTests.AddLibrary(db);
        long second = new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "Comics", RootPath = "/c", Type = LibraryType.Books });
        long one = Add(db, first, "Book One", authors: new[] { "Ann" }, series: new[] { ("Saga", 1.0) });
        Add(db, second, "Book Two", authors: new[] { "Ann" }, series: new[] { ("saga", 2.0) });
        Add(db, second, "Book Three", authors: new[] { "Bea" }, series: new[] { ("Saga", 3.0) });
        BookRepository books = new BookRepository(db.ConnectionManager);
        long seriesId = long.Parse(ImportRepositoryTests.Query(db, $"SELECT series_id FROM book_series WHERE book_id = {one}"));

        SeriesSummaryData series = books.GetSeries(seriesId, 1);
        BookPageData page = books.ListPage(new BookQuery { UserId = 1, SeriesId = seriesId, Sort = BookSort.Series, Limit = 50 });
        BookGroupsData groups = books.ListGroups(new BookQuery { UserId = 1, Group = BookGrouping.Series });

        Assert.Equal(3, series.BookCount);
        Assert.Equal(new[] { "Ann", "Bea" }, series.Authors.Select(a => a.Name));
        Assert.Equal(new[] { "Book One", "Book Two", "Book Three" }, page.Books.Select(b => b.Title));
        Assert.Equal(3, Assert.Single(groups.Groups).Count);
    }

    [Fact]
    public void AuthorScope_SpansLibraries_AndUnknownAuthorsAreNull()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long first = ImportRepositoryTests.AddLibrary(db);
        long second = new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "More", RootPath = "/m", Type = LibraryType.Books });
        long one = Add(db, first, "One", authors: new[] { "Ann" });
        Add(db, second, "Two", authors: new[] { "Ann" });
        BookRepository books = new BookRepository(db.ConnectionManager);
        long ann = long.Parse(ImportRepositoryTests.Query(db, $"SELECT person_id FROM book_contributor WHERE book_id = {one}"));

        const long Me = 1;

        Assert.Equal(2, books.GetAuthor(ann, Me).BookCount);
        Assert.Equal(new[] { "One", "Two" }, books.ListPage(new BookQuery { UserId = Me, AuthorId = ann, Limit = 50 }).Books.Select(b => b.Title));
        Assert.Null(books.GetAuthor(9999, Me));
    }

    [Fact]
    public void ListRandomUnread_LeavesOutStartedFinishedAndMissing()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        long user = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        long reading = Add(db, library, "Reading");
        long done = Add(db, library, "Done");
        Add(db, library, "Fresh");
        long gone = Add(db, library, "Gone");
        Execute(db, $@"INSERT INTO reading_status (user_id, book_id, status, changed_at) VALUES ({user}, {reading}, 'in_progress', 1), ({user}, {done}, 'finished', 1);
            UPDATE stored_file SET missing_since = 1 WHERE id = (SELECT f.stored_file_id FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {gone})");

        List<BookSummaryData> picked = new BookRepository(db.ConnectionManager).ListRandomUnread(user, 10);

        Assert.Equal("Fresh", Assert.Single(picked).Title);
    }

    [Fact]
    public void GetLibraryStats_CountsVisibleBooks_AndOnlyProcessedCoversNewestFirst()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        long empty = new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "Empty", RootPath = "/e", Type = LibraryType.Books });
        Add(db, library, "Old", cover: "o", addedAt: 1);
        Add(db, library, "New", cover: "n", addedAt: 2);
        Add(db, library, "Unprocessed", cover: "u", processed: false, addedAt: 3);
        Add(db, library, "None", addedAt: 4);

        List<LibraryStatsData> stats = new BookRepository(db.ConnectionManager).GetLibraryStats(1, 4);

        LibraryStatsData books = stats.Single(s => s.LibraryId == library);
        Assert.Equal(4, books.BookCount);
        Assert.Equal(new[] { new string('n', 32), new string('o', 32) }, books.CoverPublicIds);
        Assert.Equal(0, stats.Single(s => s.LibraryId == empty).BookCount);
    }

    [Fact]
    public void GetFacets_CountsTheBooksInThatLibrary_ByName()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        long other = new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "Other", RootPath = "/o", Type = LibraryType.Books });
        Add(db, library, "One", genres: new[] { "Science Fiction", "Fantasy" }, tags: new[] { "epic" });
        Add(db, library, "Two", genres: new[] { "Fantasy" }, tags: new[] { "Dragons", "epic" });
        Add(db, other, "Elsewhere", genres: new[] { "Romance" });

        LibraryFacetsData facets = new BookRepository(db.ConnectionManager).GetFacets(library, 1);

        Assert.Equal(new[] { "Fantasy 2", "Science Fiction 1" }, facets.Genres.Select(f => $"{f.Name} {f.Count}"));
        Assert.Equal(new[] { "Dragons 1", "epic 2" }, facets.Tags.Select(f => $"{f.Name} {f.Count}"));
    }

    [Fact]
    public void Summaries_CarryTheCoverSize()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        Add(db, library, "Covered", cover: "c");

        BookSummaryData book = Assert.Single(Titled(db, new BookQuery { LibraryId = library }));

        Assert.Equal(400, book.CoverWidth);
        Assert.Equal(600, book.CoverHeight);
    }

    [Fact]
    public void GetDownload_OnlyAPresentFileOfThatBook()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long library = ImportRepositoryTests.AddLibrary(db);
        long shared = Add(db, library, "Shared");
        long another = Add(db, library, "Another");
        long sharedFile = FileOf(db, shared);
        BookRepository books = new BookRepository(db.ConnectionManager);

        const long Me = 1;

        DownloadFileData file = books.GetDownload(shared, sharedFile, Me);
        Assert.Equal("/b", file.LibraryRoot);
        Assert.Equal("Shared.epub", file.RelativePath);
        Assert.Equal(FileFormat.Epub, file.Format);
        Assert.Equal("Shared", file.Sha256);
        Assert.Null(books.GetDownload(another, sharedFile, Me));
        Assert.Null(books.GetDownload(shared, 9999, Me));

        Execute(db, $"UPDATE stored_file SET missing_since = 1 WHERE id = (SELECT stored_file_id FROM file WHERE id = {sharedFile})");
        Assert.Null(books.GetDownload(shared, sharedFile, Me));
    }

    internal static long Add(InMemoryDatabase db, long libraryId, string title, string[] authors = null, (string Name, double Position)[] series = null,
        string[] genres = null, string[] tags = null, int? year = null, long? addedAt = null, string cover = null, bool processed = true)
    {
        ImportData data = ImportRepositoryTests.NewBook(libraryId, title + ".epub", "x", "x", title);
        data.StoredFile.Sha256 = title;
        data.Contributors.Clear();
        data.Series.Clear();
        data.Genres.Clear();
        data.Tags.Clear();
        foreach (string author in authors ?? new string[0])
        {
            data.Contributors.Add(new ContributorData { Name = author, SortName = author, Role = "aut" });
        }
        foreach ((string name, double position) in series ?? new (string, double)[0])
        {
            data.Series.Add(new SeriesEntryData { Name = name, SortName = name, Position = position });
        }
        data.Genres.AddRange(genres ?? new string[0]);
        data.Tags.AddRange(tags ?? new string[0]);
        data.Edition.PublishedYear = year;
        if (cover != null)
        {
            data.Cover = new CoverData { PublicId = new string(cover[0], 32), Source = CoverSource.Embedded, Width = 400, Height = 600, ProcessedAt = processed ? 1 : null };
        }
        ImportedIds ids = new ImportRepository(db.ConnectionManager).Import(data);
        if (addedAt != null)
        {
            Execute(db, $"UPDATE book SET created_at = {addedAt} WHERE id = {ids.BookId}");
        }
        return ids.BookId;
    }

    internal static long FileOf(InMemoryDatabase db, long bookId)
    {
        return long.Parse(ImportRepositoryTests.Query(db, $"SELECT f.id FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {bookId}"));
    }

    private static List<BookSummaryData> Titled(InMemoryDatabase db, BookQuery query)
    {
        query.UserId = query.UserId == 0 ? 1 : query.UserId;
        query.Limit = query.Limit == 0 ? 100 : query.Limit;
        return new BookRepository(db.ConnectionManager).ListPage(query).Books;
    }

    private static List<string> Titles(InMemoryDatabase db, BookQuery query)
    {
        return Titled(db, query).ConvertAll(b => b.Title);
    }

    internal static void Execute(InMemoryDatabase db, string sql)
    {
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
