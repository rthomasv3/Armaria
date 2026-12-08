namespace Armaria.Server.DataAccess.Data;

// One file row using a stored file, with the edition and book it belongs to.
public sealed class FileUseData
{
    public long FileId { get; set; }
    public long EditionId { get; set; }
    public string EditionName { get; set; }
    public long? PrivateToUserId { get; set; }
    public long BookId { get; set; }
}
