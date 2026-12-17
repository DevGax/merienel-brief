using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Domain.Reading;
using MerienelBrief.Domain.Sources;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

[Collection(PipelineCollection.Name)]
public sealed class ClusteringAndCleanupTests(PipelineApiFactory factory) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Same_story_from_two_sources_lands_in_one_cluster_and_unrelated_news_in_another()
    {
        var a = await factory.AddSourceAsync();
        var b = await factory.AddSourceAsync();
        factory.Sources.Respond(a.Id,
            Entries.News("a1", "La Comisión propone una ley de economía circular para Europa"),
            Entries.News("a2", "Eurostat publica la inflación de noviembre"));
        factory.Sources.Respond(b.Id,
            Entries.News("b1", "Ley de economía circular: la Comisión propone el plan para Europa"),
            Entries.News("b2", "la comisión PROPONE una ley de economía circular para europa"));
        await factory.RunAsync(JobKind.Ingest, "ingesta");

        var run = await factory.RunAsync(JobKind.Cluster, "agrupa-1");
        var rerun = await factory.RunAsync(JobKind.Cluster, "agrupa-2");

        Assert.Equal((4, 2), (run!.ItemsIn, run.ItemsOut));
        Assert.Equal((0, 0), (rerun!.ItemsIn, rerun.ItemsOut));
        await factory.WithDbAsync(async db =>
        {
            var clusters = await db.StoryClusters.OrderByDescending(c => c.ItemCount).ToListAsync();
            Assert.Equal([3, 1], clusters.Select(c => c.ItemCount));
            Assert.All(await db.SourceItems.ToListAsync(), i => Assert.Equal(SourceItemStatus.Clustered, i.Status));
        });
    }

    [Fact]
    public async Task Ephemerides_are_not_clustered_and_quiet_clusters_close()
    {
        var feed = await factory.AddSourceAsync();
        var ephemeris = await factory.AddSourceAsync(SourceConnector.WikimediaOnThisDay, UsageMode.MetadataOnly, 1440);
        factory.Sources.Respond(feed.Id, Entries.News("n", "Noticia del día"));
        factory.Sources.Respond(ephemeris.Id, (_, d) => new FetchResult(false,
            [new FetchedEntry($"{d:MMdd}", $"https://es.wikipedia.org/wiki/D{d:MMdd}", "Hecho", null, null, null, null, new EphemerisFact(d.Month, d.Day, 1900, [$"https://es.wikipedia.org/wiki/D{d:MMdd}"]))],
            null, null));
        await factory.RunAsync(JobKind.Ingest, "ingesta");
        await factory.RunAsync(JobKind.Cluster, "agrupa-1");

        factory.Clock.Advance(StoryCluster.OpenWindow + TimeSpan.FromMinutes(1));
        await factory.RunAsync(JobKind.Cluster, "agrupa-2");

        await factory.WithDbAsync(async db =>
        {
            Assert.All(await db.SourceItems.Where(i => i.SourceId == ephemeris.Id).ToListAsync(), i => Assert.Equal(SourceItemStatus.New, i.Status));
            Assert.Equal(StoryClusterStatus.Closed, (await db.StoryClusters.SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task Cleanup_purges_old_unused_items_empty_closed_clusters_old_sessions_old_usage_and_expired_tokens()
    {
        var source = await factory.AddSourceAsync();
        factory.Sources.Respond(source.Id, Entries.News("viejo", "Noticia antigua"), Entries.News("usado", "Noticia usada en un artículo"));
        await factory.RunAsync(JobKind.Ingest, "ingesta");
        await factory.RunAsync(JobKind.Cluster, "agrupa");
        var expiredToken = Guid.CreateVersion7();
        var liveToken = Guid.CreateVersion7();
        var user = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        var now = factory.Clock.GetUtcNow();
        await factory.WithDbAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync($"UPDATE app.source_items SET status = 'Used' WHERE external_id = 'usado'");
            db.RefreshTokens.Add(new RefreshToken { Id = expiredToken, UserId = user.UserId, TokenHash = "caducado", FamilyId = Guid.NewGuid(), CreatedAt = now.AddDays(-40), ExpiresAt = now.AddDays(-10) });
            db.RefreshTokens.Add(new RefreshToken { Id = liveToken, UserId = user.UserId, TokenHash = "vigente", FamilyId = Guid.NewGuid(), CreatedAt = now, ExpiresAt = now.AddDays(60) });
            // Uso diario: uno de hace 14 meses (se purga) y otro de hace 11 (se conserva aun con el reloj adelantado, SECURITY.md §5).
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            db.DailyUsage.Add(DailyUsage.Start(user.UserId, today.AddMonths(-14)));
            db.DailyUsage.Add(DailyUsage.Start(user.UserId, today.AddMonths(-11)));
            await db.SaveChangesAsync();
        });

        factory.Clock.Advance(TimeSpan.FromDays(31));
        await factory.RunAsync(JobKind.Cluster, "cierra");
        var run = await factory.RunAsync(JobKind.Cleanup, "limpieza");

        Assert.Equal(JobRunStatus.Succeeded, run!.Status);
        Assert.Contains("\"sourceItems\":1", run.Details, StringComparison.Ordinal);
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(["usado"], await db.SourceItems.Select(i => i.ExternalId).ToListAsync());
            Assert.Equal(1, await db.StoryClusters.CountAsync());
            Assert.False(await db.RefreshTokens.AnyAsync(t => t.Id == expiredToken));
            Assert.True(await db.RefreshTokens.AnyAsync(t => t.Id == liveToken));
            var kept = await db.DailyUsage.Where(u => u.UserId == user.UserId).Select(u => u.UsageDate).ToListAsync();
            Assert.Equal([DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-11)], kept);
        });
        Assert.Contains("\"dailyUsage\":1", run.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Audit_logs_cannot_be_updated_or_deleted_even_with_sql()
    {
        var source = await factory.AddSourceAsync();
        factory.Sources.Fail(source.Id, "caída");
        for (var i = 0; i < ContentSource.MaxConsecutiveFailures; i++)
        {
            await factory.RunAsync(JobKind.Ingest, $"falla-{i}");
            factory.Clock.Advance(ContentSource.MaxBackoff);
        }

        foreach (var sql in new[] { "UPDATE app.audit_logs SET action = 'manipulado'", "DELETE FROM app.audit_logs", "TRUNCATE app.audit_logs" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql)));
            Assert.Contains("solo de inserción", error.MessageText, StringComparison.Ordinal);
        }

        await factory.WithDbAsync(async db => Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == source.Id.ToString())));
    }
}
