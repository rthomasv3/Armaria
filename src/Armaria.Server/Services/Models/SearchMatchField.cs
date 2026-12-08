namespace Armaria.Server.Services.Models;

// Which of a result's texts holds the match: a book's title or subtitle, an author's or
// series' name, or an author's sort name ("Sanderson, Brandon").
public enum SearchMatchField
{
    Name,
    Subtitle,
    SortName,
}
