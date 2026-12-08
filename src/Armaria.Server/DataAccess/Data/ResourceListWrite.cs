namespace Armaria.Server.DataAccess.Data;

// Storing a client-reported resource list (MOBI/AZW3 sections).
public enum ResourceListWrite
{
    Saved,
    // The file already had exactly this list.
    Same,
    // The file already has a different list; it's kept.
    Different,
}
