using Armaria.Server.Updates.Models;

namespace Armaria.Server.Updates.Abstractions;

// What the update check last found.
public interface IUpdateStatus
{
    // The newer full release, or null: none is newer, the check is off, or it hasn't had
    // an answer yet.
    AvailableRelease Available { get; }
}
