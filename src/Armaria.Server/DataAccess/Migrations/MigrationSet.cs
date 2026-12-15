using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Migrations;

public static class MigrationSet
{
    // Every migration, in any order (the migrator sorts by version).
    public static IReadOnlyList<IMigration> All()
    {
        return new IMigration[]
        {
            new Db001_CoreSchema(),
            new Db002_Uploads(),
            new Db003_NoPrivateEditions(),
            new Db004_LibraryAccess(),
            new Db005_IdsNeverReused(),
        };
    }
}
