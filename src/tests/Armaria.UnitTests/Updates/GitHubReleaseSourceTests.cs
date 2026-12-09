using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Updates;
using Armaria.Server.Updates.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Updates;

public sealed class GitHubReleaseSourceTests
{
    private readonly FakeHttpHandler _http = new FakeHttpHandler();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LatestRelease_IsRead_AndItsPageIsBuiltFromTheVersion()
    {
        // The parts of GitHub's answer that matter, and a page address that must not be used.
        _http.Json(GitHubReleaseSource.LatestUrl, """
            { "tag_name": "v1.2.0", "name": "Armaria 1.2.0", "draft": false, "prerelease": false,
              "html_url": "https://example.com/somewhere-else" }
            """);

        ReleaseLookup lookup = await Create().GetLatest(Cancel);

        Assert.Equal(ReleaseLookupStatus.Found, lookup.Status);
        Assert.Equal("1.2.0", lookup.Version.ToString());
        Assert.Equal("https://github.com/rthomasv3/Armaria/releases/tag/v1.2.0", lookup.Url);
        Assert.Equal(new[] { "https://api.github.com/repos/rthomasv3/Armaria/releases/latest" }, _http.Urls);
        // Only the client's name: no version, nothing about this server.
        Assert.Equal(new[] { "Armaria" }, _http.UserAgents);
    }

    [Fact]
    public async Task NoRelease_Is404_AndNotAFailure()
    {
        ReleaseLookup lookup = await Create().GetLatest(Cancel);

        Assert.Equal(ReleaseLookupStatus.None, lookup.Status);
        Assert.Null(lookup.Version);
    }

    [Fact]
    public async Task APreRelease_NeverCounts()
    {
        _http.Json(GitHubReleaseSource.LatestUrl, """{ "tag_name": "v1.3.0-rc.1" }""");

        ReleaseLookup lookup = await Create().GetLatest(Cancel);

        Assert.Equal(ReleaseLookupStatus.None, lookup.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "GitHub answered HTTP 403")]
    [InlineData(HttpStatusCode.TooManyRequests, "GitHub answered HTTP 429")]
    [InlineData(HttpStatusCode.InternalServerError, "GitHub answered HTTP 500")]
    public async Task AnyOtherStatus_IsAFailure(HttpStatusCode status, string problem)
    {
        _http.Respond(GitHubReleaseSource.LatestUrl, status);

        ReleaseLookup lookup = await Create().GetLatest(Cancel);

        Assert.Equal(ReleaseLookupStatus.Failed, lookup.Status);
        Assert.Equal(problem, lookup.Problem);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "name": "no tag" }""")]
    [InlineData("""{ "tag_name": 12 }""")]
    [InlineData("""{ "tag_name": "nightly" }""")]
    public async Task AnAnswerThatCantBeRead_IsAFailure(string body)
    {
        _http.Json(GitHubReleaseSource.LatestUrl, body);

        ReleaseLookup lookup = await Create().GetLatest(Cancel);

        Assert.Equal(ReleaseLookupStatus.Failed, lookup.Status);
        Assert.NotNull(lookup.Problem);
    }

    [Fact]
    public async Task NoConnection_OrATimeout_IsAFailure()
    {
        _http.Throw(GitHubReleaseSource.LatestUrl, new HttpRequestException("Network is unreachable"));
        ReleaseLookup unreachable = await Create().GetLatest(Cancel);
        Assert.Equal(ReleaseLookupStatus.Failed, unreachable.Status);
        Assert.Equal("Network is unreachable", unreachable.Problem);

        _http.Throw(GitHubReleaseSource.LatestUrl, new TaskCanceledException("The request timed out"));
        ReleaseLookup timedOut = await Create().GetLatest(Cancel);
        Assert.Equal(ReleaseLookupStatus.Failed, timedOut.Status);
    }

    private GitHubReleaseSource Create()
    {
        return new GitHubReleaseSource(new HttpClient(_http, disposeHandler: false));
    }
}
