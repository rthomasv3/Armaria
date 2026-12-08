using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A user as the admin's Users tab shows them.
[GaldrJsonSerializable]
public sealed class UserDetailsResponse
{
    public long Id { get; set; }
    public string Username { get; set; }
    // "admin" or "user".
    public string Role { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
    // The newest last-used time of their devices; null when they've never signed in.
    public long? LastActiveAt { get; set; }
    // How many e-readers they have: they sign in with the username, so renaming the user
    // means changing it on each.
    public int EReaders { get; set; }
}
