using BuildingBlocks.Testing.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Catalog.Tests.Integration;

/// <summary>Runs the real Catalog API in memory against its own fresh PostgreSQL database.</summary>
public sealed class CatalogApiFactory(PostgresContainerFixture postgres) : WebApplicationFactory<Program>, IAsyncLifetime
{
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync("catalog");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Database:SeedDevelopmentData", "true");
    }
}
