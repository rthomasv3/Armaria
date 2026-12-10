using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;
using Armaria.Server.Services.Search;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// Phrase matching per name, the order, kinds, paging and visibility (Library Search). The
// repository's own reads are covered in SearchRepositoryTests.
public sealed class SearchServiceTests
{
    private static readonly UserData Me = new UserData { Id = 1, Username = "me", Role = UserRole.User };

    private static (SearchService Service, FakeSearchRepository Data) Make()
    {
        FakeSearchRepository data = new FakeSearchRepository();
        return (new SearchService(data, new FakeBookRepository()), data);
    }

    private static SearchPageData Search(SearchService service, string text, SearchKinds kinds = SearchKinds.All, int offset = 0, int limit = 50)
    {
        return service.Search(new SearchQuery { Text = text, Kinds = kinds, Offset = offset, Limit = limit }, Me);
    }

    private static string[] Names(SearchPageData page)
    {
        return page.Hits.Select(h => h.Name).ToArray();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("…")]
    public void NothingToSearchFor_FindsNothing_WithoutReading(string text)
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "Anything");

        SearchPageData page = Search(service, text);

        Assert.Equal(0, page.Total);
        Assert.Equal(0, data.BookReads + data.NameReads);
    }

    [Fact]
    public void TheTextIsOnePhrase_InOneName()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "A Archive for the Bitter Archive");
        data.AddBook(2, "A Archive for the Bitter Atlas");
        data.AddBook(3, "A Atlas for the Bitter Archive");
        data.AddBook(4, "The Bitter Archive");
        data.AddAuthor(4, 10, "Archie Bitter");

        Assert.Equal(new[] { "A Archive for the Bitter Archive", "A Archive for the Bitter Atlas" }, Names(Search(service, "A Archive for the Bitter")));
        Assert.Equal(new[] { "A Archive for the Bitter Archive" }, Names(Search(service, "A Archive for the Bitter Archive")));
        Assert.Equal(new[] { "The Bitter Archive", "A Atlas for the Bitter Archive", "A Archive for the Bitter Archive" }.OrderBy(n => n),
            Names(Search(service, "bitter archive")).OrderBy(n => n));
        Assert.Empty(Names(Search(service, "archive bitter")));
    }

    [Fact]
    public void Order_ExactThenStartsThenContainsThenSubtitle_AuthorsAndSeriesFirstOnATie()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "The Dune Road");
        data.AddBook(2, "Dune Messiah");
        data.AddBook(3, "Dune");
        data.AddBook(4, "Sands", "A Dune story");
        data.AddBook(5, "Children of Dune");
        data.AddSeries(5, 20, "Dune");
        data.AddAuthor(5, 10, "Dune Smith", "Smith, Dune");

        SearchPageData page = Search(service, "dune");

        Assert.Equal(new[] { "Dune", "Dune", "Dune Smith", "Dune Messiah", "Children of Dune", "The Dune Road", "Sands" }, Names(page));
        Assert.Equal(new[] { SearchHitKind.Series, SearchHitKind.Book, SearchHitKind.Author, SearchHitKind.Book }, page.Hits.Take(4).Select(h => h.Kind));
        Assert.Equal(SearchMatchField.Subtitle, page.Hits[^1].MatchField);
        Assert.Equal("A Dune story", page.Hits[^1].Subtitle);
    }

    [Fact]
    public void FoldsAccentsWidthAndPunctuation_AndHighlightsTheOriginalText()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "Pokémon Adventures");
        data.AddBook(2, "Dune: Messiah");
        data.AddBook(3, "ＯＮＥ ＰＩＥＣＥ");
        data.AddBook(4, "Harry Potter and the Philosopher’s Stone");

        SearchHitData pokemon = Assert.Single(Search(service, "pokemon").Hits);
        SearchHitData dune = Assert.Single(Search(service, "dune messiah").Hits);

        Assert.Equal((0, 7), (pokemon.MatchStart, pokemon.MatchLength));
        Assert.Equal((0, 13), (dune.MatchStart, dune.MatchLength));
        Assert.Equal(new[] { "ＯＮＥ ＰＩＥＣＥ" }, Names(Search(service, "one piece")));
        Assert.Equal(new[] { "Harry Potter and the Philosopher’s Stone" }, Names(Search(service, "philosopher's stone")));
    }

    [Fact]
    public void Authors_MatchTheirSortName_AndCountVisibleBooks()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "One");
        data.AddBook(2, "Two");
        data.AddBook(3, "Secret");
        data.Hidden.Add(3);
        data.AddAuthor(1, 10, "Brandon Sanderson", "Sanderson, Brandon");
        data.AddAuthor(2, 10, "Brandon Sanderson", "Sanderson, Brandon");
        data.AddAuthor(3, 10, "Brandon Sanderson", "Sanderson, Brandon");
        data.AddAuthor(3, 11, "Brandon Hidden", "Hidden, Brandon");

        SearchHitData byName = Assert.Single(Search(service, "brandon", SearchKinds.Authors).Hits);
        SearchHitData bySort = Assert.Single(Search(service, "sanderson, b", SearchKinds.Authors).Hits);

        Assert.Equal(2, byName.BookCount);
        SearchHitData bySurname = Assert.Single(Search(service, "sanderson", SearchKinds.Authors).Hits);
        Assert.Equal(SearchMatchField.Name, bySurname.MatchField);
        Assert.Equal((8, 9), (bySurname.MatchStart, bySurname.MatchLength));
        Assert.Equal(SearchMatchField.SortName, bySort.MatchField);
        Assert.Equal("Sanderson, Brandon", bySort.SortName);
        Assert.Equal((0, 12), (bySort.MatchStart, bySort.MatchLength));
    }

    [Fact]
    public void Series_OfTheSameName_AreOneResult_CountingVisibleBooks_WithTheirAuthors()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "The Final Empire");
        data.AddSeries(1, 21, "Mistborn");
        data.AddAuthor(1, 10, "Brandon Sanderson");
        data.AddBook(2, "The Well of Ascension");
        data.AddSeries(2, 20, "mistborn");
        data.AddAuthor(2, 10, "Brandon Sanderson");
        data.AddBook(3, "Hidden");
        data.AddSeries(3, 20, "mistborn");
        data.AddAuthor(3, 11, "Someone Else");
        data.Hidden.Add(3);

        SearchHitData series = Assert.Single(Search(service, "mist", SearchKinds.Series).Hits);

        Assert.Equal(20, series.Id);
        Assert.Equal(2, series.BookCount);
        Assert.Equal(new[] { "Brandon Sanderson" }, series.Authors.Select(a => a.Name));
    }

    // A series of the same name in a library the user can't see, with a lower id and its own
    // spelling: the result is the one they can see, and a series only there isn't found.
    [Fact]
    public void Series_OfTheSameNameTheUserCantSee_LendsNeitherItsIdNorItsSpelling()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "The Final Empire");
        data.AddSeries(1, 21, "Mistborn");
        data.AddBook(2, "Hidden");
        data.AddSeries(2, 20, "MISTBORN");
        data.AddBook(3, "Also Hidden");
        data.AddSeries(3, 19, "Mistwraith");
        data.Hidden.Add(2);
        data.Hidden.Add(3);

        SearchPageData page = Search(service, "mist", SearchKinds.Series);

        SearchHitData series = Assert.Single(page.Hits);
        Assert.Equal(1, page.Total);
        Assert.Equal(21, series.Id);
        Assert.Equal("Mistborn", series.Name);
        Assert.Equal(1, series.BookCount);
    }

    [Fact]
    public void BooksTheUserCannotSee_AreNeitherShownNorCounted()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "Dragon");
        data.AddBook(2, "Dragon Hidden");
        data.Hidden.Add(2);
        data.AddAuthor(2, 10, "Dragon Author");

        SearchPageData page = Search(service, "dragon");

        Assert.Equal(1, page.Total);
        Assert.Equal(new[] { "Dragon" }, Names(page));
    }

    [Fact]
    public void OnlyTheKindsAskedFor_AreRead()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        data.AddBook(1, "Ann's Book");
        data.AddAuthor(1, 10, "Ann");

        SearchPageData authors = Search(service, "ann", SearchKinds.Authors);
        Assert.Equal(0, data.BookReads);
        SearchPageData books = Search(service, "ann", SearchKinds.Books);

        Assert.Equal(new[] { SearchHitKind.Author }, authors.Hits.Select(h => h.Kind));
        Assert.Equal(new[] { SearchHitKind.Book }, books.Hits.Select(h => h.Kind));
        Assert.Equal(1, data.NameReads);
    }

    [Fact]
    public void Pages_WithTheTotal()
    {
        (SearchService service, FakeSearchRepository data) = Make();
        for (int i = 1; i <= 120; i++)
        {
            data.AddBook(i, $"Book of Days {i:000}");
        }

        SearchPageData first = Search(service, "days", limit: 50);
        SearchPageData last = Search(service, "days", offset: 100, limit: 50);
        SearchPageData past = Search(service, "days", offset: 500);

        Assert.Equal(120, first.Total);
        Assert.Equal(50, first.Hits.Count);
        Assert.Equal("Book of Days 001", first.Hits[0].Name);
        Assert.Equal(new[] { "Book of Days 101", "Book of Days 120" }, new[] { last.Hits[0].Name, last.Hits[^1].Name });
        Assert.Empty(past.Hits);
        Assert.Equal(120, past.Total);
    }
}
