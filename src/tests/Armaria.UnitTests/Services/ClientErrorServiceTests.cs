using System;
using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// What a web app error report becomes in the log, and what's cut or dropped on the way.
public sealed class ClientErrorServiceTests
{
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly ClientErrorService _service;
    private readonly UserData _user = new UserData { Id = 1, Username = "robert" };
    private readonly DeviceData _device = new DeviceData { Id = 4, UserId = 1, Name = "Safari on iPad" };

    public ClientErrorServiceTests()
    {
        _service = new ClientErrorService(_log, _time);
    }

    [Fact]
    public void AReport_IsOneWarning_WithWhoWhereAndTheStack()
    {
        ClientErrorStatus status = _service.Report(_user, _device, new ClientErrorReport
        {
            Message = "TypeError: undefined is not an object",
            Stack = "close@https://example.test/assets/BookReader-abc.js:1:234\nrun@https://example.test/assets/index-def.js:9:10\n",
            Source = "uncaught error",
            Page = "/books/10/read",
            Version = "1.2.1",
            Screen = "1032x1376",
            Installed = true,
            At = _time.NowMs,
        });

        Assert.Equal(ClientErrorStatus.Logged, status);
        (LogSeverity severity, string message, Exception exception) = Assert.Single(_log.Entries);
        Assert.Equal(LogSeverity.Warn, severity);
        Assert.Null(exception);
        Assert.Equal(
            "Web app error from \"robert\" on \"Safari on iPad\" (1.2.1, /books/10/read, 1032x1376, installed app, uncaught error): TypeError: undefined is not an object\n" +
            "    close@https://example.test/assets/BookReader-abc.js:1:234\n" +
            "    run@https://example.test/assets/index-def.js:9:10",
            message);
    }

    [Fact]
    public void OnlyAMessage_IsEnough()
    {
        _service.Report(_user, _device, new ClientErrorReport { Message = "Error: no" });

        Assert.Equal("Web app error from \"robert\" on \"Safari on iPad\": Error: no", _log.LastMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void NoMessage_IsNotLogged(string message)
    {
        ClientErrorStatus status = _service.Report(_user, _device, new ClientErrorReport { Message = message, Stack = "at a (b.js:1:1)" });

        Assert.Equal(ClientErrorStatus.Empty, status);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void LineBreaksInTheMessageAndDetails_CantStartALogLine()
    {
        _service.Report(_user, _device, new ClientErrorReport
        {
            Message = "Error: one\r\n[2026-11-27 12:00:00.000 +00:00] [error] made up\u2028more",
            Page = "/a\n[info] b",
            Stack = "first\r\n\r\n[2026-11-27 12:00:00.000 +00:00] [error] made up",
        });

        string[] lines = _log.LastMessage.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Equal("Web app error from \"robert\" on \"Safari on iPad\" (/a [info] b): Error: one [2026-11-27 12:00:00.000 +00:00] [error] made up more", lines[0]);
        Assert.Equal("    first", lines[1]);
        Assert.Equal("    [2026-11-27 12:00:00.000 +00:00] [error] made up", lines[2]);
    }

    [Fact]
    public void LongText_IsCut()
    {
        _service.Report(_user, _device, new ClientErrorReport
        {
            Message = new string('m', 2000),
            Page = new string('p', 2000),
            Stack = string.Join("\n", Enumerable.Range(0, 100).Select(i => $"{i} " + new string('s', 1000))),
        });

        string[] lines = _log.LastMessage.Split('\n');
        Assert.Equal(1 + ClientErrorService.MaxStackLines, lines.Length);
        Assert.EndsWith(": " + new string('m', ClientErrorService.MaxMessageLength), lines[0]);
        Assert.Contains("(" + new string('p', ClientErrorService.MaxDetailLength) + ")", lines[0]);
        Assert.All(lines.Skip(1), line => Assert.Equal(4 + ClientErrorService.MaxStackLineLength, line.Length));
        Assert.StartsWith("    29 ", lines[^1]);
    }

    [Fact]
    public void AReportThatWaitedOnTheDevice_SaysWhenItHappened()
    {
        _time.LocalZone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(-6), "test", "test");
        long at = _time.NowMs - 2 * 60 * 60 * 1000;

        _service.Report(_user, _device, new ClientErrorReport { Message = "Error: held", Page = "/downloads", At = at });

        Assert.Equal("Web app error from \"robert\" on \"Safari on iPad\" (/downloads, at 2026-11-27 04:00:00 -06:00): Error: held", _log.LastMessage);
    }

    [Theory]
    // Just now, a clock ahead of the server's, and far too old to believe.
    [InlineData(-30_000L)]
    [InlineData(3_600_000L)]
    [InlineData(-40L * 24 * 60 * 60 * 1000)]
    public void OtherTimes_AreLeftOut(long offset)
    {
        _service.Report(_user, _device, new ClientErrorReport { Message = "Error: now", At = _time.NowMs + offset });

        Assert.Equal("Web app error from \"robert\" on \"Safari on iPad\": Error: now", _log.LastMessage);
    }

    [Fact]
    public void MoreThanTheLimitInAMinute_AreDropped_AndSaidOnce()
    {
        for (int i = 0; i < ClientErrorService.ReportsPerMinute; i++)
        {
            Assert.Equal(ClientErrorStatus.Logged, _service.Report(_user, _device, new ClientErrorReport { Message = $"Error: {i}" }));
        }

        Assert.Equal(ClientErrorStatus.TooMany, _service.Report(_user, _device, new ClientErrorReport { Message = "Error: over" }));
        Assert.Equal(ClientErrorStatus.TooMany, _service.Report(_user, _device, new ClientErrorReport { Message = "Error: over again" }));

        Assert.Equal(ClientErrorService.ReportsPerMinute + 1, _log.Entries.Count);
        Assert.Equal("More web app errors from \"robert\" within a minute are dropped", _log.LastMessage);
        Assert.DoesNotContain(_log.Entries, entry => entry.Message.Contains("Error: over"));
    }

    [Fact]
    public void TheLimit_IsPerUser_AndEndsWithTheMinute()
    {
        for (int i = 0; i <= ClientErrorService.ReportsPerMinute; i++)
        {
            _service.Report(_user, _device, new ClientErrorReport { Message = $"Error: {i}" });
        }
        UserData other = new UserData { Id = 2, Username = "mina" };

        Assert.Equal(ClientErrorStatus.Logged, _service.Report(other, _device, new ClientErrorReport { Message = "Error: hers" }));
        Assert.Equal(ClientErrorStatus.TooMany, _service.Report(_user, _device, new ClientErrorReport { Message = "Error: still over" }));
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(ClientErrorStatus.Logged, _service.Report(_user, _device, new ClientErrorReport { Message = "Error: next minute" }));
    }
}
