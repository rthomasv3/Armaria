using System;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Migrations;

namespace Armaria.UnitTests.DataAccess;

// A fresh, fully migrated in-memory SQLite database per test - no disk involved.
public sealed class InMemoryDatabase : IDisposable
{
    public ConnectionManager ConnectionManager { get; }

    public InMemoryDatabase()
    {
        ConnectionManager = new ConnectionManager();
        ConnectionManager.OpenInMemory($"unit-{Guid.NewGuid():N}", MigrationSet.All());
    }

    public void Dispose()
    {
        ConnectionManager.Close();
    }
}
