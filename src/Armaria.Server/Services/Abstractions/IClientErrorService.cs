using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Errors the web app reports about itself (an uncaught error in someone's browser), written
// to the server's log: a phone or tablet shows nobody its console, and the log is where an
// admin looks.
public interface IClientErrorService
{
    ClientErrorStatus Report(UserData user, DeviceData device, ClientErrorReport report);
}
