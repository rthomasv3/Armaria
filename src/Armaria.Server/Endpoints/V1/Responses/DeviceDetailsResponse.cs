using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One of your devices as Settings -> Devices shows it.
[GaldrJsonSerializable]
public sealed class DeviceDetailsResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // "app" or "ereader".
    public string Type { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
    // Moves at sign-in and at most once a day after; null if never used.
    public long? LastUsedAt { get; set; }
    // The device this request came from.
    public bool Current { get; set; }
    // It has a session that's still good (false once it signed itself out).
    public bool SignedIn { get; set; }
}
