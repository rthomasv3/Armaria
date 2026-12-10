using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// An upload that has fully arrived, read: what the file is, the fields that identify it and
// what adding it would do. The other properties are unset unless Status is Success.
public sealed class UploadPreview
{
    public UploadPreviewStatus Status { get; set; }
    public StagedUpload Upload { get; set; }
    public LibraryData Library { get; set; }
    // What the file really is; null when it couldn't be read.
    public FileFormat? Format { get; set; }
    // The fields the plan was made from: the ones sent, tidied, or the file's own.
    public UploadFields Fields { get; set; }
    public UploadPlan Plan { get; set; }
}
