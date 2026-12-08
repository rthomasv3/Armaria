using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Devices;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// A user's own devices. Removing one deletes its row (its sessions and reading settings
// cascade; progress keeps its history as a removed device) and closes its live
// connections, so the app on it signs out at once. E-readers have a device password,
// shown only when it's made; every change to one drops its remembered sign-ins.
public sealed class DeviceService : IDeviceService
{
    private readonly IDeviceRepository _devices;
    private readonly ILiveHints _hints;
    private readonly TimeProvider _time;
    private readonly IPasswordHasher _hasher;
    private readonly IDeviceSignInService _signIn;

    public DeviceService(IDeviceRepository devices, ILiveHints hints, TimeProvider time, IPasswordHasher hasher, IDeviceSignInService signIn)
    {
        _devices = devices;
        _hints = hints;
        _time = time;
        _hasher = hasher;
        _signIn = signIn;
    }

    public List<DeviceSummaryData> ListDevices(UserData user)
    {
        return _devices.ListForUser(user.Id, _time.GetUtcNow().ToUnixTimeMilliseconds());
    }

    public DeviceStatus RenameDevice(UserData user, long id, string name)
    {
        DeviceStatus status;
        string normalized = AccountRules.NormalizeChosenDeviceName(name);
        if (normalized == null)
        {
            status = DeviceStatus.InvalidName;
        }
        else
        {
            status = _devices.Rename(id, user.Id, normalized) ? DeviceStatus.Success : DeviceStatus.NotFound;
            if (status == DeviceStatus.Success)
            {
                _signIn.ForgetDevice(id);
            }
        }
        return status;
    }

    public DeviceStatus RemoveDevice(UserData user, long id, out string name)
    {
        DeviceStatus status = DeviceStatus.NotFound;
        DeviceData device = _devices.Get(id);
        name = device?.UserId == user.Id ? device.Name : null;
        if (name != null && _devices.Delete(id, user.Id))
        {
            _signIn.ForgetDevice(id);
            _hints.DeviceRemoved(id);
            status = DeviceStatus.Success;
        }
        return status;
    }

    public DeviceStatus AddEReader(UserData user, string name, out DeviceData device, out string password)
    {
        DeviceStatus status = DeviceStatus.InvalidName;
        device = null;
        password = null;
        string normalized = AccountRules.NormalizeChosenDeviceName(name);
        if (normalized != null)
        {
            password = DevicePasswords.Generate();
            device = new DeviceData
            {
                UserId = user.Id,
                Name = normalized,
                Type = DeviceType.EReader,
                PasswordHash = _hasher.Hash(DevicePasswords.Key(password)),
                CreatedAt = _time.GetUtcNow().ToUnixTimeMilliseconds(),
            };
            _devices.Add(device);
            status = DeviceStatus.Success;
        }
        return status;
    }

    public DeviceStatus NewPassword(UserData user, long id, out DeviceData device, out string password)
    {
        DeviceStatus status = DeviceStatus.NotFound;
        password = null;
        device = _devices.Get(id);
        if (device?.UserId != user.Id)
        {
            device = null;
        }
        else if (device.Type != DeviceType.EReader)
        {
            status = DeviceStatus.NotAnEReader;
        }
        else
        {
            password = DevicePasswords.Generate();
            device.PasswordHash = _hasher.Hash(DevicePasswords.Key(password));
            if (_devices.SetPasswordHash(id, user.Id, device.PasswordHash))
            {
                _signIn.ForgetDevice(id);
                status = DeviceStatus.Success;
            }
            else
            {
                password = null;
            }
        }
        return status;
    }
}
