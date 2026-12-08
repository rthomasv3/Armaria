using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class LastScanResponse
{
    // Unix milliseconds UTC.
    public long StartedAt { get; set; }
    public long FinishedAt { get; set; }
    // "complete", "root-missing", "root-empty" or "listing-failed" (skipped, nothing marked
    // missing), "cancelled" (stopped for shutdown), or "error".
    public string Result { get; set; }
    public int Added { get; set; }
    public int Changed { get; set; }
    public int Moved { get; set; }
    public int Regrouped { get; set; }
    public int NowMissing { get; set; }
    public int Returned { get; set; }
    public int RemovedBooks { get; set; }
    // Files missing for over 7 days, removed for good.
    public int RemovedMissing { get; set; }
    // Files that can't be imported, newly logged by this scan.
    public int Problems { get; set; }
}
