using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class LogEndpointsTests
{
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();

    [Fact]
    public void ListLogFiles_OnlyLogFilesNewestFirst()
    {
        _files.WriteAllBytes("/data/logs/armaria-2026-11-26.log", new byte[10]);
        _files.WriteAllBytes("/data/logs/armaria-2026-11-27.log", new byte[20]);
        _files.WriteAllBytes("/data/logs/other.txt", new byte[1]);
        _files.WriteAllBytes("/data/armaria-2026-11-25.log", new byte[1]);

        IResult result = LogEndpoints.ListLogFiles(Service());

        Ok<ListLogFilesResponse> ok = Assert.IsType<Ok<ListLogFilesResponse>>(result);
        Assert.Equal(2, ok.Value.Files.Count);
        Assert.Equal("armaria-2026-11-27.log", ok.Value.Files[0].Name);
        Assert.Equal(20, ok.Value.Files[0].SizeBytes);
        Assert.Equal("armaria-2026-11-26.log", ok.Value.Files[1].Name);
    }

    [Fact]
    public void GetLogFile_ServesPlainTextUncached_AfterFlushingTheLog()
    {
        _files.WriteAllBytes("/data/logs/armaria-2026-11-27.log", new byte[20]);
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = LogEndpoints.GetLogFile("armaria-2026-11-27.log", Service(), context);

        PhysicalFileHttpResult file = Assert.IsType<PhysicalFileHttpResult>(result);
        Assert.Equal("/data/logs/armaria-2026-11-27.log", file.FileName);
        Assert.Equal("text/plain; charset=utf-8", file.ContentType);
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.Equal(1, _log.FlushCount);
    }

    [Theory]
    [InlineData("armaria-2026-11-20.log")]
    [InlineData("../armaria.db")]
    [InlineData("other.txt")]
    public void GetLogFile_MissingOrNotALogFile_Is404(string name)
    {
        _files.WriteAllBytes("/data/logs/other.txt", new byte[1]);
        _files.WriteAllBytes("/data/armaria.db", new byte[1]);

        IResult result = LogEndpoints.GetLogFile(name, Service(), new DefaultHttpContext());

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    private LogFileService Service()
    {
        return new LogFileService(new ServerConfig { DataDirectory = "/data" }, _files, _log);
    }
}
