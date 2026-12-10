using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

public interface IUserRepository
{
    // Null when no user has this id.
    UserData Get(long id);

    // Case-insensitive. Null when no user has this name.
    UserData GetByUsername(string username);

    bool AnyAdmin();

    // Inserts the user only if no admin exists yet, in one statement, so two setup
    // requests racing each other can't both create one. Returns the new id (also set
    // on the passed object), or 0 when an admin already exists.
    // CreatedAt defaults to now when left at 0.
    long AddFirstAdmin(UserData user);

    // Inserts a user with any role and returns the new id (also set on the passed object),
    // with these libraries ticked for them (null: none). CreatedAt defaults to now when left
    // at 0. Throws on a duplicate username, or a library that doesn't exist.
    long Add(UserData user, List<long> libraryIds = null);

    void UpdatePasswordHash(long id, string passwordHash);

    // Every user, by username (ignoring case), with when they were last active.
    List<UserSummaryData> List();

    // One user as List gives them; null when there's no such user.
    UserSummaryData GetSummary(long id);

    // Renames the user and sets their role, whether they may upload and which libraries they
    // see: every one (allLibraries), or the ones ticked (libraryIds replaces the ticks; null
    // leaves them as they are). Returns false (and changes nothing) when no user has this id,
    // or when it would demote the last admin: checked in the same statement, so two admins
    // demoting each other at once can't leave none. Throws on a duplicate username, or a
    // library that doesn't exist.
    bool Update(long id, string username, UserRole role, bool canUpload, bool allLibraries, List<long> libraryIds = null);

    // Deletes the user (their sessions, devices, progress, bookmarks and settings cascade).
    // Returns false when no user has this id, or when it's the last admin (same statement).
    bool Delete(long id);
}
