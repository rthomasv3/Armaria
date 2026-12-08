using System;

namespace Armaria.Server.Services.Models;

// What library search looks in (the dialog's chips).
[Flags]
public enum SearchKinds
{
    None = 0,
    Books = 1,
    Authors = 2,
    Series = 4,
    All = Books | Authors | Series,
}
