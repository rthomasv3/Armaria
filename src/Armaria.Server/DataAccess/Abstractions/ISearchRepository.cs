using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// Reads for library search. Books, names
// and links are read for every library without the visibility filter, so matching costs
// one plain read; whatever search shows or counts goes through VisibleBooks first, the
// book list's own filter.
public interface ISearchRepository
{
    // Every book's id, title, subtitle and sort title. Not filtered.
    List<SearchableBookData> ReadBooks();

    // Every person's and series' name and sort name. Not filtered.
    SearchNamesData ReadNames();

    // The books linked to these people (as author) or series. Not filtered.
    List<SearchLinkData> ReadLinks(SearchLinkKind kind, List<long> ids);

    // The authors of these books.
    List<SearchLinkData> ReadAuthorsOf(List<long> bookIds);

    // Which of these books the user can see (with a file that's there).
    HashSet<long> VisibleBooks(ICollection<long> bookIds, long userId);
}
