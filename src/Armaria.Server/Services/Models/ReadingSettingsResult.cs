using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class ReadingSettingsResult
{
    // What's wrong with the settings sent (ReadingSettingsRules.Problem), or null when saved.
    public string Problem { get; set; }
    // The saved settings. Null when there's a problem.
    public ReadingSettingsData Settings { get; set; }
}
