namespace Armaria.Server.DataAccess.Data;

// The book.reading_direction and series_edition.reading_direction columns ('ltr', 'rtl',
// 'vertical'). The reader uses the book's, else the series edition's, else the device's comic
// setting. Vertical marks a webtoon: it always scrolls, and is only ever set by hand.
public enum ReadingDirection
{
    LeftToRight,
    RightToLeft,
    Vertical,
}
