using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface ILookupRepository
{
    // Puts every failed edition back to pending; returns how many.
    int RetryFailed();

    // Pending editions in Books libraries, oldest first.
    List<LookupCandidateData> GetPending(int limit);

    void SetState(IReadOnlyCollection<long> editionIds, LookupState state, long now);

    // Fills the edition's and its book's gaps and sets its state, in one transaction.
    // Returns false when the edition is gone (deleted or regrouped by a scan meanwhile).
    // fill.Cover.Id is set when the cover was used; it's left 0 when the edition already
    // had one, and the unused original is then cleaned up as an orphan.
    bool Fill(LookupFillData fill, LookupState state, long now);
}
