using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface IDeviceRepository
{
    // Null when no device has this id.
    DeviceData Get(long id);

    // The user's app device with this install ID, or null.
    DeviceData GetAppDevice(long userId, string installId);

    // Inserts the device and returns its new id (also set on the passed object).
    // CreatedAt defaults to now when left at 0.
    long Add(DeviceData device);

    void UpdateLastUsed(long id, long lastUsedAt);

    // The user's e-readers (devices with a password), oldest first.
    List<DeviceData> ListEReaders(long userId);

    // Replaces one of the user's e-readers' password hash; false when the user has no
    // e-reader with this id.
    bool SetPasswordHash(long id, long userId, string passwordHash);

    // The user's devices, most recently used first (never used last), each saying whether it
    // has a session that's still good at `now` (an e-reader always counts as signed in: its
    // password works until it's replaced or the device removed).
    List<DeviceSummaryData> ListForUser(long userId, long now);

    // Renames one of the user's devices; false when the user has no device with this id.
    bool Rename(long id, long userId, string name);

    // Deletes one of the user's devices: its sessions and reading settings go with it, and
    // progress keeps its history with no device. False when the user has no such device.
    bool Delete(long id, long userId);
}
