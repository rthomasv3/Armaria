namespace Armaria.Server.DataAccess.Data;

public sealed class EditionData
{
    public long Id { get; set; }
    public long BookId { get; set; }
    // "Standard" unless named by a filename suffix or on upload.
    public string Name { get; set; }
    // Null = shared (including scanned files); a user id = private to that user.
    public long? PrivateToUserId { get; set; }
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public string Isbn { get; set; }
    public string Language { get; set; }
    public int? PageCount { get; set; }
    public long? CoverId { get; set; }
    public LookupState LookupState { get; set; }
    // The Open Library edition it was matched or identified as, for Refresh.
    public string OpenLibraryKey { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}
