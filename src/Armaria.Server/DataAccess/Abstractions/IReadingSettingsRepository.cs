using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface IReadingSettingsRepository
{
    // The device's saved settings, or null (it uses the defaults).
    ReadingSettingsData Get(long deviceId);

    // Inserts or replaces the device's row.
    void Save(ReadingSettingsData settings);
}
