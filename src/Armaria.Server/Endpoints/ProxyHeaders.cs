using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace Armaria.Server.Endpoints;

// Behind a reverse proxy or a Cloudflare Tunnel, the connection comes from the proxy over
// plain HTTP. The proxy says who the visitor is (X-Forwarded-For) and that they used HTTPS
// (X-Forwarded-Proto); these options make the server believe it, but only from private and
// loopback addresses, where a home proxy or cloudflared runs. Headers from anywhere else
// are ignored, so nobody can fake their address from outside. Sign-in limits, the session
// cookie's Secure flag and the logs then see the real visitor.
public static class ProxyHeaders
{
    private static readonly string[] TrustedNetworks =
    {
        "127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16",
        "::1/128", "fc00::/7", "fe80::/10",
    };

    public static ForwardedHeadersOptions Options()
    {
        ForwardedHeadersOptions options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            // Walk back through every trusted hop (Cloudflare -> a proxy -> here), stopping
            // at the first address that isn't one of ours: that's the visitor.
            ForwardLimit = null,
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (string network in TrustedNetworks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
        return options;
    }
}
