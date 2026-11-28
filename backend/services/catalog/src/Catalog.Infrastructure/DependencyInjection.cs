using BuildingBlocks.Infrastructure.Persistence;
using Catalog.Application.Abstractions;
using Catalog.Infrastructure.Persistence;
using Catalog.Infrastructure.Persistence.Queries;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceDbContext<CatalogDbContext>(configuration, CatalogDbContext.ProductsSchema);
        services.AddScoped<ICategoryReadStore, CategoryReadStore>();

        services.AddHealthChecks()
            .AddNpgSql(configuration.GetConnectionString("Default")!, name: "postgres", tags: ["ready"]);

        return services;
    }
}
