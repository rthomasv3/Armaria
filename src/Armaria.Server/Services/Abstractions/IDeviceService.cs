using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// A user's own devices (Settings -> Devices). Only ever the signed-in user's: anyone else's
// is NotFound.
public interface IDeviceService
{
    List<DeviceSummaryData> ListDevices(UserData user);

    DeviceStatus RenameDevice(UserData user, long id, string name);

    // Signs the device out and forgets it, with its reading settings (an e-reader's password
    // stops working at once). name: what it was called.
    DeviceStatus RemoveDevice(UserData user, long id, out string name);

    // A new e-reader with a fresh device password, which is returned only now.
    DeviceStatus AddEReader(UserData user, string name, out DeviceData device, out string password);

    // A fresh password for one of the user's e-readers; the old one stops working at once.
    DeviceStatus NewPassword(UserData user, long id, out DeviceData device, out string password);
}
