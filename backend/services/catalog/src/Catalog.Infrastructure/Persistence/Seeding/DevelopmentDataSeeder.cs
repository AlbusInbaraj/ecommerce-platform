using Catalog.Domain.Common;
using Catalog.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Infrastructure.Persistence.Seeding;

/// <summary>
/// Adds a few demo categories to an empty database. Enabled by <c>Database:SeedDevelopmentData</c>:
/// local development and the public demo deployment only (ADR-0006); never in a real shop.
/// </summary>
public static class DevelopmentDataSeeder
{
    public static async Task SeedCatalogDevelopmentDataAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        if (await db.Categories.AnyAsync(cancellationToken))
        {
            return;
        }

        var tree = new (string Name, string[] Children)[]
        {
            ("Footwear", ["Running", "Hiking", "Casual"]),
            ("Clothing", ["Jackets", "T-Shirts"]),
            ("Accessories", ["Bags", "Watches"]),
        };

        var order = 0;
        foreach (var (name, children) in tree)
        {
            var root = Category.CreateRoot(name, Slug.FromName(name).Value, order++).Value;
            db.Categories.Add(root);
            var childOrder = 0;
            foreach (var child in children)
            {
                db.Categories.Add(Category.CreateChild(root, child, Slug.FromName($"{name} {child}").Value, childOrder++).Value);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
