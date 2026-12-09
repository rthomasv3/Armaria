using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Updates;
using Armaria.Server.Updates.Abstractions;
using Armaria.Server.Updates.Models;

namespace Armaria.UnitTests.Fakes;

// The release source the server gets in tests, so the update check never reaches GitHub.
// No release has been published until a test says so.
public sealed class FakeReleaseSource : IReleaseSource
{
    public ReleaseLookup Answer { get; set; } = new ReleaseLookup { Status = ReleaseLookupStatus.None };
    public int Calls { get; private set; }

    public void Publish(string version)
    {
        ReleaseVersion parsed = ReleaseVersion.Parse(version);
        Answer = new ReleaseLookup { Status = ReleaseLookupStatus.Found, Version = parsed, Url = GitHubReleaseSource.ReleasePage(parsed) };
    }

    public void Fail(string problem)
    {
        Answer = new ReleaseLookup { Status = ReleaseLookupStatus.Failed, Problem = problem };
    }

    public Task<ReleaseLookup> GetLatest(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult(Answer);
    }
}
