using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// A position sent by the web reader. The device comes from the session; the time is the
// arrival's, or for one queued offline its corrected device time (`Time`).
public sealed class PositionEdit
{
    public long FileId { get; set; }
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // Null when the request named a kind that doesn't exist.
    public AnchorKind? AnchorKind { get; set; }
    public string Anchor { get; set; }
    // Optional, from the web reader: its estimate of the file's characters of text, and the
    // user's reading speed (characters a minute over `SpeedMinutes` of measured reading).
    public long? TextLength { get; set; }
    public double? CharsPerMinute { get; set; }
    public double? SpeedMinutes { get; set; }
    // Queued offline: when it was read, by the device's clock. Null: now.
    public DeviceTime Time { get; set; }
}
