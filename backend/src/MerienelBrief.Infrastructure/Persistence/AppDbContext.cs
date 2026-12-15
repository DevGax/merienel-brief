using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid>(options), IAppDbContext
{
    public const string AppSchema = "app";
    public const string IdentitySchema = "identity";

    public DbSet<Category> Categories => Set<Category>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(AppSchema);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ConfigureIdentity(builder);
    }

    private static void ConfigureIdentity(ModelBuilder builder)
    {
        builder.Entity<AppUser>(b =>
        {
            b.ToTable("users", IdentitySchema);
            b.Property(u => u.DisplayName).HasMaxLength(80);
            b.Property(u => u.TimeZone).HasMaxLength(64).IsRequired();
        });
        builder.Entity<AppRole>(b =>
        {
            b.ToTable("roles", IdentitySchema);
            b.HasData(SystemRoles.All.Select(r => new AppRole
            {
                Id = r.Id,
                Name = r.Name,
                NormalizedName = r.Name.ToUpperInvariant(),
                ConcurrencyStamp = r.Id.ToString("N"),
            }));
        });
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles", IdentitySchema);
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims", IdentitySchema);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins", IdentitySchema);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens", IdentitySchema);
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims", IdentitySchema);
    }
}
