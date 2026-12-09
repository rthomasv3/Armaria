using System;
using System.IO;
using Armaria.Server;
using Armaria.Server.Logging;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Logging;

public sealed class LogServiceTests
{
    private const string Today = "/data/logs/armaria-2026-11-27.log";

    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly StringWriter _console = new StringWriter();
    private readonly FakeTimeProvider _time = new FakeTimeProvider
    {
        // 15:15:03.123 local time, UTC-6.
        Now = new DateTimeOffset(2026, 11, 27, 21, 15, 3, 123, TimeSpan.Zero),
        LocalZone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(-6), "Test", "Test"),
    };

    [Fact]
    public void Write_GoesToTheConsoleAndTheDaysFile()
    {
        using LogService log = Create();

        log.Info("Scan started");
        log.Flush();

        string expected = "[2026-11-27 15:15:03.123 -06:00] [info] Scan started\n";
        Assert.Equal(expected, _console.ToString());
        Assert.Equal(expected, _files.ReadText(Today));
    }

    [Fact]
    public void BelowTheMinimumLevel_IsDropped()
    {
        using LogService log = Create(minimum: LogSeverity.Warn);

        log.Debug("detail");
        log.Info("routine");
        log.Warn("careful");
        log.Flush();

        Assert.False(log.IsEnabled(LogSeverity.Info));
        Assert.True(log.IsEnabled(LogSeverity.Error));
        Assert.DoesNotContain("detail", _console.ToString());
        Assert.DoesNotContain("routine", _console.ToString());
        Assert.Contains("[warn] careful", _files.ReadText(Today));
    }

    // The first-run setup message is how the admin gets in: no minimum level hides it.
    [Fact]
    public void SetupLines_AreWrittenAtEveryLevel()
    {
        using LogService log = Create(minimum: LogSeverity.Error);

        log.Warn("careful");
        log.Write(LogSeverity.Setup, "Open Armaria in a browser");
        log.Flush();

        Assert.True(log.IsEnabled(LogSeverity.Setup));
        Assert.Equal("[2026-11-27 15:15:03.123 -06:00] [setup] Open Armaria in a browser\n", _console.ToString());
        Assert.Equal(_console.ToString(), _files.ReadText(Today));
    }

    [Fact]
    public void Exception_IsWrittenAfterItsMessage()
    {
        using LogService log = Create();

        log.Error("Import failed", new InvalidDataException("bad zip"));
        log.Flush();

        Assert.Contains("[error] Import failed\nSystem.IO.InvalidDataException: bad zip", _files.ReadText(Today));
    }

    [Fact]
    public void FilesFollowTheLocalDay()
    {
        using LogService log = Create();
        // 23:30 local on the 27th is already the 28th in UTC.
        _time.Now = new DateTimeOffset(2026, 11, 28, 5, 30, 0, TimeSpan.Zero);
        log.Info("late");
        _time.Advance(TimeSpan.FromHours(1));
        log.Info("after midnight");
        log.Flush();

        Assert.Contains("late", _files.ReadText(Today));
        Assert.DoesNotContain("after midnight", _files.ReadText(Today));
        Assert.Contains("[2026-11-28 00:30:00.000 -06:00] [info] after midnight", _files.ReadText("/data/logs/armaria-2026-11-28.log"));
    }

    [Fact]
    public void StartingADaysFile_DeletesLogFilesOlderThanTheRetention()
    {
        _files.WriteAllBytes("/data/logs/armaria-2026-10-27.log", new byte[1]);
        _files.WriteAllBytes("/data/logs/armaria-2026-10-28.log", new byte[1]);
        _files.WriteAllBytes("/data/logs/notes.txt", new byte[1]);
        _files.WriteAllBytes("/data/logs/armaria-old.log", new byte[1]);
        using LogService log = Create(retentionDays: 30);

        log.Info("hello");
        log.Flush();

        Assert.False(_files.FileExists("/data/logs/armaria-2026-10-27.log"));
        Assert.True(_files.FileExists("/data/logs/armaria-2026-10-28.log"));
        Assert.True(_files.FileExists("/data/logs/notes.txt"));
        Assert.True(_files.FileExists("/data/logs/armaria-old.log"));
    }

    [Fact]
    public void FileCantBeOpened_StillLogsToTheConsole()
    {
        _files.FailAppend = true;
        using LogService log = Create();

        log.Info("hello");
        log.Flush();
        log.Info("still here");
        log.Flush();

        Assert.Contains("[info] hello", _console.ToString());
        Assert.Contains("[error] Can't write the log file in /data/logs", _console.ToString());
        Assert.Contains("[info] still here", _console.ToString());
        Assert.False(_files.FileExists(Today));
    }

    [Fact]
    public void OldFilesCantBeListed_WarnsAndKeepsLogging()
    {
        _files.FailList = true;
        using LogService log = Create();

        log.Info("hello");
        log.Flush();
        log.Flush();

        Assert.Contains("[warn] Couldn't delete old log files", _files.ReadText(Today));
        Assert.Contains("[info] hello", _files.ReadText(Today));
    }

    [Fact]
    public void Dispose_WritesWhatsStillQueued()
    {
        LogService log = Create();

        log.Info("last words");
        log.Dispose();

        Assert.Contains("last words", _files.ReadText(Today));
        log.Info("after dispose");
    }

    private LogService Create(LogSeverity minimum = LogSeverity.Debug, int retentionDays = 30)
    {
        ServerConfig config = new ServerConfig { DataDirectory = "/data", LogLevel = minimum, LogRetentionDays = retentionDays };
        return new LogService(config, _files, _time, _console);
    }
}
