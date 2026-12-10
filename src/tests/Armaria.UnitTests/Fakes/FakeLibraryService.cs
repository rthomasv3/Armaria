using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

// Returns whatever results the test sets.
public sealed class FakeLibraryService : ILibraryService
{
    public List<LibraryData> Libraries { get; } = new List<LibraryData>();
    public LibraryResult NextResult { get; set; }
    public LibraryType? LastCreatedType { get; private set; }

    public List<LibraryData> ListLibraries(UserData user)
    {
        return new List<LibraryData>(Libraries);
    }

    public LibraryData GetLibrary(long id)
    {
        return Libraries.Find(l => l.Id == id);
    }

    public LibraryResult CreateLibrary(string name, string rootPath, LibraryType type)
    {
        LastCreatedType = type;
        return NextResult;
    }

    public LibraryResult UpdateLibrary(long id, string name, string rootPath)
    {
        return NextResult;
    }

    public FolderListing NextListing { get; set; } = new FolderListing { Status = FolderListStatus.NotFound };
    public string LastListedPath { get; private set; }

    public FolderListing ListFolders(string path)
    {
        LastListedPath = path;
        return NextListing;
    }

    public bool DeleteLibrary(long id)
    {
        return Libraries.RemoveAll(l => l.Id == id) > 0;
    }
}
