namespace Armaria.Server.DataAccess.Data;

// One of a user's devices as Settings -> Devices lists it.
public sealed class DeviceSummaryData
{
    public long Id { get; set; }
    public string Name { get; set; }
    public DeviceType Type { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
    // Moves at sign-in and when a session renews (at most once a day); null if never used.
    public long? LastUsedAt { get; set; }
    // An app device with an unexpired session. False once it signed itself out.
    public bool SignedIn { get; set; }
}
