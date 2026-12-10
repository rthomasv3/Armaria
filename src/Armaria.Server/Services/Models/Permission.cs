namespace Armaria.Server.Services.Models;

// Things a user may or may not be allowed to do. Checked in one place
// (IPermissionService), so per-user flags can come later without touching endpoints.
public enum Permission
{
    // Create, edit and delete libraries; start scans.
    ManageLibraries,

    // Edit book and edition metadata (of books the user can see). Everyone in v1.
    EditMetadata,

    // Read the server's log files (they show usernames, IPs and private books' paths).
    ViewLogs,

    // Add, rename, change the role of, reset the password of and delete other users.
    ManageUsers,

    // Be told that a newer release of Armaria is out.
    ViewUpdates,

    // Add a book or comic file to a library from the app. Admins, and users an admin has
    // switched it on for.
    Upload,
}
