using MerienelBrief.Domain.Catalog;
using MerienelBrief.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", AppDbContext.AppSchema);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Slug).HasMaxLength(Slug.MaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(Category.NameMaxLength).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(Category.DescriptionMaxLength).IsRequired();
        builder.Property(c => c.AccentToken).HasMaxLength(Category.AccentTokenMaxLength).IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(c => c.Slug).IsUnique();
        builder.HasIndex(c => new { c.IsEnabled, c.SortOrder });
        builder.ToTable(t => t.HasCheckConstraint("ck_categories_sort_order", "sort_order >= 0"));

        builder.HasData(CategorySeed.Items.Select(i => new
        {
            Id = CategorySeed.IdFor(i.Order),
            i.Slug,
            i.Name,
            i.Description,
            SortOrder = i.Order,
            IsEnabled = true,
            AccentToken = "cat-" + i.Slug,
            CreatedAt = CategorySeed.SeededAt,
            UpdatedAt = CategorySeed.SeededAt,
        }));
    }
}
