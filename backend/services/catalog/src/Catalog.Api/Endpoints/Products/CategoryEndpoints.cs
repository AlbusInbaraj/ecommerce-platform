using BuildingBlocks.Core.Application;
using BuildingBlocks.Web.Errors;
using Catalog.Application.Products.GetCategoryTree;

namespace Catalog.Api.Endpoints.Products;

internal static class CategoryEndpoints
{
    public static RouteGroupBuilder MapCategoryEndpoints(this RouteGroupBuilder api)
    {
        var categories = api.MapGroup("/categories").WithTags("Categories");

        categories.MapGet("/", async (
                IQueryHandler<GetCategoryTreeQuery, IReadOnlyList<CategoryNodeResponse>> handler,
                HttpContext http,
                CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new GetCategoryTreeQuery(), ct);
                http.Response.Headers.CacheControl = "public, max-age=60";
                return result.ToHttpResult(Results.Ok);
            })
            .AllowAnonymous()
            .WithName("GetCategoryTree")
            .WithSummary("Active category tree for storefront navigation")
            .Produces<IReadOnlyList<CategoryNodeResponse>>();

        return api;
    }
}
