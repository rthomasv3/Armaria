namespace Armaria.Server.Services.Models;

public enum MetadataStatus
{
    Success,
    // No such book or edition, or none the user can see.
    NotFound,
    // Missing, or over 500 characters.
    InvalidTitle,
    // A subtitle, sort title, publisher or language over its limit, or a description over
    // 100,000 characters.
    TextTooLong,
    // A person, series, genre or tag name that's empty or over 200 characters.
    InvalidName,
    // A role that isn't a three-letter relator code.
    InvalidRole,
    // A negative or non-finite series position.
    InvalidPosition,
    InvalidYear,
    InvalidPageCount,
    InvalidIsbn,
    // A comic's volume or chapter number that's negative, not finite or over 100,000.
    InvalidNumber,
    // A comic reading direction other than ltr, rtl or vertical.
    InvalidDirection,
}
