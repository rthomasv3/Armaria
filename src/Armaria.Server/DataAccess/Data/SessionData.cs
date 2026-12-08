namespace Armaria.Server.DataAccess.Data;

public sealed class SessionData
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long DeviceId { get; set; }
    // SHA-256 of the token (lowercase hex); the token itself is never stored.
    public string TokenHash { get; set; }
    // Unix milliseconds UTC. LastUsedAt and ExpiresAt move together, at most once a day.
    public long CreatedAt { get; set; }
    public long LastUsedAt { get; set; }
    public long ExpiresAt { get; set; }
}
