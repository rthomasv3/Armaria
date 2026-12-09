using System;
using Armaria.Server.Logging;
using Xunit;

namespace Armaria.UnitTests.Logging;

public sealed class LogLineTests
{
    private static readonly DateTimeOffset Time = new DateTimeOffset(2026, 11, 27, 15, 15, 3, 123, TimeSpan.FromHours(-6));

    [Fact]
    public void Format_LocalTimeWithOffsetLevelAndMessage()
    {
        Assert.Equal("[2026-11-27 15:15:03.123 -06:00] [info] Scan started\n", LogLine.Format(Time, LogSeverity.Info, "Scan started", null));
    }

    [Theory]
    [InlineData(LogSeverity.Debug, "debug")]
    [InlineData(LogSeverity.Info, "info")]
    [InlineData(LogSeverity.Warn, "warn")]
    [InlineData(LogSeverity.Error, "error")]
    [InlineData(LogSeverity.Setup, "setup")]
    public void Format_LevelNames(LogSeverity severity, string name)
    {
        Assert.Contains($"] [{name}] ", LogLine.Format(Time, severity, "m", null));
    }

    [Fact]
    public void Format_ExceptionGoesOnTheFollowingLines()
    {
        string line = LogLine.Format(Time, LogSeverity.Error, "Import failed", new InvalidOperationException("broken zip"));

        Assert.StartsWith("[2026-11-27 15:15:03.123 -06:00] [error] Import failed\nSystem.InvalidOperationException: broken zip", line);
        Assert.EndsWith("\n", line);
    }

    [Theory]
    [InlineData("debug", LogSeverity.Debug)]
    [InlineData(" WARN ", LogSeverity.Warn)]
    [InlineData("Info", LogSeverity.Info)]
    [InlineData("error", LogSeverity.Error)]
    public void Parse_KnownNames(string name, LogSeverity expected)
    {
        Assert.Equal(expected, LogLine.Parse(name));
    }

    [Theory]
    [InlineData("verbose")]
    [InlineData("warning")]
    [InlineData("setup")]
    [InlineData("")]
    [InlineData(null)]
    public void Parse_UnknownNames_AreNull(string name)
    {
        Assert.Null(LogLine.Parse(name));
    }
}
