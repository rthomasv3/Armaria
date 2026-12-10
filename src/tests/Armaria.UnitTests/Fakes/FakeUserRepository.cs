using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeUserRepository : IUserRepository
{
    public List<UserData> Users { get; } = new List<UserData>();
    // The libraries ticked for each user, by user id.
    public Dictionary<long, List<long>> Libraries { get; } = new Dictionary<long, List<long>>();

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

    public bool Update(long id, string username, UserRole role, bool canUpload, bool allLibraries, List<long> libraryIds = null)
    {
        UserData user = Get(id);
        bool updated = user != null && (role == UserRole.Admin || user.Role == UserRole.User || OtherAdmin(id));
        if (updated)
        {
            user.Username = username;
            user.Role = role;
            user.CanUpload = canUpload;
            user.AllLibraries = allLibraries;
            if (libraryIds != null)
            {
                Libraries[id] = new List<long>(new HashSet<long>(libraryIds));
            }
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

    private UserSummaryData Summary(UserData user)
    {
        UserSummaryData summary = new UserSummaryData
        {
            Id = user.Id,
            Username = user.Username,
            Role = user.Role,
            CanUpload = user.CanUpload,
            AllLibraries = user.AllLibraries,
            CreatedAt = user.CreatedAt,
        };
        if (Libraries.TryGetValue(user.Id, out List<long> libraryIds))
        {
            summary.LibraryIds.AddRange(libraryIds);
            summary.LibraryIds.Sort();
        }
        return summary;
    }

    public long Add(UserData user, List<long> libraryIds = null)
    {
        user.Id = Users.Count == 0 ? 1 : Users[^1].Id + 1;
        Users.Add(user);
        if (libraryIds != null)
        {
            Libraries[user.Id] = new List<long>(new HashSet<long>(libraryIds));
        }
        return user.Id;
    }
}
