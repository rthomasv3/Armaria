using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// The book reader's settings, per app device.
public interface IReadingSettingsService
{
    // The device's saved settings, or the defaults (UpdatedAt 0) when it has none.
    ReadingSettingsData Get(DeviceData device);

    // Replaces the device's whole set, stamped now.
    ReadingSettingsResult Save(DeviceData device, ReadingSettingsData settings);
}
