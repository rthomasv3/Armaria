using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Library search (the header's search dialog), across every library the user can see.
// Its own interface so a faster implementation can replace this one class.
public interface ISearchService
{
    // One slice of the books, authors and series whose title or name contains the text as
    // a phrase, best first, with the total. Blank text finds nothing.
    SearchPageData Search(SearchQuery query, UserData user);
}
