using Catalog.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;

namespace Catalog.Api.Data.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public const string SearchVector = "SearchVector";
    public const string SearchConfiguration = "simple";

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name).HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(Product.DescriptionMaxLength).IsRequired();
        builder.Property(p => p.Price).HasPrecision(12, 2);

        builder.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);

        // Optimistic concurrency on PostgreSQL's system column xmin.
        builder.Property<uint>("Version").IsRowVersion();

        // Full-text search: a stored generated tsvector with a GIN index. Kept as a shadow property
        // so the entity does not depend on Npgsql types.
        builder.Property<NpgsqlTsVector>(SearchVector)
            .HasComputedColumnSql(
                $"to_tsvector('{SearchConfiguration}', coalesce(\"Name\", '') || ' ' || coalesce(\"Description\", ''))",
                stored: true);
        builder.HasIndex(SearchVector).HasMethod("GIN");

        // Supports keyset pagination ordered by (Name, Id) and the "active only" filter.
        builder.HasIndex(p => new { p.Name, p.Id }).HasFilter("\"IsActive\"");
        builder.HasIndex(p => p.CategoryId);
    }
}
