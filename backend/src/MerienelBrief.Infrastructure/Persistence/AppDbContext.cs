using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    public const string AppSchema = "app";
    public const string IdentitySchema = "identity";

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<UserPreferences> UserPreferences => Set<UserPreferences>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>Claves de Data Protection compartidas por todas las instancias (tokens de email y de restablecimiento).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Versión del esquema de Identity fijada explícitamente (riesgo anotado en M1): la v1 es la que ya
    /// está en la base de datos; la v3 añadiría passkeys, que no se usan. Fijarla aquí hace que el modelo
    /// sea el mismo en tiempo de diseño (migraciones) y en ejecución.
    /// </summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version1;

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
            b.Property(u => u.PendingTimeZone).HasMaxLength(64);
            b.Ignore(u => u.TimeZoneSchedule);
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
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys", AppSchema);
    }
}
