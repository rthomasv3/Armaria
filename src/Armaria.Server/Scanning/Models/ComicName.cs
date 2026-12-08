using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Scanning.Models;

// Where one comic file belongs, read from its path by the Comics naming convention.
public sealed class ComicName
{
    // Why the path doesn't follow the convention; null when it does. The other properties are
    // unset when it's set.
    public string Problem { get; set; }

    public string Series { get; set; }
    // "Standard" unless a subfolder of the series folder names another.
    public string SeriesEdition { get; set; }
    // The volume (or issue) number; 0 and decimals allowed.
    public double? VolumeNumber { get; set; }
    // Set exactly when VolumeNumber is.
    public VolumeKind? VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
    // The volume-level edition: "Standard" unless the file name ends in " - Name".
    public string Edition { get; set; }
    // The file name without its extension or edition suffix: only a hint, used when the file
    // has no title of its own.
    public string TitleHint { get; set; }

    // No number anywhere: the book goes in the series' Specials group.
    public bool IsSpecial => VolumeNumber == null && ChapterNumber == null;
}
