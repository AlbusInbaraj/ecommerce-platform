using BuildingBlocks.Core.Results;

namespace Catalog.Domain;

/// <summary>Expected failures of the Catalog service, with stable codes (API_DESIGN.md §7).</summary>
public static class CatalogErrors
{
    public static Error InvalidSlug(string? value) =>
        Error.Validation("catalog.invalid_slug", $"'{value}' is not a valid slug (lowercase letters, digits and hyphens).");

    public static Error InvalidCategoryName =>
        Error.Validation("catalog.invalid_category_name", $"Category name is required and must be at most {Products.Category.NameMaxLength} characters.");

    public static Error CategoryTooDeep =>
        Error.BusinessRule("catalog.category_too_deep", $"Categories can be nested at most {Products.Category.MaxDepth} levels deep.");

    public static Error CategoryInactive =>
        Error.BusinessRule("catalog.category_inactive", "A subcategory cannot be added under an inactive category.");
}
