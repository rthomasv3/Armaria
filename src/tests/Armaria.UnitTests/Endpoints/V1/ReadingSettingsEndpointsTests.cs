using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Endpoints.V1;

public sealed class ReadingSettingsEndpointsTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly ReadingSettingsService _service;
    private readonly CurrentSession _current;

    public ReadingSettingsEndpointsTests()
    {
        _service = new ReadingSettingsService(new ReadingSettingsRepository(_db.ConnectionManager), new FakeTimeProvider());
        long userId = new UserRepository(_db.ConnectionManager).AddFirstAdmin(new UserData { Username = "a", PasswordHash = "h" });
        DeviceData device = new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "phone" };
        device.Id = new DeviceRepository(_db.ConnectionManager).Add(device);
        Armaria.Server.Services.Models.AuthenticatedSession session = SessionFixtures.Admin();
        session.Device = device;
        _current = new CurrentSession(session);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void GetSettings_NothingSaved_IsTheDefaults_WithNoSaveTime()
    {
        Ok<ReadingSettingsResponse> ok = Assert.IsType<Ok<ReadingSettingsResponse>>(ReadingSettingsEndpoints.GetSettings(_service, _current));

        Assert.Null(ok.Value.Theme);
        Assert.Equal("source-serif", ok.Value.Font);
        Assert.Equal(100, ok.Value.Size);
        Assert.Null(ok.Value.UpdatedAt);
    }

    [Fact]
    public void SaveSettings_ReplacesTheSet_AndReturnsIt()
    {
        ReadingSettingsRequest request = Request();
        request.Theme = "black";
        request.Layout = "scroll";

        Ok<ReadingSettingsResponse> ok = Assert.IsType<Ok<ReadingSettingsResponse>>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));

        Assert.Equal("black", ok.Value.Theme);
        Assert.Equal("scroll", ok.Value.Layout);
        Assert.NotNull(ok.Value.UpdatedAt);
        Ok<ReadingSettingsResponse> again = Assert.IsType<Ok<ReadingSettingsResponse>>(ReadingSettingsEndpoints.GetSettings(_service, _current));
        Assert.Equal("black", again.Value.Theme);
    }

    [Fact]
    public void SaveSettings_ASettingLeftOut_Is400()
    {
        ReadingSettingsRequest request = Request();
        request.ShowBar = null;

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal("invalid-settings", problem.ProblemDetails.Extensions["code"]);
        Assert.Contains("showBar", problem.ProblemDetails.Detail);
    }

    [Fact]
    public void SaveSettings_PdfsOwnLayout_IsSavedApart_AndChecked()
    {
        ReadingSettingsRequest request = Request();
        request.PdfLayout = "scroll";
        request.PdfDarkPages = false;

        Ok<ReadingSettingsResponse> ok = Assert.IsType<Ok<ReadingSettingsResponse>>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));

        Assert.Equal(("pages", "scroll", false), (ok.Value.Layout, ok.Value.PdfLayout, ok.Value.PdfDarkPages));
        request.PdfLayout = "spread";
        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));
        Assert.Contains("pdfLayout", problem.ProblemDetails.Detail);
        request.PdfLayout = "pages";
        request.PdfDarkPages = null;
        problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));
        Assert.Contains("pdfDarkPages", problem.ProblemDetails.Detail);
    }

    [Fact]
    public void SaveSettings_ComicsOwnSettings_AreSavedApart_AndChecked()
    {
        ReadingSettingsRequest request = Request();
        request.ComicDirection = "rtl";
        request.ComicLayout = "scroll";
        request.ComicShift = true;

        Ok<ReadingSettingsResponse> ok = Assert.IsType<Ok<ReadingSettingsResponse>>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));

        Assert.Equal(("pages", "rtl", "scroll", true), (ok.Value.Layout, ok.Value.ComicDirection, ok.Value.ComicLayout, ok.Value.ComicShift));
        request.ComicDirection = "vertical";
        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));
        Assert.Contains("comicDirection", problem.ProblemDetails.Detail);
        request.ComicDirection = "ltr";
        request.ComicShift = null;
        problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));
        Assert.Contains("comicShift", problem.ProblemDetails.Detail);
    }

    [Fact]
    public void SaveSettings_AnUnknownFont_Is400()
    {
        ReadingSettingsRequest request = Request();
        request.Font = "papyrus";

        ProblemHttpResult problem = Assert.IsType<ProblemHttpResult>(ReadingSettingsEndpoints.SaveSettings(request, _service, _current));

        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Contains("font", problem.ProblemDetails.Detail);
    }

    private static ReadingSettingsRequest Request()
    {
        return new ReadingSettingsRequest
        {
            Theme = null, Tint = 0, Font = "source-serif", Size = 100, Spacing = "normal", Margins = "normal", Align = "left",
            Hyphenate = true, Layout = "pages", Spreads = true, Animated = true, ShowTime = true, ShowPercent = true, ShowBar = true,
            PdfLayout = "pages", PdfDarkPages = true, ComicDirection = "ltr", ComicLayout = "pages", ComicShift = false,
        };
    }
}
