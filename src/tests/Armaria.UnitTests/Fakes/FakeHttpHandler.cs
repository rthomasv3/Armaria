using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Armaria.UnitTests.Fakes;

// Answers HTTP requests from a table, so metadata source tests never touch the network.
// A route matches when the request URL starts with its prefix; the longest prefix wins.
// A later route for the same prefix replaces an earlier one. Unrouted requests get 404.
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly List<(string Prefix, Func<HttpResponseMessage> Respond)> _routes =
        new List<(string, Func<HttpResponseMessage>)>();

    public List<string> Urls { get; } = new List<string>();
    public List<string> UserAgents { get; } = new List<string>();

    public void Json(string prefix, string body)
    {
        Respond(prefix, HttpStatusCode.OK, Encoding.UTF8.GetBytes(body));
    }

    public void Respond(string prefix, HttpStatusCode status, byte[] body = null)
    {
        _routes.Add((prefix, () => new HttpResponseMessage(status) { Content = new ByteArrayContent(body ?? Array.Empty<byte>()) }));
    }

    public void Throw(string prefix, Exception exception)
    {
        _routes.Add((prefix, () => throw exception));
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string url = request.RequestUri.AbsoluteUri;
        Urls.Add(url);
        UserAgents.Add(string.Join(" ", request.Headers.UserAgent));

        Func<HttpResponseMessage> respond = null;
        int longest = -1;
        foreach ((string prefix, Func<HttpResponseMessage> candidate) in _routes)
        {
            if (url.StartsWith(prefix, StringComparison.Ordinal) && prefix.Length >= longest)
            {
                respond = candidate;
                longest = prefix.Length;
            }
        }
        HttpResponseMessage response = respond == null ? new HttpResponseMessage(HttpStatusCode.NotFound) : respond();
        return Task.FromResult(response);
    }
}
