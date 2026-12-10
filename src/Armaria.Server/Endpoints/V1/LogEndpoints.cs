using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;

namespace Armaria.Server.Endpoints.V1;

// The admin Logs page: the daily log files and their text. Admin-only, since logs show
// other users' usernames and IPs, and every file's path.
public static class LogEndpoints
{
    public static void MapLogEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/logs/v1").RequirePermission(Permission.ViewLogs);
        group.MapGet("", ListLogFiles);
        group.MapGet("/{name}", GetLogFile);
    }

    // GET /api/logs/v1
    public static IResult ListLogFiles(ILogFileService logs)
    {
        List<LogFileResponse> files = new List<LogFileResponse>();
        foreach (FileDetails file in logs.ListLogFiles())
        {
            files.Add(new LogFileResponse { Name = file.Name, SizeBytes = file.SizeBytes, ModifiedAt = file.ModifiedAt });
        }

        IResult result = Results.Ok(new ListLogFilesResponse { Files = files });
        return result;
    }

    // GET /api/logs/v1/{name} - the file as plain text. Today's file is still growing, so
    // it's never cached.
    public static IResult GetLogFile(string name, ILogFileService logs, HttpContext context)
    {
        IResult result = ApiProblems.NotFound();
        string path = logs.GetLogFile(name);
        if (path != null)
        {
            context.Response.Headers.CacheControl = "no-store";
            result = Results.File(path, "text/plain; charset=utf-8");
        }
        return result;
    }
}
