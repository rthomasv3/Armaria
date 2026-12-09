using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Models;
using Armaria.Server.Updates.Abstractions;
using Armaria.Server.Updates.Models;

namespace Armaria.Server.Endpoints.V1;

// Settings' About tab. Signed-in users only, like everything else.
public static class AboutEndpoints
{
    public static void MapAboutEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/about/v1");
        group.MapGet("", GetAbout);
        group.MapGet("/notices", GetNotices);
        group.MapGet("/update", GetUpdate).RequirePermission(Permission.ViewUpdates);
    }

    // GET /api/about/v1 -> { version }
    public static IResult GetAbout()
    {
        IResult result = Results.Ok(new AboutResponse { Version = ServerVersion.Current });
        return result;
    }

    // GET /api/about/v1/update -> { available: null | { version, url } }: the newer release
    // the update check last found (UpdateChecker), with the page of its release notes.
    // Admins only.
    public static IResult GetUpdate(IUpdateStatus updates)
    {
        AvailableRelease available = updates.Available;
        UpdateResponse response = new UpdateResponse();
        if (available != null)
        {
            response.Available = new AvailableUpdateResponse { Version = available.Version, Url = available.Url };
        }
        IResult result = Results.Ok(response);
        return result;
    }

    // GET /api/about/v1/notices -> THIRD-PARTY-NOTICES.txt as plain text, the file that
    // shipped with this server, so what About shows never drifts from it.
    public static IResult GetNotices(ServerConfig config)
    {
        IResult result;
        if (File.Exists(config.NoticesPath))
        {
            result = Results.File(config.NoticesPath, "text/plain; charset=utf-8");
        }
        else
        {
            result = ApiProblems.Create(StatusCodes.Status503ServiceUnavailable, "notices-unavailable",
                "The third-party notices file is missing from the server.");
        }
        return result;
    }
}
