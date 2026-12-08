using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace Armaria.Server.Endpoints;

// Error bodies for the app API: RFC 9457 problem details plus a stable "code" the web app
// can switch on (title and detail are for people and may change). Written by
// ProblemJsonWriter, which needs AddProblemDetails() so Results.Problem uses it.
public static class ApiProblems
{
    public static IResult Create(int statusCode, string code, string detail)
    {
        Dictionary<string, object> extensions = new Dictionary<string, object> { ["code"] = code };
        return Results.Problem(detail: detail, statusCode: statusCode, extensions: extensions);
    }

    // For framework-generated problems, which carry no code of their own.
    public static string DefaultCode(int statusCode)
    {
        string code;
        switch (statusCode)
        {
            case StatusCodes.Status400BadRequest:
                code = "invalid-request";
                break;
            case StatusCodes.Status401Unauthorized:
                code = "not-signed-in";
                break;
            case StatusCodes.Status403Forbidden:
                code = "forbidden";
                break;
            case StatusCodes.Status404NotFound:
                code = "not-found";
                break;
            case StatusCodes.Status429TooManyRequests:
                code = "too-many-requests";
                break;
            default:
                code = "error";
                break;
        }
        return code;
    }

    public static IResult Forbidden()
    {
        return Create(StatusCodes.Status403Forbidden, "forbidden", "You don't have permission to do that.");
    }

    public static IResult NotFound()
    {
        return Create(StatusCodes.Status404NotFound, "not-found", "That doesn't exist.");
    }

    public static IResult NotSignedIn()
    {
        return Create(StatusCodes.Status401Unauthorized, "not-signed-in", "Sign in to continue.");
    }
}
