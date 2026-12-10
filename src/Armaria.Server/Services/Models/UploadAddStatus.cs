namespace Armaria.Server.Services.Models;

public enum UploadAddStatus
{
    Added,
    // The upload couldn't be previewed (Preview.Status says why), or it ended meanwhile.
    NotReady,
    // The fields as they are don't add anything: something is still asked for, or there's
    // nothing to add (Preview.Plan says which).
    NotAddable,
    // A file appeared at the planned path since the preview.
    NameTaken,
    // The file couldn't be moved into place; it's still staged.
    NotWritable,
    // It was moved but couldn't be recorded; it's staged again.
    Failed,
}
