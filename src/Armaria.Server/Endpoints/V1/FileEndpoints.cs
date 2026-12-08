using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Endpoints.V1;

// Files by id, for a device checking its downloaded books against the server: a file
// changed in place has a new hash, a missing one is still listed, and one that's gone (or
// no longer visible) is left out.
public static class FileEndpoints
{
    public const int MaxIds = 500;

    public static void MapFileEndpoints(this WebApplication app)
    {
        app.MapGet("/api/files/v1", ListFiles);
    }

    // GET /api/files/v1?ids=12,40,57 - up to 500 file ids.
    public static IResult ListFiles(IBookService books, CurrentSession current, string ids = null)
    {
        IResult result;
        List<long> parsed = new List<long>();
        bool valid = ids != null;
        if (valid)
        {
            foreach (string part in ids.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                valid &= long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long id);
                parsed.Add(id);
            }
        }
        if (!valid || parsed.Count > MaxIds)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", $"ids must be up to {MaxIds} file ids, separated by commas.");
        }
        else
        {
            List<FileStateResponse> files = new List<FileStateResponse>();
            foreach (FileStateData file in books.ListFileStates(parsed, current.User))
            {
                files.Add(new FileStateResponse
                {
                    Id = file.FileId,
                    BookId = file.BookId,
                    EditionId = file.EditionId,
                    Sha256 = file.Sha256,
                    Missing = file.Missing,
                });
            }
            result = Results.Ok(new ListFilesResponse { Files = files });
        }
        return result;
    }
}
