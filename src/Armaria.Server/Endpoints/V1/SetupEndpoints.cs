using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/setup/v1").AllowAnonymous();
        group.MapGet("", GetSetupStatus);
        group.MapPost("", CompleteSetup).RequireRateLimiting(RateLimits.SignIn);
    }

    // GET /api/setup/v1
    public static IResult GetSetupStatus(ISetupService setup)
    {
        IResult result = Results.Ok(new SetupStatusResponse { Required = setup.IsSetupRequired() });
        return result;
    }

    // POST /api/setup/v1 - creates the first admin and signs them in (sets the session cookie).
    public static IResult CompleteSetup(CompleteSetupRequest request, ISetupService setup, IPermissionService permissions, HttpContext context)
    {
        IResult result;
        SetupResult outcome = setup.CompleteSetup(request.SetupCode, request.Username, request.Password,
            request.InstallId, request.DeviceName);
        switch (outcome.Status)
        {
            case SetupStatus.Success:
                AuthenticatedSession session = outcome.SignIn.Session;
                SessionCookie.Write(context, outcome.SignIn.Token, session.Session.ExpiresAt);
                result = Results.Ok(SessionMapping.ToResponse(session.Session, session.User, session.Device, permissions));
                break;
            case SetupStatus.AlreadyComplete:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "setup-complete", "Setup has already been completed.");
                break;
            case SetupStatus.InvalidSetupCode:
                result = ApiProblems.Create(StatusCodes.Status401Unauthorized, "invalid-setup-code", "That setup code isn't right.");
                break;
            case SetupStatus.InvalidUsername:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-username",
                    "Usernames need 1 to 64 characters.");
                break;
            case SetupStatus.InvalidPassword:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-password",
                    "Passwords need at least 8 characters.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-install-id", "The app sent an invalid install ID.");
                break;
        }
        return result;
    }
}
