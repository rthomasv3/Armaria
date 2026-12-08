using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface IImportRepository
{
    // Writes the whole import in one transaction: nothing is left half-written on failure.
    // People, series, genres and tags are matched by name (ignoring case) and created when
    // missing. Throws when the stored file's path is already taken in the library.
    ImportedIds Import(ImportData import);

    // Genre names already in the database (they count as genres, beside the built-in list).
    List<string> GetGenreNames();
}
