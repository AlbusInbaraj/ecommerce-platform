using BuildingBlocks.Core.Application;
using Catalog.Application.Products.GetCategoryTree;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogApplication(this IServiceCollection services)
    {
        services.AddScoped<IQueryHandler<GetCategoryTreeQuery, IReadOnlyList<CategoryNodeResponse>>, GetCategoryTreeHandler>();
        return services;
    }
}
