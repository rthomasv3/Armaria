using System;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Each app device keeps its own reading settings. No hint is sent on a change: only the
// device itself reads them.
public sealed class ReadingSettingsService : IReadingSettingsService
{
    private readonly IReadingSettingsRepository _settings;
    private readonly TimeProvider _time;

    public ReadingSettingsService(IReadingSettingsRepository settings, TimeProvider time)
    {
        _settings = settings;
        _time = time;
    }

    public ReadingSettingsData Get(DeviceData device)
    {
        return _settings.Get(device.Id) ?? ReadingSettingsRules.Defaults(device.Id);
    }

    public ReadingSettingsResult Save(DeviceData device, ReadingSettingsData settings)
    {
        ReadingSettingsResult result = new ReadingSettingsResult { Problem = ReadingSettingsRules.Problem(settings) };
        if (result.Problem == null)
        {
            settings.DeviceId = device.Id;
            settings.UpdatedAt = _time.GetUtcNow().ToUnixTimeMilliseconds();
            _settings.Save(settings);
            result.Settings = settings;
        }
        return result;
    }
}
