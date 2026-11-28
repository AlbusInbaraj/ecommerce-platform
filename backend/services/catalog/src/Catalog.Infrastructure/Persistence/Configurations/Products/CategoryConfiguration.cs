using Catalog.Domain.Common;
using Catalog.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Catalog.Infrastructure.Persistence.Configurations.Products;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", CatalogDbContext.ProductsSchema, t =>
            t.HasCheckConstraint("ck_categories_depth", "depth BETWEEN 1 AND 3"));

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(Category.NameMaxLength).IsRequired();
        builder.Property(c => c.Slug)
            .HasConversion(s => s.Value, v => Slug.Rehydrate(v))
            .HasMaxLength(Slug.MaxLength)
            .IsRequired();
        builder.HasIndex(c => c.Slug).IsUnique();

        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => c.ParentId);

        // Optimistic concurrency via PostgreSQL's xmin system column (exposed later as an ETag).
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(c => c.DomainEvents);
    }
}
