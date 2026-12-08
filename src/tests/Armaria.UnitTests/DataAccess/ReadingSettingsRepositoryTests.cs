using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class ReadingSettingsRepositoryTests
{
    [Fact]
    public void Get_NothingSaved_IsNull()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long device = AddDevice(db, "phone");

        Assert.Null(new ReadingSettingsRepository(db.ConnectionManager).Get(device));
    }

    [Fact]
    public void Save_ThenGet_RoundTripsEveryField()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long device = AddDevice(db, "phone");
        ReadingSettingsRepository repository = new ReadingSettingsRepository(db.ConnectionManager);

        repository.Save(new ReadingSettingsData
        {
            DeviceId = device, Theme = "sepia", Tint = 35, Font = "literata", Size = 120, Spacing = "loose", Margins = "wide",
            Align = "justify", Hyphenate = false, Layout = "scroll", Spreads = false, Animated = false, ShowTime = false,
            ShowPercent = true, ShowBar = false, PdfLayout = "scroll", PdfDarkPages = false,
            ComicDirection = "rtl", ComicLayout = "scroll", ComicShift = true, UpdatedAt = 1234,
        });
        ReadingSettingsData saved = repository.Get(device);

        Assert.Equal(device, saved.DeviceId);
        Assert.Equal("sepia", saved.Theme);
        Assert.Equal(35, saved.Tint);
        Assert.Equal("literata", saved.Font);
        Assert.Equal(120, saved.Size);
        Assert.Equal("loose", saved.Spacing);
        Assert.Equal("wide", saved.Margins);
        Assert.Equal("justify", saved.Align);
        Assert.False(saved.Hyphenate);
        Assert.Equal("scroll", saved.Layout);
        Assert.False(saved.Spreads);
        Assert.False(saved.Animated);
        Assert.False(saved.ShowTime);
        Assert.True(saved.ShowPercent);
        Assert.False(saved.ShowBar);
        Assert.Equal("scroll", saved.PdfLayout);
        Assert.False(saved.PdfDarkPages);
        Assert.Equal(("rtl", "scroll", true), (saved.ComicDirection, saved.ComicLayout, saved.ComicShift));
        Assert.Equal(1234, saved.UpdatedAt);
    }

    [Fact]
    public void Save_Again_ReplacesTheRow_AndANullThemeStaysNull()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long device = AddDevice(db, "phone");
        ReadingSettingsRepository repository = new ReadingSettingsRepository(db.ConnectionManager);
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(device);
        settings.Theme = "black";
        settings.UpdatedAt = 1;
        repository.Save(settings);

        settings.Theme = null;
        settings.Size = 150;
        settings.UpdatedAt = 2;
        repository.Save(settings);
        ReadingSettingsData saved = repository.Get(device);

        Assert.Null(saved.Theme);
        Assert.Equal(150, saved.Size);
        Assert.Equal(2, saved.UpdatedAt);
    }

    [Fact]
    public void EachDevice_HasItsOwn()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long phone = AddDevice(db, "phone");
        long tablet = AddDevice(db, "tablet");
        ReadingSettingsRepository repository = new ReadingSettingsRepository(db.ConnectionManager);
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(phone);
        settings.Size = 90;
        repository.Save(settings);

        Assert.Equal(90, repository.Get(phone).Size);
        Assert.Null(repository.Get(tablet));
    }

    [Fact]
    public void RemovingTheDevice_RemovesItsSettings()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long device = AddDevice(db, "phone");
        ReadingSettingsRepository repository = new ReadingSettingsRepository(db.ConnectionManager);
        repository.Save(ReadingSettingsRules.Defaults(device));

        using (SqliteConnection connection = db.ConnectionManager.CreateConnection())
        using (SqliteCommand delete = connection.CreateCommand())
        {
            delete.CommandText = "DELETE FROM device WHERE id = @id";
            delete.Parameters.AddWithValue("@id", device);
            delete.ExecuteNonQuery();
        }

        Assert.Null(repository.Get(device));
    }

    [Fact]
    public void TheSchema_RefusesValuesOutsideItsChecks()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long device = AddDevice(db, "phone");
        ReadingSettingsData settings = ReadingSettingsRules.Defaults(device);
        settings.Spacing = "huge";

        Assert.Throws<SqliteException>(() => new ReadingSettingsRepository(db.ConnectionManager).Save(settings));
    }

    private static long AddDevice(InMemoryDatabase db, string installId)
    {
        UserRepository users = new UserRepository(db.ConnectionManager);
        long userId = users.GetByUsername("a")?.Id ?? users.AddFirstAdmin(new UserData { Username = "a", PasswordHash = "h" });
        return new DeviceRepository(db.ConnectionManager).Add(new DeviceData
        {
            UserId = userId, Name = installId, Type = DeviceType.App, InstallId = installId,
        });
    }
}
