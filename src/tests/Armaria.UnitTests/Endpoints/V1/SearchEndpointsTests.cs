using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class SearchEndpointsTests
{
    private sealed class FakeSearchService : ISearchService
    {
        public SearchPageData Page { get; } = new SearchPageData();
        public SearchQuery Last { get; private set; }

        public SearchPageData Search(SearchQuery query, UserData user)
        {
            Last = query;
            return Page;
        }
    }

    private static IResult Call(FakeSearchService service, SearchRequest request)
    {
        return SearchEndpoints.Search(request, service, new CurrentSession(SessionFixtures.Admin()));
    }

    [Fact]
    public void Search_MapsEachKind()
    {
        FakeSearchService service = new FakeSearchService();
        service.Page.Total = 7;
        BookSummaryData book = new BookSummaryData { Id = 3, Title = "Dune", SortTitle = "Dune", CoverPublicId = new string('a', 32), CoverWidth = 400, CoverHeight = 600 };
        book.Authors.Add("Frank Herbert");
        service.Page.Hits.Add(new SearchHitData { Kind = SearchHitKind.Book, Id = 3, Name = "Dune", MatchStart = 0, MatchLength = 4, Book = book });
        service.Page.Hits.Add(new SearchHitData { Kind = SearchHitKind.Author, Id = 5, Name = "Frank Herbert", BookCount = 6, MatchField = SearchMatchField.SortName, SortName = "Herbert, Frank" });
        SearchHitData series = new SearchHitData { Kind = SearchHitKind.Series, Id = 7, Name = "Dune", BookCount = 6 };
        series.Authors.Add(new PersonRefData { Id = 5, Name = "Frank Herbert" });
        service.Page.Hits.Add(series);

        Ok<SearchResponse> ok = Assert.IsType<Ok<SearchResponse>>(Call(service, new SearchRequest { Q = "dune", Kinds = "books, series", Offset = 50, Limit = 25 }));

        Assert.Equal("dune", service.Last.Text);
        Assert.Equal(SearchKinds.Books | SearchKinds.Series, service.Last.Kinds);
        Assert.Equal((50, 25), (service.Last.Offset, service.Last.Limit));
        Assert.Equal(7, ok.Value.Total);
        SearchResultResponse first = ok.Value.Results[0];
        Assert.Equal(("book", "name", 0, 4), (first.Kind, first.MatchField, first.MatchStart, first.MatchLength));
        Assert.Equal($"/covers/{new string('a', 32)}-300.jpg", first.CoverUrl);
        Assert.Equal(new[] { "Frank Herbert" }, first.Authors);
        Assert.Null(first.BookCount);
        Assert.Equal(("author", "sortName", "Herbert, Frank", 6), (ok.Value.Results[1].Kind, ok.Value.Results[1].MatchField, ok.Value.Results[1].SortName, ok.Value.Results[1].BookCount));
        Assert.Equal(("series", 6), (ok.Value.Results[2].Kind, ok.Value.Results[2].BookCount));
        Assert.Equal(new[] { "Frank Herbert" }, ok.Value.Results[2].Authors);
    }

    [Fact]
    public void Search_DefaultsToEverythingFromTheStart()
    {
        FakeSearchService service = new FakeSearchService();

        Call(service, new SearchRequest { Q = "x" });

        Assert.Equal((SearchKinds.All, 0, 50), (service.Last.Kinds, service.Last.Offset, service.Last.Limit));
    }

    [Theory]
    [InlineData("magazines", null, null)]
    [InlineData(null, -1, null)]
    [InlineData(null, null, 0)]
    [InlineData(null, null, 101)]
    public void Search_BadKindsOrSlice_Is400(string kinds, int? offset, int? limit)
    {
        IResult result = Call(new FakeSearchService(), new SearchRequest { Q = "x", Kinds = kinds, Offset = offset, Limit = limit });

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public void Search_TooLong_Is400()
    {
        IResult result = Call(new FakeSearchService(), new SearchRequest { Q = new string('x', SearchEndpoints.MaxQueryLength + 1) });

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }
}
