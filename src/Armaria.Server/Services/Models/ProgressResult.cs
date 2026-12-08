using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class ProgressResult
{
    public ProgressStatus Status { get; set; }
    // The book's reading state after the change. Null unless Success.
    public BookProgressData Progress { get; set; }
}
