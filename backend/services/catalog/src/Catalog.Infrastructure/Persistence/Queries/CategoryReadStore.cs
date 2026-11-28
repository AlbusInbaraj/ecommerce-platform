using Catalog.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure.Persistence.Queries;

internal sealed class CategoryReadStore(CatalogDbContext db) : ICategoryReadStore
{
    public async Task<IReadOnlyList<CategoryRow>> GetActiveCategoriesAsync(CancellationToken cancellationToken) =>
        await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .Select(c => new CategoryRow(c.Id, c.ParentId, c.Name, c.Slug.Value, c.SortOrder))
            .ToListAsync(cancellationToken);
}
