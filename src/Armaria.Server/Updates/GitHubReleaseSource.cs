using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Updates.Abstractions;
using Armaria.Server.Updates.Models;

namespace Armaria.Server.Updates;

// Armaria's releases on GitHub. One request, GitHub's "latest release" of the repository:
// the newest release that isn't a pre-release or a draft, and 404 when there's none. Nothing
// about this server is sent: no version, no identifier, only the client name GitHub insists
// on. Unauthenticated requests are limited to 60 an hour per address, far above one a day.
public sealed class GitHubReleaseSource : IReleaseSource
{
    public const string Repository = "rthomasv3/Armaria";
    public const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
    public const string UserAgent = "Armaria";

    private readonly HttpClient _http;

    public GitHubReleaseSource(HttpClient http)
    {
        _http = http;
    }

    public static HttpClient CreateHttpClient()
    {
        SocketsHttpHandler handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };
        HttpClient http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 1024 * 1024,
        };
        return http;
    }

    // The release's page, built from the version read (never a URL taken from the answer).
    public static string ReleasePage(ReleaseVersion version)
    {
        return $"https://github.com/{Repository}/releases/tag/v{version}";
    }

    public async Task<ReleaseLookup> GetLatest(CancellationToken token)
    {
        ReleaseLookup lookup = new ReleaseLookup { Status = ReleaseLookupStatus.Failed };
        try
        {
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, LatestUrl))
            {
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                using (HttpResponseMessage response = await _http.SendAsync(request, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        Read(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false), lookup);
                    }
                    else if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        lookup.Status = ReleaseLookupStatus.None;
                    }
                    else
                    {
                        lookup.Problem = $"GitHub answered HTTP {(int)response.StatusCode}";
                    }
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !token.IsCancellationRequested))
        {
            // No internet, GitHub unreachable, or the 30 s timeout.
            lookup.Problem = exception.Message;
        }
        return lookup;
    }

    private static void Read(string body, ReleaseLookup lookup)
    {
        try
        {
            using (JsonDocument document = JsonDocument.Parse(body))
            {
                JsonElement root = document.RootElement;
                string tag = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("tag_name", out JsonElement name)
                    && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
                ReleaseVersion version = ReleaseVersion.Parse(tag);
                if (version == null)
                {
                    lookup.Problem = "GitHub's latest release has a tag that isn't a version";
                }
                else if (version.IsPreRelease)
                {
                    lookup.Status = ReleaseLookupStatus.None;
                }
                else
                {
                    lookup.Status = ReleaseLookupStatus.Found;
                    lookup.Version = version;
                    lookup.Url = ReleasePage(version);
                }
            }
        }
        catch (JsonException exception)
        {
            lookup.Problem = $"GitHub sent unreadable JSON: {exception.Message}";
        }
    }
}
