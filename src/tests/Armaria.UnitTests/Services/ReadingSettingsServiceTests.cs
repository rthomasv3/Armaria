using System;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// The service over the real repository on in-memory SQLite.
public sealed class ReadingSettingsServiceTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly ReadingSettingsService _service;
    private readonly DeviceData _phone;
    private readonly DeviceData _tablet;

    public ReadingSettingsServiceTests()
    {
        _service = new ReadingSettingsService(new ReadingSettingsRepository(_db.ConnectionManager), _time);
        long userId = new UserRepository(_db.ConnectionManager).AddFirstAdmin(new UserData { Username = "a", PasswordHash = "h" });
        DeviceRepository devices = new DeviceRepository(_db.ConnectionManager);
        _phone = new DeviceData { UserId = userId, Name = "Phone", Type = DeviceType.App, InstallId = "phone" };
        _phone.Id = devices.Add(_phone);
        _tablet = new DeviceData { UserId = userId, Name = "Tablet", Type = DeviceType.App, InstallId = "tablet" };
        _tablet.Id = devices.Add(_tablet);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Get_NothingSaved_IsTheDefaults_FollowingTheAppsTheme()
    {
        ReadingSettingsData settings = _service.Get(_phone);

        Assert.Equal(_phone.Id, settings.DeviceId);
        Assert.Null(settings.Theme);
        Assert.Equal(0, settings.Tint);
        Assert.Equal("source-serif", settings.Font);
        Assert.Equal(100, settings.Size);
        Assert.Equal("normal", settings.Spacing);
        Assert.Equal("normal", settings.Margins);
        Assert.Equal("left", settings.Align);
        Assert.True(settings.Hyphenate);
        Assert.Equal("pages", settings.Layout);
        Assert.True(settings.Spreads);
        Assert.True(settings.Animated);
        Assert.True(settings.ShowTime && settings.ShowPercent && settings.ShowBar);
        Assert.Equal("pages", settings.PdfLayout);
        Assert.True(settings.PdfDarkPages);
        Assert.Equal(("ltr", "pages", false), (settings.ComicDirection, settings.ComicLayout, settings.ComicShift));
        Assert.Equal(0, settings.UpdatedAt);
    }

    [Fact]
    public void Save_StampsNowOnThisDevice_AndOnlyThisOne()
    {
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(0);
        settings.Theme = "sepia";
        settings.Font = "opendyslexic";

        ReadingSettingsResult result = _service.Save(_phone, settings);

        Assert.Null(result.Problem);
        ReadingSettingsData saved = _service.Get(_phone);
        Assert.Equal("sepia", saved.Theme);
        Assert.Equal("opendyslexic", saved.Font);
        Assert.Equal(_time.NowMs, saved.UpdatedAt);
        Assert.Null(_service.Get(_tablet).Theme);
        Assert.Equal(0, _service.Get(_tablet).UpdatedAt);
    }

    [Theory]
    [InlineData("theme", "beige")]
    [InlineData("tint", "-1")]
    [InlineData("tint", "101")]
    [InlineData("font", "comic-sans")]
    [InlineData("font", "")]
    [InlineData("size", "60")]
    [InlineData("size", "210")]
    [InlineData("spacing", "double")]
    [InlineData("margins", "none")]
    [InlineData("align", "center")]
    [InlineData("layout", "spread")]
    [InlineData("comicDirection", "vertical")]
    [InlineData("comicDirection", null)]
    [InlineData("comicLayout", "single")]
    public void Save_AValueOutOfRange_IsAProblem_AndNothingIsSaved(string setting, string value)
    {
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(0);
        switch (setting)
        {
            case "theme": settings.Theme = value; break;
            case "tint": settings.Tint = int.Parse(value); break;
            case "font": settings.Font = value; break;
            case "size": settings.Size = int.Parse(value); break;
            case "spacing": settings.Spacing = value; break;
            case "margins": settings.Margins = value; break;
            case "align": settings.Align = value; break;
            case "comicDirection": settings.ComicDirection = value; break;
            case "comicLayout": settings.ComicLayout = value; break;
            default: settings.Layout = value; break;
        }

        ReadingSettingsResult result = _service.Save(_phone, settings);

        Assert.StartsWith(setting, result.Problem);
        Assert.Null(result.Settings);
        Assert.Equal(0, _service.Get(_phone).UpdatedAt);
    }

    [Fact]
    public void Save_TheEdgesOfEachRange_AreFine()
    {
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(0);
        settings.Tint = 100;
        settings.Size = 70;
        settings.Font = "book";
        settings.Align = "book";

        Assert.Null(_service.Save(_phone, settings).Problem);
        settings.Tint = 0;
        settings.Size = 200;
        Assert.Null(_service.Save(_phone, settings).Problem);
    }
}
