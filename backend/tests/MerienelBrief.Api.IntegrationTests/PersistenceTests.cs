using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Domain.Catalog;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class PersistenceTests(PostgresApiFactory factory)
{
    [Fact]
    public async Task Model_has_no_changes_missing_from_migrations()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(db.Database.HasPendingModelChanges(), "Hay cambios de modelo sin migración: ejecuta 'dotnet ef migrations add'.");
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Seeds_the_three_system_roles()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var roles = await db.Roles.Select(r => r.Name).OrderBy(n => n).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Admin", "Editor", "Reader"], roles);
    }

    [Fact]
    public async Task Auditing_stamps_creation_and_update_times()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();
        var slug = "prueba-" + id.ToString("N")[..8];

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Categories.Add(Category.Create(id, slug, "Prueba", "", 99, "cat-prueba"));
            await db.SaveChangesAsync(ct);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.Categories.SingleAsync(c => c.Id == id, ct);
            Assert.NotEqual(default, saved.CreatedAt);
            Assert.Equal(saved.CreatedAt, saved.UpdatedAt);

            saved.Rename("Prueba renombrada", "");
            await db.SaveChangesAsync(ct);
            Assert.True(saved.UpdatedAt >= saved.CreatedAt);

            db.Categories.Remove(saved);
            await db.SaveChangesAsync(ct);
        }
    }

    [Fact]
    public async Task Slug_is_unique_in_the_database()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Categories.Add(Category.Create(Guid.CreateVersion7(), "historia", "Duplicada", "", 50, "cat-historia"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
    }
}
