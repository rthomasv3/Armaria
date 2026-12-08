namespace Armaria.Server.DataAccess.Data;

// One format of one edition, pointing at the stored bytes.
public sealed class FileData
{
    public long Id { get; set; }
    public long EditionId { get; set; }
    public long StoredFileId { get; set; }
    public FileFormat Format { get; set; }
    public long? DerivedFromFileId { get; set; }
    public long CreatedAt { get; set; }
}
