using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeUserRepository : IUserRepository
{
    public List<UserData> Users { get; } = new List<UserData>();

    public UserData Get(long id)
    {
        return Users.Find(u => u.Id == id);
    }

    public UserData GetByUsername(string username)
    {
        return Users.Find(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
    }

    public bool AnyAdmin()
    {
        return Users.Exists(u => u.Role == UserRole.Admin);
    }

    public long AddFirstAdmin(UserData user)
    {
        long id = 0;
        if (!AnyAdmin())
        {
            id = Add(user);
            user.Role = UserRole.Admin;
        }
        return id;
    }

    public void UpdatePasswordHash(long id, string passwordHash)
    {
        Get(id).PasswordHash = passwordHash;
    }

    public List<UserSummaryData> List()
    {
        List<UserData> sorted = new List<UserData>(Users);
        sorted.Sort((a, b) => string.Compare(a.Username, b.Username, StringComparison.OrdinalIgnoreCase));
        return sorted.ConvertAll(Summary);
    }

    public UserSummaryData GetSummary(long id)
    {
        UserData user = Get(id);
        return user == null ? null : Summary(user);
    }

    public bool Update(long id, string username, UserRole role, bool canUpload)
    {
        UserData user = Get(id);
        bool updated = user != null && (role == UserRole.Admin || user.Role == UserRole.User || OtherAdmin(id));
        if (updated)
        {
            user.Username = username;
            user.Role = role;
            user.CanUpload = canUpload;
        }
        return updated;
    }

    public bool Delete(long id)
    {
        UserData user = Get(id);
        bool deleted = user != null && (user.Role == UserRole.User || OtherAdmin(id));
        if (deleted)
        {
            Users.Remove(user);
        }
        return deleted;
    }

    private bool OtherAdmin(long id)
    {
        return Users.Exists(u => u.Role == UserRole.Admin && u.Id != id);
    }

    private static UserSummaryData Summary(UserData user)
    {
        return new UserSummaryData
        {
            Id = user.Id,
            Username = user.Username,
            Role = user.Role,
            CanUpload = user.CanUpload,
            CreatedAt = user.CreatedAt,
        };
    }

    public long Add(UserData user)
    {
        user.Id = Users.Count == 0 ? 1 : Users[^1].Id + 1;
        Users.Add(user);
        return user.Id;
    }
}
