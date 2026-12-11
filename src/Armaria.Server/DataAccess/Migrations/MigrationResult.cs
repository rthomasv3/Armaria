namespace Armaria.Server.DataAccess.Migrations;

// What a run of the migrations did to a database's schema.
public sealed class MigrationResult
{
    public MigrationResult(int foundVersion, int reachedVersion)
    {
        FoundVersion = foundVersion;
        ReachedVersion = reachedVersion;
    }

    // The version the database was at; 0 for a new one, which has no schema yet.
    public int FoundVersion { get; }
    // The version it's at now.
    public int ReachedVersion { get; }
    // The schema was built from nothing.
    public bool Created => FoundVersion == 0;

    // The line for the log; null when nothing changed, as on an ordinary start.
    public string Summary()
    {
        string summary = null;
        if (Created)
        {
            summary = $"Database created at schema version {ReachedVersion}.";
        }
        else if (ReachedVersion != FoundVersion)
        {
            summary = $"Database upgraded from schema version {FoundVersion} to {ReachedVersion}.";
        }
        return summary;
    }
}
