namespace Armaria.Server.DataAccess.Data;

// An e-reader's last string for one edition (koreader_last_push).
public sealed class KoSyncLastPushData
{
    public string Progress { get; set; }
    // What KOReader pushed with ("Kobo_storm", a hex id); null when it sent none, or the
    // e-reader has only ever been sent a place.
    public string KoReaderDevice { get; set; }
    public string KoReaderDeviceId { get; set; }
}
