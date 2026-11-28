using BuildingBlocks.Core.Domain;
using BuildingBlocks.Core.Results;
using Catalog.Domain.Common;

namespace Catalog.Domain.Products;

/// <summary>A node in the category tree (max depth 3). Part of the Products module.</summary>
public sealed class Category : AggregateRoot<Guid>, IAuditable
{
    public const int MaxDepth = 3;
    public const int NameMaxLength = 100;

    private Category(Guid id, string name, Slug slug, Guid? parentId, int depth, int sortOrder)
        : base(id)
    {
        Name = name;
        Slug = slug;
        ParentId = parentId;
        Depth = depth;
        SortOrder = sortOrder;
        IsActive = true;
    }

    public string Name { get; private set; }

    public Slug Slug { get; private set; }

    public Guid? ParentId { get; private set; }

    /// <summary>1 for top-level categories.</summary>
    public int Depth { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Category> CreateRoot(string name, Slug slug, int sortOrder = 0) =>
        IsValidName(name)
            ? new Category(Guid.CreateVersion7(), name.Trim(), slug, parentId: null, depth: 1, sortOrder)
            : CatalogErrors.InvalidCategoryName;

    public static Result<Category> CreateChild(Category parent, string name, Slug slug, int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(parent);

        if (!IsValidName(name))
        {
            return CatalogErrors.InvalidCategoryName;
        }

        if (!parent.IsActive)
        {
            return CatalogErrors.CategoryInactive;
        }

        if (parent.Depth >= MaxDepth)
        {
            return CatalogErrors.CategoryTooDeep;
        }

        return new Category(Guid.CreateVersion7(), name.Trim(), slug, parent.Id, parent.Depth + 1, sortOrder);
    }

    public void Deactivate() => IsActive = false;

    private static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= NameMaxLength;
}
