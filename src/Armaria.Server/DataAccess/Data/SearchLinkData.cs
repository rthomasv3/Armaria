namespace Armaria.Server.DataAccess.Data;

// A book's link to a person, series, genre or tag (by id).
public readonly record struct SearchLinkData(long BookId, long Id);
