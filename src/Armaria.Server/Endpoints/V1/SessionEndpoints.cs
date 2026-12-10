using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Sessions as a resource: signing in creates one, signing out deletes it. "current" is
// the session this request is signed in with. Listing and revoking sessions (Settings ->
// Devices) extend the same paths.
public static class SessionEndpoints
{
    public const string CurrentPath = "/api/sessions/v1/current";

    public static void MapSessionEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/sessions/v1");
        group.MapPost("", CreateSession).AllowAnonymous().RequireRateLimiting(RateLimits.SignIn);
        group.MapGet("/current", GetCurrentSession);
        group.MapDelete("/current", DeleteCurrentSession);
    }

    // POST /api/sessions/v1 - sign in (sets the session cookie).
    public static IResult CreateSession(CreateSessionRequest request, ISessionService sessions, IPermissionService permissions,
        ILogService log, HttpContext context)
    {
        IResult result;
        string address = RateLimits.ClientAddress(context);
        SignInResult signIn = sessions.SignIn(request.Username, request.Password, request.InstallId, request.DeviceName);
        switch (signIn.Status)
        {
            case SignInStatus.Success:
                AuthenticatedSession session = signIn.Session;
                SessionCookie.Write(context, signIn.Token, session.Session.ExpiresAt);
                log.Info($"{session.User.Username} signed in on \"{session.Device.Name}\" from {address}");
                result = Results.Created(CurrentPath, SessionMapping.ToResponse(session.Session, session.User, session.Device, permissions));
                break;
            case SignInStatus.InvalidCredentials:
                log.Warn($"Sign-in failed for \"{Shorten(request.Username)}\" from {address}");
                result = ApiProblems.Create(StatusCodes.Status401Unauthorized, "invalid-credentials",
                    "Wrong username or password.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-install-id", "The app sent an invalid install ID.");
                break;
        }
        return result;
    }

    // Usernames typed into a failed sign-in can be anything; keep log lines sane.
    private static string Shorten(string username)
    {
        string text = (username ?? "").Trim();
        return text.Length > 100 ? text.Substring(0, 100) + "…" : text;
    }

    // GET /api/sessions/v1/current - who's signed in, on which device.
    public static IResult GetCurrentSession(CurrentSession current, IPermissionService permissions)
    {
        IResult result = Results.Ok(SessionMapping.ToResponse(current.Session, current.User, current.Device, permissions));
        return result;
    }

    // DELETE /api/sessions/v1/current - sign out.
    public static IResult DeleteCurrentSession(CurrentSession current, ISessionService sessions, HttpContext context)
    {
        sessions.SignOut(current.Session.Id);
        SessionCookie.Clear(context);
        IResult result = Results.NoContent();
        return result;
    }
}
