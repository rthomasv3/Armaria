namespace Armaria.Server.Services.Models;

// What KOReader's PUT /syncs/progress sends, already checked for presence.
public sealed class KoSyncPush
{
    // KOReader's partial MD5 of the file.
    public string Document { get; set; }
    public string Progress { get; set; }
    // KOReader's own 0-1; never used to place anything (percentages aren't comparable).
    public double Percentage { get; set; }
    // KOReader's device model ("Kobo_storm") and id; the e-reader itself comes from the
    // device password.
    public string Device { get; set; }
    public string DeviceId { get; set; }
}
