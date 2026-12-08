namespace Armaria.Server.Services.Models;

public enum CoverSize
{
    // At most 1600 px tall: "view cover", the cover picker.
    Full,
    // 600 px wide: book pages (sharp on 2× screens).
    Medium,
    // 300 px wide: grids and OPDS thumbnails.
    Small,
}
