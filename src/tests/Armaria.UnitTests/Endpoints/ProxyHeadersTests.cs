using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Armaria.Server.Endpoints;
using Xunit;

namespace Armaria.UnitTests.Endpoints;

public sealed class ProxyHeadersTests
{
    [Theory]
    // cloudflared or a proxy on the Docker network, the LAN or the host itself.
    [InlineData("172.18.0.5")]
    [InlineData("::ffff:172.18.0.5")]
    [InlineData("10.0.0.20")]
    [InlineData("192.168.1.20")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("fd00::5")]
    public async Task FromAPrivateAddress_TheVisitorAndHttpsAreBelieved(string proxy)
    {
        HttpContext context = await Run(proxy, "203.0.113.7", "https");

        Assert.Equal("203.0.113.7", RateLimits.ClientAddress(context));
        Assert.True(context.Request.IsHttps);
    }

    [Theory]
    [InlineData("198.51.100.9")]
    [InlineData("2001:db8::9")]
    public async Task FromAPublicAddress_TheHeadersAreIgnored(string sender)
    {
        HttpContext context = await Run(sender, "10.0.0.1", "https");

        Assert.Equal(sender, RateLimits.ClientAddress(context));
        Assert.False(context.Request.IsHttps);
    }

    [Fact]
    public async Task AChainOfProxies_StopsAtTheFirstOutsideAddress()
    {
        // The visitor claims 10.9.9.9 themselves; Cloudflare adds their real address, then a
        // LAN proxy adds Cloudflare's hop.
        HttpContext context = await Run("172.18.0.5", "10.9.9.9, 203.0.113.7, 192.168.1.2", "https");

        Assert.Equal("203.0.113.7", RateLimits.ClientAddress(context));
    }

    [Fact]
    public async Task NoHeaders_TheConnectionStands()
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.20");

        await Middleware().Invoke(context);

        Assert.Equal("192.168.1.20", RateLimits.ClientAddress(context));
        Assert.False(context.Request.IsHttps);
    }

    private static async Task<HttpContext> Run(string connection, string forwardedFor, string proto)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(connection);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = proto;
        await Middleware().Invoke(context);
        return context;
    }

    private static ForwardedHeadersMiddleware Middleware()
    {
        return new ForwardedHeadersMiddleware(_ => Task.CompletedTask,
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, Options.Create(ProxyHeaders.Options()));
    }
}
