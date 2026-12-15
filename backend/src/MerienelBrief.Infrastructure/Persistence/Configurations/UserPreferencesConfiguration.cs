using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MerienelBrief.Infrastructure.Persistence.Configurations;

internal sealed class UserPreferencesConfiguration : IEntityTypeConfiguration<UserPreferences>
{
    public void Configure(EntityTypeBuilder<UserPreferences> builder)
    {
        builder.ToTable("user_preferences", t => t.HasCheckConstraint(
            "ck_user_preferences_font_scale",
            $"font_scale_percent BETWEEN {UserPreferences.MinFontScalePercent} AND {UserPreferences.MaxFontScalePercent}"));
        builder.HasKey(p => p.UserId);
        builder.Property(p => p.Theme).HasConversion<string>().HasMaxLength(10);
        builder.HasOne<AppUser>().WithOne().HasForeignKey<UserPreferences>(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.PreferredCategories).WithOne().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.PreferredCategories).HasField("_preferredCategories").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class UserPreferredCategoryConfiguration : IEntityTypeConfiguration<UserPreferredCategory>
{
    public void Configure(EntityTypeBuilder<UserPreferredCategory> builder)
    {
        builder.ToTable("user_preferred_categories");
        builder.HasKey(c => new { c.UserId, c.CategoryId });
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}
