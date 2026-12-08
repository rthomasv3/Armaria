using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GaldrJson;
using GaldrJson.AspNetCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Devices;
using Armaria.Server.Endpoints;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Services;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints;

// Device sign-in on the device protocols, both ways of sending credentials. (KOReader's is
// also covered end to end in the integration tests; OPDS's Basic auth has no endpoint yet.)
public sealed class DeviceAuthenticationMiddlewareTests
{
    private const string Password = "maple orbit crisp lunar";
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakeDeviceRepository _devices = new FakeDeviceRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly DeviceSignInService _signIn;
    private readonly IServiceProvider _services;

    public DeviceAuthenticationMiddlewareTests()
    {
        _users.Users.Add(new UserData { Id = 1, Username = "alice" });
        _devices.Add(new DeviceData { UserId = 1, Name = "Kobo", Type = DeviceType.EReader, PasswordHash = _hasher.Hash(DevicePasswords.Key(Password)) });
        _signIn = new DeviceSignInService(_users, _devices, _hasher, new FakeTimeProvider(), new FakeLogService()) { FailureDelay = TimeSpan.Zero };
        GaldrJsonOptions json = new GaldrJsonOptions { PropertyNamingPolicy = PropertyNamingPolicy.CamelCase };
        ServiceCollection services = new ServiceCollection();
        services.AddLogging();
        services.AddGaldrJson(json);
        services.AddSingleton<Microsoft.AspNetCore.Http.IProblemDetailsWriter>(new ProblemJsonWriter(json));
        services.AddProblemDetails();
        _services = services.BuildServiceProvider();
    }

    [Fact]
    public async Task Basic_TheRightPassword_SignsTheEReaderIn()
    {
        (HttpContext context, CurrentDevice signedIn) = await Run(DeviceCredentials.Basic, Basic("Alice", Password));

        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("Kobo", signedIn.Device.Name);
    }

    [Fact]
    public async Task Basic_NoneOrWrong_Is401WithTheChallenge()
    {
        foreach (string header in new[] { null, Basic("alice", "wrong words"), "Basic !!!", "Bearer token" })
        {
            (HttpContext context, CurrentDevice signedIn) = await Run(DeviceCredentials.Basic, header);

            Assert.Equal(401, context.Response.StatusCode);
            Assert.Equal("Basic realm=\"Armaria\", charset=\"UTF-8\"", context.Response.Headers.WWWAuthenticate.ToString());
            Assert.Null(signedIn);
        }
    }

    [Fact]
    public async Task KoReader_TheMd5Key_SignsIn_AndARefusalIsAMessage()
    {
        (HttpContext ok, CurrentDevice signedIn) = await Run(DeviceCredentials.KoReader, null,
            ("x-auth-user", "alice"), ("x-auth-key", DevicePasswords.Key(Password)));
        (HttpContext refused, _) = await Run(DeviceCredentials.KoReader, null,
            ("x-auth-user", "alice"), ("x-auth-key", DevicePasswords.Key("wrong")));

        Assert.Equal((200, "Kobo"), (ok.Response.StatusCode, signedIn.Device.Name));
        Assert.Equal(401, refused.Response.StatusCode);
        Assert.Contains("\"message\":\"Unknown username or wrong device password.", Body(refused));
    }

    [Fact]
    public async Task OtherEndpoints_AreLeftAlone()
    {
        DefaultHttpContext context = new DefaultHttpContext { RequestServices = _services };
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "app"));
        bool reached = false;

        await new DeviceAuthenticationMiddleware(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(context, _signIn);

        Assert.True(reached);
    }

    private async Task<(HttpContext, CurrentDevice)> Run(DeviceCredentials credentials, string authorization, params (string, string)[] headers)
    {
        DefaultHttpContext context = new DefaultHttpContext { RequestServices = _services };
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new DeviceProtocol(credentials)), "device"));
        if (authorization != null)
        {
            context.Request.Headers.Authorization = authorization;
        }
        foreach ((string name, string value) in headers)
        {
            context.Request.Headers[name] = value;
        }
        CurrentDevice signedIn = null;
        DeviceAuthenticationMiddleware middleware = new DeviceAuthenticationMiddleware(c =>
        {
            signedIn = c.Features.Get<CurrentDevice>();
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(context, _signIn);
        return (context, signedIn);
    }

    private static string Basic(string username, string password)
    {
        return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
    }

    private static string Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }
}
