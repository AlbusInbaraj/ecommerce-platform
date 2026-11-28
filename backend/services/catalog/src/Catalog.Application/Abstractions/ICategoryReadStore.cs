namespace Catalog.Application.Abstractions;

/// <summary>Read-side port (CQRS-lite): flat, untracked projections straight from the database.</summary>
public interface ICategoryReadStore
{
    Task<IReadOnlyList<CategoryRow>> GetActiveCategoriesAsync(CancellationToken cancellationToken);
}

public sealed record CategoryRow(Guid Id, Guid? ParentId, string Name, string Slug, int SortOrder);
