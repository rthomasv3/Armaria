using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// What the comic reader fetches once on open.
public sealed class ComicPagesData
{
    // Book, else series edition; null = use the device setting.
    public ReadingDirection? ReadingDirection { get; set; }
    public List<ComicPageData> Pages { get; set; }
}
