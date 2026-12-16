using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Pipeline;
using MerienelBrief.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

/// <summary>Idempotencia y doble disparo (criterio de aceptación de M5): un disparo se procesa una sola vez.</summary>
[Collection(PipelineCollection.Name)]
public sealed class JobIdempotencyTests(PipelineApiFactory factory) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_same_fire_delivered_twice_runs_once()
    {
        var source = await factory.AddSourceAsync();
        factory.Sources.Respond(source.Id, Entries.News("n-1", "Una noticia"));

        var first = await factory.RunAsync(JobKind.Ingest, "schedule:t:2026-12-15T10:00:00Z");
        var second = await factory.RunAsync(JobKind.Ingest, "schedule:t:2026-12-15T10:00:00Z");

        Assert.NotNull(first);
        Assert.Equal(JobRunStatus.Succeeded, first.Status);
        Assert.Null(second);
        Assert.Single(factory.Sources.Calls);
        await factory.WithDbAsync(async db =>
            Assert.Equal(1, await db.JobRuns.CountAsync(r => r.IdempotencyKey == "schedule:t:2026-12-15T10:00:00Z")));
    }

    [Fact]
    public async Task Concurrent_double_fires_from_several_nodes_run_once()
    {
        var source = await factory.AddSourceAsync();
        factory.Sources.Respond(source.Id, Entries.News("n-1", "Una noticia"));

        // Ocho «nodos» reciben a la vez el mismo disparo, cada uno con su propio ámbito y conexión.
        var runs = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => factory.RunAsync(JobKind.Ingest, "schedule:t:concurrente"))));

        Assert.Single(runs, r => r is not null);
        Assert.Single(factory.Sources.Calls);
        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.JobRuns.CountAsync(r => r.IdempotencyKey == "schedule:t:concurrente"));
            Assert.Equal(1, await db.SourceItems.CountAsync());
        });
    }

    [Fact]
    public async Task The_same_key_is_independent_per_job_kind()
    {
        Assert.NotNull(await factory.RunAsync(JobKind.Cluster, "schedule:mismo"));
        Assert.NotNull(await factory.RunAsync(JobKind.Cleanup, "schedule:mismo"));
    }

    [Fact]
    public async Task A_run_left_running_by_a_dead_node_is_closed_as_abandoned()
    {
        var ghost = await factory.InScopeAsync(sp => sp.GetRequiredService<JobRunLedger>()
            .TryStartAsync(JobKind.Cluster, JobTrigger.Schedule, "schedule:fantasma", null, TestContext.Current.CancellationToken));
        Assert.NotNull(ghost);

        factory.Clock.Advance(TimeSpan.FromHours(3));
        await factory.RunAsync(JobKind.Cluster, "schedule:siguiente");

        await factory.WithDbAsync(async db =>
        {
            var closed = await db.JobRuns.SingleAsync(r => r.Id == ghost.Id);
            Assert.Equal(JobRunStatus.Failed, closed.Status);
            Assert.StartsWith("Abandonada", closed.ErrorSummary, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_failing_step_is_recorded_as_failed_and_its_error_kept()
    {
        await factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("ALTER TABLE app.story_clusters RENAME TO story_clusters_tmp"));
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => factory.RunAsync(JobKind.Cluster, "schedule:rota"));
        }
        finally
        {
            await factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("ALTER TABLE app.story_clusters_tmp RENAME TO story_clusters"));
        }

        await factory.WithDbAsync(async db =>
        {
            var run = await db.JobRuns.SingleAsync(r => r.IdempotencyKey == "schedule:rota");
            Assert.Equal(JobRunStatus.Failed, run.Status);
            Assert.Contains("story_clusters", run.ErrorSummary, StringComparison.Ordinal);
            Assert.NotNull(run.FinishedAt);
        });
    }
}
