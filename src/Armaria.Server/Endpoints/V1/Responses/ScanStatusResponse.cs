using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ScanStatusResponse
{
    // "idle", "queued" or "scanning".
    public string State { get; set; }
    // "watcher", "listing" (network and FUSE shares) or "none".
    public string ChangeDetection { get; set; }
    // Null until a scan has finished since the server started.
    public LastScanResponse LastScan { get; set; }
}
