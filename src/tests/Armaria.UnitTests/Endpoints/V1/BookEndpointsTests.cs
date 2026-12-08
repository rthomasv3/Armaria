using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class BookEndpointsTests
{
    [Fact]
    public void ListBooks_MapsBooksForTheSignedInUser()
    {
        BookSummaryData book = new BookSummaryData
        {
            Id = 5,
            Title = "The Black Prism",
            SortTitle = "Black Prism, The",
            CoverPublicId = new string('b', 32),
            CoverWidth = 400,
            CoverHeight = 600,
            GroupKey = "7",
        };
        book.Authors.Add("Brent Weeks");
        book.Series.Add(new SeriesEntryData { Id = 9, Name = "Lightbringer", Position = 1 });
        FakeBookService service = new FakeBookService();
        service.Page.Total = 40;
        service.Page.Books.Add(book);

        IResult result = BookEndpoints.ListBooks(new ListBooksRequest { LibraryId = 1 }, service, Admin());

        ListBooksResponse body = Assert.IsType<Ok<ListBooksResponse>>(result).Value;
        Assert.Equal(40, body.Total);
        BookSummaryResponse item = Assert.Single(body.Books);
        Assert.Equal(5, item.Id);
        Assert.Equal("The Black Prism", item.Title);
        Assert.Equal($"/covers/{new string('b', 32)}-300.jpg", item.CoverUrl);
        Assert.Equal(400, item.CoverWidth);
        Assert.Equal(600, item.CoverHeight);
        Assert.Equal("7", item.GroupKey);
        Assert.Equal(new[] { "Brent Weeks" }, item.Authors);
        Assert.Equal("Lightbringer", item.Series[0].Name);
        Assert.Equal(9, item.Series[0].Id);
        Assert.Equal(1, item.Series[0].Position);
        Assert.Equal(1, service.LastUserId);
    }

    [Fact]
    public void ListBooks_MissingFlagAndNoCoverSize()
    {
        FakeBookService service = new FakeBookService();
        service.Page.Books.Add(new BookSummaryData { Id = 4, Title = "Gone", Missing = true, CoverWidth = 1, CoverHeight = 1 });

        IResult result = BookEndpoints.ListBooks(new ListBooksRequest { LibraryId = 1, IncludeMissing = true }, service, Admin());

        BookSummaryResponse item = Assert.Single(Assert.IsType<Ok<ListBooksResponse>>(result).Value.Books);
        Assert.True(item.Missing);
        Assert.Null(item.CoverUrl);
        Assert.Null(item.CoverWidth);
    }

    [Fact]
    public void ListBooks_UnknownLibrary_Is404()
    {
        IResult result = BookEndpoints.ListBooks(new ListBooksRequest { LibraryId = 9 }, new FakeBookService { Page = null }, Admin());

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    [Fact]
    public void ListBooks_Defaults()
    {
        FakeBookService service = new FakeBookService();

        BookEndpoints.ListBooks(new ListBooksRequest(), service, Admin());

        BookQuery query = service.LastQuery;
        Assert.Null(query.LibraryId);
        Assert.Equal(BookSort.Title, query.Sort);
        Assert.False(query.Descending);
        Assert.Equal(BookGrouping.None, query.Group);
        Assert.False(query.IncludeMissing);
        Assert.Equal(0, query.Offset);
        Assert.Equal(100, query.Limit);
    }

    [Fact]
    public void ListBooks_PassesEveryParameterOn()
    {
        FakeBookService service = new FakeBookService();
        ListBooksRequest request = new ListBooksRequest
        {
            AuthorId = 4,
            SeriesId = 5,
            Q = "dune",
            Genre = "Fantasy",
            Tag = "Epic",
            IncludeMissing = true,
            Sort = "published",
            Order = "desc",
            Group = "author",
            Offset = 200,
            Limit = 50,
        };

        BookEndpoints.ListBooks(request, service, Admin());

        BookQuery query = service.LastQuery;
        Assert.Equal(4, query.AuthorId);
        Assert.Equal(5, query.SeriesId);
        Assert.Equal("dune|Fantasy|Epic", $"{query.Text}|{query.Genre}|{query.Tag}");
        Assert.True(query.IncludeMissing);
        Assert.Equal(BookSort.Published, query.Sort);
        Assert.True(query.Descending);
        Assert.Equal(BookGrouping.Author, query.Group);
        Assert.Equal(200, query.Offset);
        Assert.Equal(50, query.Limit);
    }

    [Fact]
    public void ListBooks_ReadSortsByLastRead()
    {
        FakeBookService service = new FakeBookService();

        BookEndpoints.ListBooks(new ListBooksRequest { Sort = "read", Order = "desc" }, service, Admin());

        Assert.Equal((BookSort.LastRead, true), (service.LastQuery.Sort, service.LastQuery.Descending));
    }

    [Theory]
    [InlineData("rating", null, null, null, null)]
    [InlineData(null, "up", null, null, null)]
    [InlineData(null, null, "colour", null, null)]
    [InlineData(null, null, null, -1, null)]
    [InlineData(null, null, null, null, 0)]
    [InlineData(null, null, null, null, 501)]
    public void ListBooks_InvalidValues_Are400(string sort, string order, string group, int? offset, int? limit)
    {
        FakeBookService service = new FakeBookService();
        ListBooksRequest request = new ListBooksRequest { Sort = sort, Order = order, Group = group, Offset = offset, Limit = limit };

        IResult result = BookEndpoints.ListBooks(request, service, Admin());

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("invalid-query", problem.ProblemDetails.Extensions["code"]);
        Assert.Null(service.LastQuery);
    }

    [Fact]
    public void ListGroups_MapsGroups_AndNeedsAGrouping()
    {
        FakeBookService service = new FakeBookService();
        service.Groups.Total = 5;
        service.Groups.Groups.Add(new BookGroupData { Key = "mistborn", Id = 3, Name = "Mistborn", Count = 4 });
        service.Groups.Groups.Add(new BookGroupData { Key = "none", Count = 1 });

        IResult result = BookEndpoints.ListGroups(new ListBookGroupsRequest { LibraryId = 1, Group = "series" }, service, Admin());
        IResult ungrouped = BookEndpoints.ListGroups(new ListBookGroupsRequest { LibraryId = 1 }, service, Admin());

        ListBookGroupsResponse body = Assert.IsType<Ok<ListBookGroupsResponse>>(result).Value;
        Assert.Equal(5, body.Total);
        Assert.Equal("mistborn|3|Mistborn|4", $"{body.Groups[0].Key}|{body.Groups[0].Id}|{body.Groups[0].Name}|{body.Groups[0].Count}");
        Assert.Null(body.Groups[1].Id);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(ungrouped).StatusCode);
    }

    [Fact]
    public void Discover_DefaultsTo20_AndCapsTheLimit()
    {
        FakeBookService service = new FakeBookService();
        service.Discovered.Add(new BookSummaryData { Id = 1, Title = "Dune" });

        IResult result = BookEndpoints.Discover(new DiscoverRequest(), service, Admin());
        IResult tooMany = BookEndpoints.Discover(new DiscoverRequest { Limit = 101 }, service, Admin());

        Assert.Equal(20, service.LastLimit);
        Assert.Equal(1, Assert.IsType<Ok<ListBooksResponse>>(result).Value.Total);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(tooMany).StatusCode);
    }

    [Fact]
    public void HomeRows_AskForTheirRow_WithDiscoversLimits()
    {
        FakeBookService service = new FakeBookService();
        service.RowBooks.Add(new BookSummaryData { Id = 1, Title = "Dune", Status = ReadingStatus.InProgress, Progress = 0.4 });

        IResult reading = BookEndpoints.ContinueReading(new DiscoverRequest(), service, Admin());
        Assert.Equal(("continue", 20), (service.LastRow, service.LastLimit));
        BookEndpoints.NextInSeries(new DiscoverRequest { Limit = 5 }, service, Admin());
        Assert.Equal(("next", 5), (service.LastRow, service.LastLimit));
        BookEndpoints.ReadAgain(new DiscoverRequest { Limit = 100 }, service, Admin());
        Assert.Equal(("again", 100), (service.LastRow, service.LastLimit));
        IResult tooMany = BookEndpoints.ReadAgain(new DiscoverRequest { Limit = 101 }, service, Admin());

        BookSummaryResponse book = Assert.Single(Assert.IsType<Ok<ListBooksResponse>>(reading).Value.Books);
        Assert.Equal(("in_progress", (double?)0.4), (book.Status, book.Progress));
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(tooMany).StatusCode);
    }

    [Fact]
    public void DownloadFile_SendsTheFile_Or404()
    {
        FakeBookService service = new FakeBookService
        {
            Download = new DownloadData { FullPath = "/b/Dune.epub", FileName = "Dune.epub", ContentType = "application/epub+zip", Sha256 = "abc123" },
        };
        DefaultHttpContext context = new DefaultHttpContext();

        IResult found = BookEndpoints.DownloadFile(1, 2, service, Admin(), context);
        service.Download = null;
        IResult missing = BookEndpoints.DownloadFile(1, 2, service, Admin(), new DefaultHttpContext());

        PhysicalFileHttpResult file = Assert.IsType<PhysicalFileHttpResult>(found);
        Assert.Equal("/b/Dune.epub", file.FileName);
        Assert.Equal("Dune.epub", file.FileDownloadName);
        Assert.Equal("application/epub+zip", file.ContentType);
        Assert.True(file.EnableRangeProcessing);
        Assert.Equal("\"abc123\"", file.EntityTag.Tag.ToString());
        Assert.Equal("private, no-cache", context.Response.Headers.CacheControl.ToString());
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(missing).StatusCode);
    }

    [Fact]
    public void AuthorAndSeries_MapOr404()
    {
        FakeBookService service = new FakeBookService { Author = new PersonSummaryData { Id = 4, Name = "Ann", BookCount = 3 } };
        SeriesSummaryData series = new SeriesSummaryData { Id = 5, Name = "Saga", BookCount = 2 };
        series.Authors.Add(new PersonRefData { Id = 4, Name = "Ann" });
        service.Series = series;

        AuthorResponse author = Assert.IsType<Ok<AuthorResponse>>(AuthorEndpoints.GetAuthor(4, service, Admin())).Value;
        SeriesResponse saga = Assert.IsType<Ok<SeriesResponse>>(SeriesEndpoints.GetSeries(5, service, new FakeComicService(), Admin())).Value;
        service.Author = null;
        service.Series = null;

        Assert.Equal("Ann|3", $"{author.Name}|{author.BookCount}");
        Assert.Equal("Saga|2|Ann", $"{saga.Name}|{saga.BookCount}|{saga.Authors[0].Name}");
        Assert.IsType<ProblemHttpResult>(AuthorEndpoints.GetAuthor(4, service, Admin()));
        Assert.IsType<ProblemHttpResult>(SeriesEndpoints.GetSeries(5, service, new FakeComicService(), Admin()));
    }

    private static CurrentSession Admin()
    {
        return new CurrentSession(SessionFixtures.Admin());
    }
}
