using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.Endpoints;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints;

public sealed class CoverEndpointsTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(Id + ".jpg", CoverSize.Full)]
    [InlineData(Id + "-600.jpg", CoverSize.Medium)]
    [InlineData(Id + "-300.jpg", CoverSize.Small)]
    public void TryParse_Sizes(string file, CoverSize expected)
    {
        Assert.True(CoverEndpoints.TryParse(file, out string publicId, out CoverSize size));
        Assert.Equal(Id, publicId);
        Assert.Equal(expected, size);
    }

    [Theory]
    [InlineData(Id + ".png")]
    [InlineData(Id)]
    [InlineData(null)]
    public void TryParse_NotACoverFile(string file)
    {
        Assert.False(CoverEndpoints.TryParse(file, out _, out _));
    }

    [Fact]
    public void GetCover_Found_IsImmutableJpeg()
    {
        FakeCoverService covers = new FakeCoverService();
        covers.Files[$"{Id}:{CoverSize.Small}"] = "/data/covers/x-300.jpg";
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = CoverEndpoints.GetCover(Id + "-300.jpg", covers, context);

        PhysicalFileHttpResult file = Assert.IsType<PhysicalFileHttpResult>(result);
        Assert.Equal("/data/covers/x-300.jpg", file.FileName);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.Equal("public, max-age=31536000, immutable", context.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void GetCover_Unknown_Is404WithoutCaching()
    {
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = CoverEndpoints.GetCover(Id + ".jpg", new FakeCoverService(), context);

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(result).StatusCode);
        Assert.Equal(0, context.Response.Headers.CacheControl.Count);
    }

    [Fact]
    public void Url_MatchesTheRoute()
    {
        Assert.Equal($"/covers/{Id}-300.jpg", CoverEndpoints.Url(Id, CoverSize.Small));
        Assert.Equal($"/covers/{Id}.jpg", CoverEndpoints.Url(Id, CoverSize.Full));
    }
}
