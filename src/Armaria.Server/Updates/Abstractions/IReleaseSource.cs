using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Updates.Models;

namespace Armaria.Server.Updates.Abstractions;

// Where Armaria's releases are published (GitHub Releases).
public interface IReleaseSource
{
    // The newest full release; pre-releases never count. Throws OperationCanceledException
    // only when the token is cancelled.
    Task<ReleaseLookup> GetLatest(CancellationToken token);
}
