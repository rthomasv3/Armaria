using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.V1.Responses;

namespace Armaria.Server.Endpoints.V1;

// Settings' About tab. Signed-in users only, like everything else.
public static class AboutEndpoints
{
    public static void MapAboutEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/about/v1");
        group.MapGet("", GetAbout);
        group.MapGet("/notices", GetNotices);
    }

    // GET /api/about/v1 -> { version }
    public static IResult GetAbout()
    {
        IResult result = Results.Ok(new AboutResponse { Version = ServerVersion.Current });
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
