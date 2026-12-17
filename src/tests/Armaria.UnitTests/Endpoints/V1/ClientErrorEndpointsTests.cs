using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Services;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class ClientErrorEndpointsTests
{
    private readonly FakeLogService _log = new FakeLogService();
    private readonly ClientErrorService _service;
    private readonly CurrentSession _current = new CurrentSession(SessionFixtures.Admin());

    public ClientErrorEndpointsTests()
    {
        _service = new ClientErrorService(_log, new FakeTimeProvider());
    }

    [Fact]
    public async Task AReport_IsLogged_204()
    {
        IResult result = await Post("{\"message\":\"TypeError: no\",\"stack\":\"a@b.js:1:2\",\"source\":\"uncaught error\",\"page\":\"/downloads\",\"version\":\"1.2.1\",\"screen\":\"390x844\",\"installed\":true,\"at\":1}");

        Assert.IsType<NoContent>(result);
        Assert.Equal(
            "Web app error from \"robert\" on \"Firefox on Linux\" (1.2.1, /downloads, 390x844, installed app, uncaught error): TypeError: no\n    a@b.js:1:2",
            _log.LastMessage);
    }

    [Fact]
    public async Task FieldsOfTheWrongType_AreLeftOut()
    {
        IResult result = await Post("{\"message\":\"Error: x\",\"stack\":5,\"page\":[\"/a\"],\"installed\":\"yes\",\"at\":\"now\",\"version\":null}");

        Assert.IsType<NoContent>(result);
        Assert.Equal("Web app error from \"robert\" on \"Firefox on Linux\": Error: x", _log.LastMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[\"message\"]")]
    [InlineData("\"message\"")]
    [InlineData("{}")]
    [InlineData("{\"message\":7}")]
    [InlineData("{\"message\":\"  \"}")]
    public async Task NotAReport_Is400_AndNothingIsLogged(string body)
    {
        IResult result = await Post(body);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
        Assert.Empty(_log.Entries);
    }

    // The parser accepts these and reading the string is what throws: half of an emoji's
    // pair, the other half alone, and a byte that isn't UTF-8.
    [Theory]
    [InlineData("{\"message\":\"Error: half \\ud83d\"}")]
    [InlineData("{\"message\":\"Error: other half \\ude00\"}")]
    [InlineData("{\"message\":\"Error: fine\",\"stack\":\"a \\ud83d\"}")]
    [InlineData("{\"message\":\"Error: fine\",\"page\":\"/\\ud83d\"}")]
    public async Task TextThatIsntWhole_Is400_NotAnError(string body)
    {
        IResult result = await Post(body);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task BytesThatArentUtf8_Are400()
    {
        byte[] start = Encoding.UTF8.GetBytes("{\"message\":\"Error: bytes ");
        byte[] end = Encoding.UTF8.GetBytes("\"}");
        byte[] body = [.. start, 0xFF, 0xFE, .. end];

        IResult result = await Post(body);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task AWholeEmoji_IsKept()
    {
        Assert.IsType<NoContent>(await Post("{\"message\":\"Error: whole \\ud83d\\ude00\"}"));

        Assert.EndsWith(": Error: whole " + char.ConvertFromUtf32(0x1F600), _log.LastMessage);
    }

    // A form on another site can post text/plain (or a form's own types) with the cookie;
    // it can't post JSON.
    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data; boundary=x")]
    [InlineData(null)]
    public async Task ABodyNotSentAsJson_Is415_AndNothingIsLogged(string contentType)
    {
        IResult result = await Post(Encoding.UTF8.GetBytes("{\"message\":\"Error: from a form\"}"), contentType: contentType);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status415UnsupportedMediaType, problem.StatusCode);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task JsonWithACharset_IsRead()
    {
        Assert.IsType<NoContent>(await Post(Encoding.UTF8.GetBytes("{\"message\":\"Error: x\"}"), contentType: "application/json; charset=utf-8"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TooLong_Is413_WhetherOrNotTheLengthIsSaid(bool withLength)
    {
        string body = "{\"message\":\"" + new string('m', ClientErrorEndpoints.MaxBodyBytes) + "\"}";

        IResult result = await Post(body, withLength);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, problem.StatusCode);
        Assert.Equal("report-too-large", problem.ProblemDetails.Extensions["code"]);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task ExactlyTheLimit_IsRead()
    {
        string start = "{\"message\":\"Error: x\",\"stack\":\"";
        string body = start + new string('s', ClientErrorEndpoints.MaxBodyBytes - start.Length - 2) + "\"}";

        Assert.IsType<NoContent>(await Post(body));
    }

    [Fact]
    public async Task OverTheMinutesLimit_Is429()
    {
        for (int i = 0; i < ClientErrorService.ReportsPerMinute; i++)
        {
            Assert.IsType<NoContent>(await Post("{\"message\":\"Error: x\"}"));
        }

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(await Post("{\"message\":\"Error: x\"}"));

        Assert.Equal(StatusCodes.Status429TooManyRequests, problem.StatusCode);
    }

    private Task<IResult> Post(string body, bool withLength = true)
    {
        return Post(Encoding.UTF8.GetBytes(body), withLength);
    }

    private Task<IResult> Post(byte[] bytes, bool withLength = true, string contentType = "application/json")
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.ContentType = contentType;
        context.Request.Body = new MemoryStream(bytes);
        if (withLength)
        {
            context.Request.ContentLength = bytes.Length;
        }
        return ClientErrorEndpoints.Report(context, _service, _current);
    }
}
