using System.Net;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Endpoints;
using Xunit;

namespace Armaria.UnitTests.Endpoints;

public sealed class RateLimitsTests
{
    [Fact]
    public void RejectionLog_OncePerClientPerMinute()
    {
        RateLimits.RejectionLog log = new RateLimits.RejectionLog();

        Assert.True(log.ShouldLog("10.0.0.1", 1_000));
        Assert.False(log.ShouldLog("10.0.0.1", 30_000));
        Assert.True(log.ShouldLog("10.0.0.2", 30_000));
        Assert.True(log.ShouldLog("10.0.0.1", 61_000));
    }

    [Theory]
    [InlineData("::ffff:192.168.1.151", "192.168.1.151")]
    [InlineData("192.168.1.151", "192.168.1.151")]
    [InlineData("fe80::1", "fe80::1")]
    public void ClientAddress_ShowsIpv4Plainly(string remote, string expected)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);

        Assert.Equal(expected, RateLimits.ClientAddress(context));
    }

    [Fact]
    public void ClientAddress_Unknown()
    {
        Assert.Equal("unknown", RateLimits.ClientAddress(new DefaultHttpContext()));
    }
}
