using System.Collections.Generic;
using Armaria.Server;
using Armaria.Server.Logging;
using Xunit;

namespace Armaria.UnitTests;

public sealed class ServerConfigTests
{
    [Fact]
    public void Defaults()
    {
        ServerConfig config = From(new Dictionary<string, string> { ["ARMARIA_DATA_DIR"] = "/srv/armaria" });

        Assert.Equal("/srv/armaria/logs", config.LogsDirectory);
        Assert.Equal(LogSeverity.Info, config.LogLevel);
        Assert.Equal(30, config.LogRetentionDays);
        Assert.Empty(config.Warnings);
    }

    [Fact]
    public void InContainer_DataIsUnderSlashData()
    {
        ServerConfig config = From(new Dictionary<string, string> { ["DOTNET_RUNNING_IN_CONTAINER"] = "true" });

        Assert.Equal("/data", config.DataDirectory);
    }

    [Fact]
    public void LogSettings_AreRead()
    {
        ServerConfig config = From(new Dictionary<string, string>
        {
            ["ARMARIA_DATA_DIR"] = "/d",
            ["ARMARIA_LOG_LEVEL"] = "Debug",
            ["ARMARIA_LOG_RETENTION_DAYS"] = " 7 ",
        });

        Assert.Equal(LogSeverity.Debug, config.LogLevel);
        Assert.Equal(7, config.LogRetentionDays);
        Assert.Empty(config.Warnings);
    }

    [Theory]
    [InlineData("verbose", "0")]
    [InlineData("warning", "-3")]
    [InlineData("loud", "a week")]
    public void InvalidLogSettings_FallBackWithAWarningEach(string level, string days)
    {
        ServerConfig config = From(new Dictionary<string, string>
        {
            ["ARMARIA_DATA_DIR"] = "/d",
            ["ARMARIA_LOG_LEVEL"] = level,
            ["ARMARIA_LOG_RETENTION_DAYS"] = days,
        });

        Assert.Equal(LogSeverity.Info, config.LogLevel);
        Assert.Equal(30, config.LogRetentionDays);
        Assert.Equal(2, config.Warnings.Count);
        Assert.Contains("ARMARIA_LOG_LEVEL", config.Warnings[0]);
        Assert.Contains("ARMARIA_LOG_RETENTION_DAYS", config.Warnings[1]);
    }

    [Fact]
    public void ContactEmail_IsReadAndTrimmed()
    {
        ServerConfig config = From(new Dictionary<string, string> { ["ARMARIA_CONTACT_EMAIL"] = "  admin@example.org " });

        Assert.Equal("admin@example.org", config.ContactEmail);
        Assert.Empty(config.Warnings);
    }

    [Fact]
    public void ContactEmail_UnsetIsAnonymous()
    {
        ServerConfig config = From(new Dictionary<string, string>());

        Assert.Null(config.ContactEmail);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("@example.org")]
    [InlineData("admin@")]
    [InlineData("a@b@c")]
    [InlineData("admin @example.org")]
    [InlineData("admin@example.org) (evil")]
    [InlineData("admin@example.org\r\nX-Injected: 1")]
    public void ContactEmail_Unusable_IsIgnoredWithAWarning(string email)
    {
        ServerConfig config = From(new Dictionary<string, string> { ["ARMARIA_CONTACT_EMAIL"] = email });

        Assert.Null(config.ContactEmail);
        string warning = Assert.Single(config.Warnings);
        Assert.Contains("ARMARIA_CONTACT_EMAIL", warning);
        Assert.DoesNotContain(email, warning);
    }

    private static ServerConfig From(Dictionary<string, string> variables)
    {
        return ServerConfig.FromVariables(name => variables.TryGetValue(name, out string value) ? value : null);
    }

    [Theory]
    [InlineData(null, 60, 0)]
    [InlineData("15", 15, 0)]
    [InlineData("0", 0, 0)]
    [InlineData("hourly", 60, 1)]
    [InlineData("-5", 60, 1)]
    public void ScanInterval(string value, int minutes, int warnings)
    {
        ServerConfig config = From(new Dictionary<string, string> { ["ARMARIA_DATA_DIR"] = "/d", ["ARMARIA_SCAN_INTERVAL"] = value });

        Assert.Equal(minutes, config.ScanIntervalMinutes);
        Assert.Equal(warnings, config.Warnings.Count);
    }

    [Theory]
    [InlineData(null, true, 0)]
    [InlineData("", true, 0)]
    [InlineData("on", true, 0)]
    [InlineData("off", false, 0)]
    [InlineData(" OFF ", false, 0)]
    // What an unquoted on / off in a compose file can arrive as.
    [InlineData("False", false, 0)]
    [InlineData("True", true, 0)]
    [InlineData("no", false, 0)]
    [InlineData("0", false, 0)]
    [InlineData("1", true, 0)]
    [InlineData("never", true, 1)]
    public void UpdateCheck(string value, bool on, int warnings)
    {
        ServerConfig config = From(new Dictionary<string, string> { ["ARMARIA_DATA_DIR"] = "/d", ["ARMARIA_UPDATE_CHECK"] = value });

        Assert.Equal(on, config.UpdateCheck);
        Assert.Equal(warnings, config.Warnings.Count);
    }
}
