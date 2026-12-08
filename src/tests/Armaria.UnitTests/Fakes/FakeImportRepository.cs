using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

// Records what the service would write.
public sealed class FakeImportRepository : IImportRepository
{
    public List<ImportData> Imports { get; } = new List<ImportData>();
    public List<string> GenreNames { get; } = new List<string>();

    public ImportedIds Import(ImportData import)
    {
        Imports.Add(import);
        return new ImportedIds { StoredFileId = Imports.Count, BookId = Imports.Count, EditionId = import.ExistingEditionId ?? Imports.Count, FileId = Imports.Count };
    }

    public List<string> GetGenreNames()
    {
        return new List<string>(GenreNames);
    }
}
