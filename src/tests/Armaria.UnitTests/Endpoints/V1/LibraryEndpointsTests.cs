using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

// Handlers are named static methods, so they're called directly - no web host.
public sealed class LibraryEndpointsTests
{
    [Fact]
    public void ListLibraries_MapsDataToResponse()
    {
        FakeLibraryService service = new FakeLibraryService();
        service.Libraries.Add(new LibraryData { Id = 3, Name = "Manga", RootPath = "/library/manga", Type = LibraryType.Comics });
        service.Libraries.Add(new LibraryData { Id = 7, Name = "Novels", RootPath = "/library/novels", Type = LibraryType.Books });

        FakeBookService books = new FakeBookService();
        LibraryStatsData stats = new LibraryStatsData { LibraryId = 3, BookCount = 12 };
        stats.CoverPublicIds.Add(new string('a', 32));
        books.Stats.Add(stats);

        IResult result = LibraryEndpoints.ListLibraries(service, books, new CurrentSession(SessionFixtures.Admin()));

        Ok<ListLibrariesResponse> ok = Assert.IsType<Ok<ListLibrariesResponse>>(result);
        Assert.Equal(2, ok.Value.Libraries.Count);
        Assert.Equal(12, ok.Value.Libraries[0].BookCount);
        Assert.Equal(new[] { $"/covers/{new string('a', 32)}-300.jpg" }, ok.Value.Libraries[0].CoverUrls);
        Assert.Equal(0, ok.Value.Libraries[1].BookCount);
        Assert.Empty(ok.Value.Libraries[1].CoverUrls);
        Assert.Equal(3, ok.Value.Libraries[0].Id);
        Assert.Equal("Manga", ok.Value.Libraries[0].Name);
        Assert.Equal("comics", ok.Value.Libraries[0].Type);
        Assert.Equal("books", ok.Value.Libraries[1].Type);
    }

    [Fact]
    public void ListLibraries_NoLibraries_ReturnsEmptyList()
    {
        IResult result = LibraryEndpoints.ListLibraries(new FakeLibraryService(), new FakeBookService(), new CurrentSession(SessionFixtures.Admin()));

        Ok<ListLibrariesResponse> ok = Assert.IsType<Ok<ListLibrariesResponse>>(result);
        Assert.NotNull(ok.Value.Libraries);
        Assert.Empty(ok.Value.Libraries);
    }

    [Fact]
    public void GetLibrary_IncludesRootPath()
    {
        FakeLibraryService service = new FakeLibraryService();
        service.Libraries.Add(new LibraryData { Id = 3, Name = "Manga", RootPath = "/library/manga", Type = LibraryType.Comics, CreatedAt = 5 });

        IResult result = LibraryEndpoints.GetLibrary(3, service);

        LibraryDetailsResponse library = Assert.IsType<Ok<LibraryDetailsResponse>>(result).Value;
        Assert.Equal("/library/manga", library.RootPath);
        Assert.Equal("comics", library.Type);
        Assert.Equal(5, library.CreatedAt);
    }

    [Fact]
    public void GetFacets_MapsGenresAndTags_Or404()
    {
        FakeBookService books = new FakeBookService();
        books.Facets.Genres.Add(new FacetData { Name = "Fantasy", Count = 3 });
        books.Facets.Tags.Add(new FacetData { Name = "epic", Count = 1 });
        CurrentSession current = new CurrentSession(SessionFixtures.Admin());

        LibraryFacetsResponse facets = Assert.IsType<Ok<LibraryFacetsResponse>>(LibraryEndpoints.GetFacets(1, books, current)).Value;
        books.Facets = null;

        Assert.Equal("Fantasy|3|epic|1", $"{facets.Genres[0].Name}|{facets.Genres[0].Count}|{facets.Tags[0].Name}|{facets.Tags[0].Count}");
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(LibraryEndpoints.GetFacets(1, books, current)).StatusCode);
    }

    [Fact]
    public void GetLibrary_Unknown_Is404()
    {
        IResult result = LibraryEndpoints.GetLibrary(3, new FakeLibraryService());

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    [Fact]
    public void CreateLibrary_Success_Is201WithLocation()
    {
        FakeLibraryService service = new FakeLibraryService
        {
            NextResult = new LibraryResult
            {
                Status = LibraryStatus.Success,
                Library = new LibraryData { Id = 8, Name = "Books", RootPath = "/library/Books", Type = LibraryType.Books },
            },
        };

        IResult result = LibraryEndpoints.CreateLibrary(new CreateLibraryRequest { Name = "Books", RootPath = "/library/Books", Type = "books" }, service);

        Created<LibraryDetailsResponse> created = Assert.IsType<Created<LibraryDetailsResponse>>(result);
        Assert.Equal("/api/libraries/v1/8", created.Location);
        Assert.Equal("/library/Books", created.Value.RootPath);
        Assert.Equal(LibraryType.Books, service.LastCreatedType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Books")]
    [InlineData("manga")]
    public void CreateLibrary_UnknownType_Is400(string type)
    {
        FakeLibraryService service = new FakeLibraryService();

        IResult result = LibraryEndpoints.CreateLibrary(new CreateLibraryRequest { Name = "x", RootPath = "/x", Type = type }, service);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal("invalid-library-type", problem.ProblemDetails.Extensions["code"]);
        Assert.Null(service.LastCreatedType);
    }

    [Theory]
    [InlineData(LibraryStatus.InvalidName, 400, "invalid-library-name")]
    [InlineData(LibraryStatus.NameTaken, 409, "library-name-taken")]
    [InlineData(LibraryStatus.InvalidRootPath, 400, "invalid-root-path")]
    [InlineData(LibraryStatus.RootNotFound, 400, "root-not-found")]
    [InlineData(LibraryStatus.RootOverlaps, 409, "root-overlaps")]
    [InlineData(LibraryStatus.NotFound, 404, "not-found")]
    public void UpdateLibrary_Failures_MapToProblems(LibraryStatus status, int statusCode, string code)
    {
        FakeLibraryService service = new FakeLibraryService { NextResult = new LibraryResult { Status = status } };

        IResult result = LibraryEndpoints.UpdateLibrary(1, new UpdateLibraryRequest(), service);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(statusCode, problem.StatusCode);
        Assert.Equal(code, problem.ProblemDetails.Extensions["code"]);
    }

    [Fact]
    public void DeleteLibrary_Is204_Then404()
    {
        FakeLibraryService service = new FakeLibraryService();
        service.Libraries.Add(new LibraryData { Id = 3, Name = "Manga", RootPath = "/m", Type = LibraryType.Comics });

        Assert.IsType<NoContent>(LibraryEndpoints.DeleteLibrary(3, service));
        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(LibraryEndpoints.DeleteLibrary(3, service)).StatusCode);
    }

    [Fact]
    public void StartScan_QueuesAndAnswers202WithTheStatus()
    {
        FakeLibraryService libraries = new FakeLibraryService();
        libraries.Libraries.Add(new LibraryData { Id = 3, Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        FakeScanQueue scans = new FakeScanQueue { Status = new LibraryScanStatus { State = ScanState.Queued } };

        IResult result = LibraryEndpoints.StartScan(3, libraries, scans);

        Accepted<ScanStatusResponse> accepted = Assert.IsType<Accepted<ScanStatusResponse>>(result);
        Assert.Equal("/api/libraries/v1/3/scan", accepted.Location);
        Assert.Equal("queued", accepted.Value.State);
        Assert.Null(accepted.Value.LastScan);
        Assert.Equal(new[] { (3L, "Scan button") }, scans.Requests);
        Assert.Empty(scans.Forced);
    }

    [Fact]
    public void StartScan_Forced_QueuesAForcedScan()
    {
        FakeLibraryService libraries = new FakeLibraryService();
        libraries.Libraries.Add(new LibraryData { Id = 3, Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        FakeScanQueue scans = new FakeScanQueue { Status = new LibraryScanStatus { State = ScanState.Queued } };

        IResult result = LibraryEndpoints.StartScan(3, libraries, scans, force: true);

        Assert.IsType<Accepted<ScanStatusResponse>>(result);
        Assert.Equal(new[] { (3L, "Force scan") }, scans.Requests);
        Assert.Equal(new[] { 3L }, scans.Forced);
    }

    [Fact]
    public void Scan_UnknownLibrary_Is404()
    {
        FakeScanQueue scans = new FakeScanQueue();

        Assert.IsType<ProblemHttpResult>(LibraryEndpoints.StartScan(9, new FakeLibraryService(), scans));
        Assert.IsType<ProblemHttpResult>(LibraryEndpoints.GetScan(9, new FakeLibraryService(), scans));
        Assert.Empty(scans.Requests);
    }

    [Fact]
    public void GetScan_ReportsTheLastScan()
    {
        FakeLibraryService libraries = new FakeLibraryService();
        libraries.Libraries.Add(new LibraryData { Id = 3, Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        FakeScanQueue scans = new FakeScanQueue
        {
            Status = new LibraryScanStatus
            {
                State = ScanState.Idle,
                LastScan = new LastScan
                {
                    StartedAt = 10,
                    FinishedAt = 20,
                    Summary = new ScanSummary { Status = WalkStatus.RootMissing },
                },
            },
        };

        Ok<ScanStatusResponse> ok = Assert.IsType<Ok<ScanStatusResponse>>(LibraryEndpoints.GetScan(3, libraries, scans));

        Assert.Equal("idle", ok.Value.State);
        Assert.Equal("root-missing", ok.Value.LastScan.Result);
        Assert.Equal(20, ok.Value.LastScan.FinishedAt);
    }
}
