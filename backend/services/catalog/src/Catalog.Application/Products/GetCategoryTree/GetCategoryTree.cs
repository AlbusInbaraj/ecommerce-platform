using BuildingBlocks.Core.Application;
using BuildingBlocks.Core.Results;
using Catalog.Application.Abstractions;

namespace Catalog.Application.Products.GetCategoryTree;

/// <summary>Returns the active category tree for storefront navigation.</summary>
public sealed record GetCategoryTreeQuery : IQuery<IReadOnlyList<CategoryNodeResponse>>;

public sealed record CategoryNodeResponse(Guid Id, string Name, string Slug, IReadOnlyList<CategoryNodeResponse> Children);

public sealed class GetCategoryTreeHandler(ICategoryReadStore store)
    : IQueryHandler<GetCategoryTreeQuery, IReadOnlyList<CategoryNodeResponse>>
{
    public async Task<Result<IReadOnlyList<CategoryNodeResponse>>> HandleAsync(
        GetCategoryTreeQuery query, CancellationToken cancellationToken)
    {
        var rows = await store.GetActiveCategoriesAsync(cancellationToken);
        var byParent = rows.ToLookup(r => r.ParentId);

        IReadOnlyList<CategoryNodeResponse> Build(Guid? parentId) =>
            byParent[parentId]
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Name, StringComparer.Ordinal)
                .Select(r => new CategoryNodeResponse(r.Id, r.Name, r.Slug, Build(r.Id)))
                .ToList();

        // Children of inactive parents are not reachable from the roots, so they are hidden automatically.
        return Result.Success(Build(null));
    }
}
