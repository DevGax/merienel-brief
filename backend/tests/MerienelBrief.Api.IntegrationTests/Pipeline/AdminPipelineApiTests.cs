using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Admin;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Pipeline;

/// <summary>Administración de fuentes, ejecuciones y auditoría: roles, validación y rastro auditado.</summary>
[Collection(PipelineCollection.Name)]
public sealed class AdminPipelineApiTests(PipelineApiFactory factory) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("GET", "/api/v1/admin/sources")]
    [InlineData("POST", "/api/v1/admin/jobs/ingest/trigger")]
    [InlineData("GET", "/api/v1/admin/audit-logs")]
    [InlineData("GET", "/api/v1/admin/runs")]
    public async Task Readers_cannot_use_the_admin_api(string method, string path)
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Reader);

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Editors_can_read_runs_but_not_manage_sources_or_trigger_jobs()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/runs", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/sources", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/admin/jobs/ingest/trigger", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/audit-logs", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_new_source_needs_its_license_recorded_before_it_can_be_enabled_and_every_step_is_audited()
    {
        var (client, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var create = await client.PostAsJsonAsync("/api/v1/admin/sources", new
        {
            name = "Our World in Data",
            connector = "feed",
            endpointUrl = $"https://ourworldindata.test/{Guid.NewGuid():N}/atom.xml",
            homepageUrl = "https://ourworldindata.test",
            language = "en",
            usageMode = "summaryOnly",
            reliabilityTier = 1,
            fetchIntervalMinutes = 120,
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var source = (await create.Content.ReadFromJsonAsync<SourceDto>(Json, Ct))!;
        Assert.Equal((false, Domain.Sources.LicenseType.Unverified), (source.IsEnabled, source.LicenseType));

        var premature = await client.PostAsync($"/api/v1/admin/sources/{source.Id}/enable", null, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, premature.StatusCode);
        Assert.Contains("license-not-verified", await premature.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var license = await client.PostAsJsonAsync($"/api/v1/admin/sources/{source.Id}/license",
            new { licenseType = "ccBy40", licenseUrl = "https://ourworldindata.test/faqs", note = "CC BY 4.0: reutilización con atribución." }, Ct);
        Assert.Equal(HttpStatusCode.OK, license.StatusCode);
        var enabled = await client.PostAsync($"/api/v1/admin/sources/{source.Id}/enable", null, Ct);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var final = (await enabled.Content.ReadFromJsonAsync<SourceDto>(Json, Ct))!;
        Assert.Equal((true, adminId), (final.IsEnabled, final.LicenseVerifiedBy!.Value));

        await factory.WithDbAsync(async db =>
        {
            var trail = await db.AuditLogs.Where(a => a.EntityId == source.Id.ToString()).OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(["source.create", "source.license-verified", "source.enable"], trail.Select(a => a.Action));
            Assert.All(trail, a =>
            {
                Assert.Equal((adminId, "Admin"), (a.ActorId!.Value, a.ActorRole));
                Assert.False(string.IsNullOrEmpty(a.CorrelationId));
            });
            Assert.Contains("ccBy40", trail[1].After, StringComparison.OrdinalIgnoreCase);
        });

        var audit = await client.GetFromJsonAsync<AuditLogPage>("/api/v1/admin/audit-logs?entityType=content_source&limit=2", Json, Ct);
        Assert.Equal(2, audit!.Items.Count);
        Assert.NotNull(audit.NextCursor);
    }

    [Fact]
    public async Task Invalid_sources_are_rejected()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);

        var http = await client.PostAsJsonAsync("/api/v1/admin/sources", new
        {
            name = "Insegura", connector = "feed", endpointUrl = "http://inseguro.test/feed", homepageUrl = "https://inseguro.test",
            language = "es", usageMode = "summaryOnly", reliabilityTier = 1, fetchIntervalMinutes = 60,
        }, Ct);
        var interval = await client.PostAsJsonAsync("/api/v1/admin/sources", new
        {
            name = "Ansiosa", connector = "feed", endpointUrl = "https://ansiosa.test/feed", homepageUrl = "https://ansiosa.test",
            language = "es", usageMode = "summaryOnly", reliabilityTier = 1, fetchIntervalMinutes = 1,
        }, Ct);
        var duplicate = await client.PostAsJsonAsync("/api/v1/admin/sources", new
        {
            name = "Repetida", connector = "feed", endpointUrl = "https://ec.europa.eu/commission/presscorner/api/rss?language=es", homepageUrl = "https://ec.europa.eu",
            language = "es", usageMode = "summaryOnly", reliabilityTier = 1, fetchIntervalMinutes = 60,
        }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, http.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, interval.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);
        Assert.Contains("source-already-registered", await duplicate.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_history_is_paged_newest_first()
    {
        for (var i = 0; i < 3; i++)
        {
            await factory.RunAsync(Domain.Jobs.JobKind.Cluster, $"historia-{i}");
            factory.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        var first = await client.GetFromJsonAsync<JobRunPage>("/api/v1/admin/runs?job=cluster&limit=2", Json, Ct);
        var second = await client.GetFromJsonAsync<JobRunPage>($"/api/v1/admin/runs?job=cluster&limit=2&cursor={first!.NextCursor}", Json, Ct);
        var one = await client.GetFromJsonAsync<JobRunDto>($"/api/v1/admin/runs/{second!.Items[0].Id}", Json, Ct);

        Assert.Equal(["historia-2", "historia-1"], first.Items.Select(r => r.IdempotencyKey));
        Assert.Equal(["historia-0"], second.Items.Select(r => r.IdempotencyKey));
        Assert.Null(second.NextCursor);
        Assert.Equal(("cluster", Domain.Jobs.JobRunStatus.Succeeded), (one!.Kind, one.Status));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/admin/runs?job=inventado", Ct)).StatusCode);
    }

    [Fact]
    public async Task Triggering_validates_the_job_and_the_idempotency_key()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);

        var unknown = await client.PostAsync("/api/v1/admin/jobs/inventado/trigger", null, Ct);
        using var badKey = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/jobs/ingest/trigger");
        badKey.Headers.Add("Idempotency-Key", "corta");
        var invalid = await client.SendAsync(badKey, Ct);

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
    }
}
