using BuildingBlocks.Infrastructure.Persistence;
using BuildingBlocks.Web;
using Catalog.Api.Endpoints.Products;
using Catalog.Application;
using Catalog.Infrastructure;
using Catalog.Infrastructure.Persistence;
using Catalog.Infrastructure.Persistence.Seeding;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults(tracing => tracing.AddNpgsql());
builder.AddApiDefaults(typeof(Catalog.Application.DependencyInjection).Assembly);

builder.Services
    .AddCatalogApplication()
    .AddCatalogInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseServiceDefaults();
app.MapApiDocs();

app.MapApiV1()
    .MapCategoryEndpoints();

// Local development and tests only. Shared environments run the migration bundle as a Job (DATABASE_DESIGN.md §6).
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigrateDatabaseAsync<CatalogDbContext>();
}

if (app.Configuration.GetValue<bool>("Database:SeedDevelopmentData"))
{
    await app.Services.SeedCatalogDevelopmentDataAsync();
}

await app.RunAsync();

/// <summary>Entry point; public so integration tests can use WebApplicationFactory.</summary>
public partial class Program;
