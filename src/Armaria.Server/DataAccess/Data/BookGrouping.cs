namespace Armaria.Server.DataAccess.Data;

public enum BookGrouping
{
    None,
    // Series of the same name in different libraries form one group.
    Series,
    Author,
    Genre,
}
