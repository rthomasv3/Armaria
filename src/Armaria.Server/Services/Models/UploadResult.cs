using Armaria.Server.Storage;

namespace Armaria.Server.Services.Models;

public sealed class UploadResult
{
    public UploadStatus Status { get; set; }
    public StagedUpload Upload { get; set; }
    public string Detail { get; set; }
    public WriteProblem Problem { get; set; }
}
