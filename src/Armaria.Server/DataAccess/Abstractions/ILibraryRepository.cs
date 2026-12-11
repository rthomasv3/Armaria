using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface ILibraryRepository
{
    // All libraries, ordered by name.
    List<LibraryData> GetAll();

    // Null when no library has this id.
    LibraryData Get(long id);

    // The libraries this user can see, ordered by name: every one for an admin or a user
    // whose "all libraries" switch is on, otherwise the ones ticked for them.
    List<LibraryData> GetVisible(long userId);

    // Null when no library has this id, or this user can't see it.
    LibraryData GetVisible(long id, long userId);

    // Whether any file of the library is on record as there (not missing).
    bool HasFiles(long id);

    // Inserts the library and returns its new id (also set on the passed object).
    // CreatedAt defaults to now when left at 0.
    long Add(LibraryData library);

    // Updates name and root path (the type never changes).
    void Update(LibraryData library);

    // Deletes the library and, by cascade, everything in it (books, editions, files,
    // progress, series). Files on disk are untouched. Returns false when there was none.
    bool Delete(long id);
}
