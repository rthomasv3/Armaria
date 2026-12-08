namespace Armaria.Server.DataAccess.Data;

public sealed class DeviceData
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Name { get; set; }
    public DeviceType Type { get; set; }
    // App devices: the ID the app generated on first run. Null for e-readers.
    public string InstallId { get; set; }
    // E-readers: slow hash of MD5(device password). Null for app devices.
    public string PasswordHash { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
    public long? LastUsedAt { get; set; }
}
