namespace Armaria.Server.DataAccess.Data;

// Where one of an edition's files is on disk, for reading its embedded cover.
public sealed class EditionFileData
{
    public string LibraryRoot { get; set; }
    public string RelativePath { get; set; }
    public FileFormat Format { get; set; }
    public bool Missing { get; set; }
}
