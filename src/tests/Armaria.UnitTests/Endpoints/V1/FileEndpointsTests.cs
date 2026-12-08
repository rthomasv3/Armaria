using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class FileEndpointsTests
{
    [Fact]
    public void ListFiles_MapsTheStates_ForTheSignedInUser()
    {
        FakeBookService service = new FakeBookService();
        service.FileStates.Add(new FileStateData { FileId = 4, BookId = 2, EditionId = 3, Sha256 = "abc", Missing = true });

        IResult result = FileEndpoints.ListFiles(service, Admin(), "4, 7");

        FileStateResponse file = Assert.Single(Assert.IsType<Ok<ListFilesResponse>>(result).Value.Files);
        Assert.Equal(4, file.Id);
        Assert.Equal(2, file.BookId);
        Assert.Equal(3, file.EditionId);
        Assert.Equal("abc", file.Sha256);
        Assert.True(file.Missing);
        Assert.Equal(SessionFixtures.Admin().User.Id, service.LastUserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1,x")]
    [InlineData("-1")]
    public void ListFiles_BadIds_AreInvalidQuery(string ids)
    {
        IResult result = FileEndpoints.ListFiles(new FakeBookService(), Admin(), ids);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    [Fact]
    public void ListFiles_TooManyIds_AreInvalidQuery()
    {
        string ids = string.Join(",", System.Linq.Enumerable.Range(1, FileEndpoints.MaxIds + 1));

        IResult result = FileEndpoints.ListFiles(new FakeBookService(), Admin(), ids);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    private static CurrentSession Admin()
    {
        return new CurrentSession(SessionFixtures.Admin());
    }
}
