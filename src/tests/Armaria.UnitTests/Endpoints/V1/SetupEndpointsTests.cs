using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class SetupEndpointsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetSetupStatus_ReportsRequired(bool required)
    {
        IResult result = SetupEndpoints.GetSetupStatus(new FakeSetupService { Required = required });

        Assert.Equal(required, Assert.IsType<Ok<SetupStatusResponse>>(result).Value.Required);
    }

    [Fact]
    public void CompleteSetup_Success_SetsCookieAndReturnsSession()
    {
        FakeSetupService setup = new FakeSetupService
        {
            NextResult = new SetupResult { Status = SetupStatus.Success, SignIn = SessionFixtures.SignedIn() },
        };
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = SetupEndpoints.CompleteSetup(new CompleteSetupRequest(), setup, new PermissionService(), context);

        Assert.Equal("robert", Assert.IsType<Ok<SessionResponse>>(result).Value.User.Username);
        Assert.Contains("armaria_session=the-token", context.Response.Headers.SetCookie.ToString());
    }

    [Theory]
    [InlineData(SetupStatus.AlreadyComplete, 409, "setup-complete")]
    [InlineData(SetupStatus.InvalidSetupCode, 401, "invalid-setup-code")]
    [InlineData(SetupStatus.InvalidUsername, 400, "invalid-username")]
    [InlineData(SetupStatus.InvalidPassword, 400, "invalid-password")]
    [InlineData(SetupStatus.InvalidInstallId, 400, "invalid-install-id")]
    public void CompleteSetup_Failures_MapToProblems(SetupStatus status, int statusCode, string code)
    {
        FakeSetupService setup = new FakeSetupService { NextResult = new SetupResult { Status = status } };
        DefaultHttpContext context = new DefaultHttpContext();

        IResult result = SetupEndpoints.CompleteSetup(new CompleteSetupRequest(), setup, new PermissionService(), context);

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(statusCode, problem.StatusCode);
        Assert.Equal(code, problem.ProblemDetails.Extensions["code"]);
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }
}
