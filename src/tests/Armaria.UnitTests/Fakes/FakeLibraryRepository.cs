using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

// Hand-written fake: an in-memory list standing in for the database.
public sealed class FakeLibraryRepository : ILibraryRepository
{
    private long _nextId = 1;

    public List<LibraryData> Libraries { get; } = new List<LibraryData>();

    public List<LibraryData> GetAll()
    {
        return new List<LibraryData>(Libraries);
    }

    public LibraryData Get(long id)
    {
        return Libraries.Find(l => l.Id == id);
    }

    public long Add(LibraryData library)
    {
        library.Id = _nextId++;
        Libraries.Add(library);
        return library.Id;
    }

    public void Update(LibraryData library)
    {
        LibraryData existing = Get(library.Id);
        existing.Name = library.Name;
        existing.RootPath = library.RootPath;
    }

    public bool Delete(long id)
    {
        return Libraries.RemoveAll(l => l.Id == id) > 0;
    }
}
