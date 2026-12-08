using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeDeviceRepository : IDeviceRepository
{
    public List<DeviceData> Devices { get; } = new List<DeviceData>();

    public DeviceData Get(long id)
    {
        return Devices.Find(d => d.Id == id);
    }

    public DeviceData GetAppDevice(long userId, string installId)
    {
        return Devices.Find(d => d.UserId == userId && d.InstallId == installId && d.Type == DeviceType.App);
    }

    public long Add(DeviceData device)
    {
        device.Id = Devices.Count + 1;
        Devices.Add(device);
        return device.Id;
    }

    public void UpdateLastUsed(long id, long lastUsedAt)
    {
        Get(id).LastUsedAt = lastUsedAt;
    }

    public List<DeviceData> ListEReaders(long userId)
    {
        return Devices.FindAll(d => d.UserId == userId && d.Type == DeviceType.EReader && d.PasswordHash != null);
    }

    public bool SetPasswordHash(long id, long userId, string passwordHash)
    {
        DeviceData device = Devices.Find(d => d.Id == id && d.UserId == userId && d.Type == DeviceType.EReader);
        if (device != null)
        {
            device.PasswordHash = passwordHash;
        }
        return device != null;
    }

    public List<DeviceSummaryData> ListForUser(long userId, long now)
    {
        return Devices.FindAll(d => d.UserId == userId).ConvertAll(d => new DeviceSummaryData
        {
            Id = d.Id, Name = d.Name, Type = d.Type, CreatedAt = d.CreatedAt, LastUsedAt = d.LastUsedAt,
        });
    }

    public bool Rename(long id, long userId, string name)
    {
        DeviceData device = Devices.Find(d => d.Id == id && d.UserId == userId);
        if (device != null)
        {
            device.Name = name;
        }
        return device != null;
    }

    public bool Delete(long id, long userId)
    {
        return Devices.RemoveAll(d => d.Id == id && d.UserId == userId) == 1;
    }
}
