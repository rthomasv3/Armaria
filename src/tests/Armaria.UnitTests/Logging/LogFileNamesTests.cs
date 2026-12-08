using System;
using Armaria.Server.Logging;
using Xunit;

namespace Armaria.UnitTests.Logging;

public sealed class LogFileNamesTests
{
    [Fact]
    public void For_NamesTheFileAfterTheDay()
    {
        Assert.Equal("armaria-2026-11-27.log", LogFileNames.For(new DateOnly(2026, 11, 27)));
    }

    [Fact]
    public void TryParse_ReadsTheDate()
    {
        Assert.True(LogFileNames.TryParse("armaria-2026-02-03.log", out DateOnly date));
        Assert.Equal(new DateOnly(2026, 2, 3), date);
    }

    [Theory]
    [InlineData("../armaria-2026-11-27.log")]
    [InlineData("logs/armaria-2026-11-27.log")]
    [InlineData("armaria-2026-13-01.log")]
    [InlineData("armaria-2026-11-27.log.bak")]
    [InlineData("armaria-old.log")]
    [InlineData("Armaria-2026-11-27.log")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_RejectsAnythingElse(string name)
    {
        Assert.False(LogFileNames.TryParse(name, out _));
    }
}
