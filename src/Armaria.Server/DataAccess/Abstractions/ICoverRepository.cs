using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Abstractions;

public interface ICoverRepository
{
    // Deletes cover rows no edition uses any more (after deletes and regrouping). Safe at
    // any time: an import adds its cover row and the edition using it in one transaction.
    int DeleteUnused();

    // Every cover's public id.
    HashSet<string> GetPublicIds();

    // Covers whose sizes haven't been made yet, oldest first.
    List<Data.CoverData> GetUnprocessed();

    // False when the row is gone (its edition was deleted meanwhile).
    bool MarkProcessed(long coverId, long now);

    // The books with an edition using this cover.
    List<long> GetBookIds(long coverId);

    // Removes the row; editions using it go back to no cover.
    void Delete(long coverId);
}
