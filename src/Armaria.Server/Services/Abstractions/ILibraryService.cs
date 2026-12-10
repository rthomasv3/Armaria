using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

public interface ILibraryService
{
    // The libraries this user can see, ordered by name.
    List<LibraryData> ListLibraries(UserData user);

    // Null when no library has this id.
    LibraryData GetLibrary(long id);

    LibraryResult CreateLibrary(string name, string rootPath, LibraryType type);

    // Name and root path only; a library's type is fixed once created.
    LibraryResult UpdateLibrary(long id, string name, string rootPath);

    // Removes the library and everything in it from the database. Files on disk are
    // untouched. False when there was no such library.
    bool DeleteLibrary(long id);

    // A folder's subfolders, for Add library's folder browser: any folder on the server
    // (admins only). Without a path it starts at /library when that exists, otherwise at
    // the filesystem root.
    FolderListing ListFolders(string path);
}
