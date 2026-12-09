using System;

namespace Armaria.Server.DataAccess.Migrations;

// The database was migrated by a newer version of Armaria than this one, which doesn't know
// its schema and so must not run on it.
public sealed class DatabaseTooNewException : Exception
{
    public DatabaseTooNewException(int databaseVersion, int knownVersion)
        : base($"This database was last used by a newer version of Armaria (its schema is version {databaseVersion}; "
            + $"this version knows up to {knownVersion}). Start that version again, or restore the backup you made before upgrading.")
    {
        DatabaseVersion = databaseVersion;
        KnownVersion = knownVersion;
    }

    public int DatabaseVersion { get; }

    public int KnownVersion { get; }
}
