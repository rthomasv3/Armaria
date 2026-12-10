using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class SessionEndpointsTests
{
    [Fact]
    public void CreateSession_Success_SetsCookieAndReturnsCreated()
    {
        FakeSessionService sessions = new FakeSessionService { NextSignIn = SessionFixtures.SignedIn() };
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = SessionEndpoints.CreateSession(
            new CreateSessionRequest { Username = "robert", Password = "pw", InstallId = "abc" }, sessions, new PermissionService(), new FakeLogService(), context);

        Created<SessionResponse> created = Assert.IsType<Created<SessionResponse>>(result);
        Assert.Equal("/api/sessions/v1/current", created.Location);
        Assert.Equal("robert", created.Value.User.Username);
        Assert.Equal("admin", created.Value.User.Role);
        Assert.Equal("Firefox on Linux", created.Value.Device.Name);
        Assert.Equal("app", created.Value.Device.Type);
        string cookie = context.Response.Headers.SetCookie.ToString();
        Assert.Contains("armaria_session=the-token", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.DoesNotContain("secure", cookie);
    }

    [Fact]
    public void CreateSession_OverHttps_CookieIsSecure()
    {
        FakeSessionService sessions = new FakeSessionService { NextSignIn = SessionFixtures.SignedIn() };
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.Scheme = "https";

        SessionEndpoints.CreateSession(new CreateSessionRequest(), sessions, new PermissionService(), new FakeLogService(), context);

        Assert.Contains("secure", context.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void CreateSession_InvalidCredentials_Is401WithoutCookie()
    {
        FakeSessionService sessions = new FakeSessionService
        {
            NextSignIn = new SignInResult { Status = SignInStatus.InvalidCredentials },
        };
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = SessionEndpoints.CreateSession(new CreateSessionRequest(), sessions, new PermissionService(), new FakeLogService(), context);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
        Assert.Equal("invalid-credentials", problem.ProblemDetails.Extensions["code"]);
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public void CreateSession_InvalidInstallId_Is400()
    {
        FakeSessionService sessions = new FakeSessionService
        {
            NextSignIn = new SignInResult { Status = SignInStatus.InvalidInstallId },
        };

        IResult result = SessionEndpoints.CreateSession(new CreateSessionRequest(), sessions, new PermissionService(), new FakeLogService(), new DefaultHttpContext());

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsType<ProblemHttpResult>(result).StatusCode);
    }

    [Fact]
    public void GetCurrentSession_MapsSession()
    {
        IResult result = SessionEndpoints.GetCurrentSession(new CurrentSession(SessionFixtures.Admin()), new PermissionService());

        Ok<SessionResponse> ok = Assert.IsType<Ok<SessionResponse>>(result);
        Assert.Equal(9, ok.Value.Id);
        Assert.Equal(1_800_000_000_000, ok.Value.ExpiresAt);
        Assert.Equal(1, ok.Value.User.Id);
        Assert.Equal(4, ok.Value.Device.Id);
    }

    [Fact]
    public void DeleteCurrentSession_SignsOutAndClearsCookie()
    {
        FakeSessionService sessions = new FakeSessionService();
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = SessionEndpoints.DeleteCurrentSession(new CurrentSession(SessionFixtures.Admin()), sessions, context);

        Assert.IsType<NoContent>(result);
        Assert.Equal(9, sessions.SignedOutSessionId);
        Assert.Contains("armaria_session=;", context.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void CreateSession_LogsWhoSignedInWithoutSecrets()
    {
        FakeSessionService sessions = new FakeSessionService { NextSignIn = SessionFixtures.SignedIn() };
        FakeLogService log = new FakeLogService();
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.5");

        SessionEndpoints.CreateSession(new CreateSessionRequest { Username = "robert", Password = "hunter2", InstallId = "abc" }, sessions, new PermissionService(), log, context);

        Assert.Equal("robert signed in on \"Firefox on Linux\" from 10.0.0.5", log.LastMessage);
        Assert.DoesNotContain("hunter2", log.LastMessage);
        Assert.DoesNotContain("the-token", log.LastMessage);
    }

    [Fact]
    public void CreateSession_InvalidCredentials_LogsAWarningWithTheAddress()
    {
        FakeSessionService sessions = new FakeSessionService { NextSignIn = new SignInResult { Status = SignInStatus.InvalidCredentials } };
        FakeLogService log = new FakeLogService();
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.9");

        SessionEndpoints.CreateSession(new CreateSessionRequest { Username = " mallory ", Password = "guess" }, sessions, new PermissionService(), log, context);

        (Armaria.Server.Logging.LogSeverity severity, string message, System.Exception _) = Assert.Single(log.Entries);
        Assert.Equal(Armaria.Server.Logging.LogSeverity.Warn, severity);
        Assert.Equal("Sign-in failed for \"mallory\" from 10.0.0.9", message);
    }
}
