using System;
using Microsoft.Extensions.Logging;
using Armaria.Server.Logging;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Logging;

public sealed class FrameworkLoggerProviderTests
{
    [Fact]
    public void AtInfo_FrameworkInfoIsDropped_WarningsComeThroughWithTheirCategory()
    {
        FakeLogService log = new FakeLogService { Minimum = LogSeverity.Info };
        ILogger logger = new FrameworkLoggerProvider(log).CreateLogger("Microsoft.AspNetCore.Routing");

        logger.LogInformation("Request matched endpoint");
        logger.LogWarning("Something odd");

        Assert.False(logger.IsEnabled(LogLevel.Information));
        (LogSeverity severity, string message, Exception _) = Assert.Single(log.Entries);
        Assert.Equal(LogSeverity.Warn, severity);
        Assert.Equal("Microsoft.AspNetCore.Routing: Something odd", message);
    }

    [Fact]
    public void AtInfo_HostLifetimeMessagesComeThrough()
    {
        FakeLogService log = new FakeLogService { Minimum = LogSeverity.Info };
        ILogger logger = new FrameworkLoggerProvider(log).CreateLogger("Microsoft.Hosting.Lifetime");

        logger.LogInformation("Now listening on: http://[::]:8080");

        Assert.Equal("Microsoft.Hosting.Lifetime: Now listening on: http://[::]:8080", log.LastMessage);
    }

    [Fact]
    public void AtDebug_EverythingButTraceComesThrough()
    {
        FakeLogService log = new FakeLogService { Minimum = LogSeverity.Debug };
        ILogger logger = new FrameworkLoggerProvider(log).CreateLogger("Microsoft.AspNetCore.Routing");

        Assert.True(logger.IsEnabled(LogLevel.Debug));
        Assert.True(logger.IsEnabled(LogLevel.Information));
        Assert.False(logger.IsEnabled(LogLevel.Trace));
    }

    [Fact]
    public void AtError_WarningsAreDropped()
    {
        FakeLogService log = new FakeLogService { Minimum = LogSeverity.Error };
        ILogger logger = new FrameworkLoggerProvider(log).CreateLogger("Microsoft.AspNetCore.Server.Kestrel");

        logger.LogWarning("w");
        logger.LogCritical(new InvalidOperationException("boom"), "Unhandled");

        (LogSeverity severity, string _, Exception exception) = Assert.Single(log.Entries);
        Assert.Equal(LogSeverity.Error, severity);
        Assert.IsType<InvalidOperationException>(exception);
    }
}
