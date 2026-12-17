using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Application.Admin;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;
using MerienelBrief.Domain.Jobs;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Editorial;

/// <summary>Ajustes editoriales versionados y con efecto real, estado de la IA y gestión de usuarios.</summary>
[Collection(PipelineCollection.Name)]
public sealed class SettingsAndUsersTests(PipelineApiFactory factory) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = EditorialReviewTests.Json;

    public async ValueTask InitializeAsync() => await factory.ResetPipelineAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task<string> ProblemCode(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.GetProperty("type").GetString()!.Split('/')[^1];
    }

    [Fact]
    public async Task Settings_start_from_the_configuration_and_are_saved_with_version_and_audit()
    {
        var (client, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);

        var initial = await Read<AdminSettingsDto>(await client.GetAsync("/api/v1/admin/settings", Ct));
        Assert.Equal(0, initial.Version);
        Assert.Equal(initial.Defaults, initial.Values);

        var wanted = initial.Values with { Composition = initial.Values.Composition with { MaxPieces = 5 } };
        var saved = await Read<AdminSettingsDto>(await client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(wanted, 0), Json, Ct));
        Assert.Equal(1, saved.Version);
        Assert.Equal(5, saved.Values.Composition.MaxPieces);
        Assert.Equal(adminId, saved.UpdatedBy);

        var again = await Read<AdminSettingsDto>(await client.PutAsJsonAsync(
            "/api/v1/admin/settings", new UpdateSettingsRequest(wanted with { Budget = wanted.Budget with { DailyUsd = 3m } }, 1), Json, Ct));
        Assert.Equal(2, again.Version);

        await factory.WithDbAsync(async db =>
        {
            var logs = await db.AuditLogs.Where(a => a.Action == "settings.update" && a.ActorId == adminId).OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(2, logs.Count);
            static int MaxPieces(string? json) => JsonDocument.Parse(json!).RootElement.GetProperty("composition").GetProperty("maxPieces").GetInt32();
            Assert.Equal(6, MaxPieces(logs[0].Before));
            Assert.Equal(5, MaxPieces(logs[0].After));
        });
    }

    [Fact]
    public async Task A_save_based_on_a_stale_version_is_a_conflict()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var initial = await Read<AdminSettingsDto>(await client.GetAsync("/api/v1/admin/settings", Ct));
        await Read<AdminSettingsDto>(await client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(initial.Values, 0), Json, Ct));

        var stale = await client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(initial.Values, 0), Json, Ct);
        Assert.Equal("settings-version-conflict", await ProblemCode(stale, HttpStatusCode.Conflict));

        // Dos primeros guardados a la vez: uno gana, el otro recibe 409 (nunca un 500).
        await factory.ResetPipelineAsync();
        var racing = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(initial.Values, 0), Json, Ct)));
        Assert.Single(racing, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(racing.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Incoherent_settings_are_rejected()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var initial = await Read<AdminSettingsDto>(await client.GetAsync("/api/v1/admin/settings", Ct));
        var invalid = initial.Values with
        {
            Composition = initial.Values.Composition with { MinReducedPieces = 5, MinPieces = 4 },
            Quality = initial.Values.Quality with { RejectThreshold = 0.9, ApproveThreshold = 0.5 },
        };

        var response = await client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(invalid, 0), Json, Ct);

        Assert.Equal("invalid-settings", await ProblemCode(response, HttpStatusCode.UnprocessableEntity));
        await factory.WithDbAsync(async db => Assert.False(await db.EditorialSettings.AnyAsync()));
    }

    [Fact]
    public async Task The_daily_budget_from_settings_stops_the_pipeline()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var initial = await Read<AdminSettingsDto>(await client.GetAsync("/api/v1/admin/settings", Ct));
        var source = await factory.AddSourceAsync();
        factory.Sources.Respond(source.Id, Entries.News("n1", "La Comisión presenta un plan de economía circular"));
        await factory.RunAsync(JobKind.Ingest, $"ingest-{Guid.NewGuid():N}");
        await factory.RunAsync(JobKind.Cluster, $"cluster-{Guid.NewGuid():N}");

        var zero = initial.Values with { Budget = initial.Values.Budget with { DailyUsd = 0m } };
        await Read<AdminSettingsDto>(await client.PutAsJsonAsync("/api/v1/admin/settings", new UpdateSettingsRequest(zero, 0), Json, Ct));
        var triage = await factory.RunAsync(JobKind.Triage, $"triage-{Guid.NewGuid():N}");

        Assert.Equal(JobRunStatus.Skipped, triage!.Status);
        Assert.Empty(factory.Ai.Calls);
        await factory.WithDbAsync(async db => Assert.Contains(await db.AiUsageRecords.Select(r => r.Outcome).ToListAsync(), o => o == AiOutcome.BudgetExceeded));
    }

    [Fact]
    public async Task The_ai_status_sums_todays_spend_against_the_budget()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        await factory.WithDbAsync(async db =>
        {
            var now = factory.Clock.GetUtcNow();
            db.AiUsageRecords.Add(AiUsageRecord.Record(Guid.CreateVersion7(), null, null, "anthropic", "claude-opus-5-5", AiOperation.Draft, 1000, 500, 0, 0, 0.25m, 900, AiOutcome.Succeeded, "", "end_turn", "gen-v1", now));
            db.AiUsageRecords.Add(AiUsageRecord.Record(Guid.CreateVersion7(), null, null, "anthropic", "claude-opus-5-5", AiOperation.Evaluate, 800, 0, 0, 0, 0m, 400, AiOutcome.Transient, "overloaded", "", "eval-v1", now));
            await db.SaveChangesAsync();
        });

        var status = await Read<AiStatusDto>(await client.GetAsync("/api/v1/admin/ai/status", Ct));

        Assert.Equal(0.25m, status.SpentTodayUsd);
        Assert.Equal(2, status.CallsToday);
        Assert.Equal(1, status.FailuresToday);
        Assert.Equal("overloaded", Assert.Single(status.RecentErrors).ErrorCode);
        Assert.Equal(factory.AiOptions.Budget.DailyUsd, status.DailyBudgetUsd);
    }

    [Fact]
    public async Task The_overview_counts_articles_and_the_educational_reserve()
    {
        var (client, _) = await factory.ClientWithRoleAsync(SystemRoles.Editor);
        await factory.SeedArticleAsync(ArticleStatus.PendingReview);
        await factory.SeedArticleAsync(ArticleStatus.Approved);
        await factory.SeedArticleAsync(ArticleStatus.Approved, ArticleKind.News);

        var overview = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/overview", Ct);

        Assert.Equal(1, overview.GetProperty("educationalReserve").GetInt32());
        Assert.Equal(2, overview.GetProperty("articlesByStatus").GetProperty("approved").GetInt32());
        var alerts = overview.GetProperty("alerts").EnumerateArray().Select(a => a.GetString()!).ToList();
        Assert.Contains(alerts, a => a.StartsWith("No hay ninguna edición publicada", StringComparison.Ordinal));
        Assert.Contains(alerts, a => a.StartsWith("Reserva educativa baja", StringComparison.Ordinal));
        Assert.Contains(alerts, a => a.Contains("esperan revisión", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_admin_promotes_an_editor_and_the_role_reaches_the_next_token()
    {
        var (admin, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var reader = factory.CreateHttpsClient();
        var email = NewEmail("ascenso");
        var userId = await reader.RegisterAndVerifyAsync(factory, email);

        var page = await Read<AdminUserPage>(await admin.GetAsync($"/api/v1/admin/users?query={Uri.EscapeDataString(email[..12])}", Ct));
        Assert.Equal(SystemRoles.Reader, Assert.Single(page.Items).Role);

        var promoted = await Read<AdminUserDto>(await admin.PutAsJsonAsync($"/api/v1/admin/users/{userId}/role", new SetRoleRequest(SystemRoles.Editor), Json, Ct));
        Assert.Equal(SystemRoles.Editor, promoted.Role);

        var session = await reader.LoginAsync(email);
        Assert.Contains(SystemRoles.Editor, session.User.Roles);
        Assert.False(session.Mfa);
        reader.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);

        // El rol solo no basta: la mesa exige una sesión con segundo factor (ADR-035).
        Assert.Equal("mfa-required", await ProblemCode(await reader.GetAsync("/api/v1/admin/articles", Ct), HttpStatusCode.Forbidden));
        await reader.EnrollMfaAsync();
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/admin/articles", Ct)).StatusCode);

        var demoted = await Read<AdminUserDto>(await admin.PutAsJsonAsync($"/api/v1/admin/users/{userId}/role", new SetRoleRequest(SystemRoles.Reader), Json, Ct));
        Assert.Equal(SystemRoles.Reader, demoted.Role);
        await factory.WithDbAsync(async db =>
        {
            var trail = await db.AuditLogs.Where(a => a.EntityId == userId.ToString() && a.Action == "user.role-changed").OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(2, trail.Count);
            Assert.Contains("Editor", trail[0].After, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Blocking_closes_every_session_and_prevents_login_until_unblocked()
    {
        var (admin, _) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var (victimClient, victimSession, victimEmail) = await factory.SignedInClientAsync();
        var victimId = victimSession.User.Id;

        var blocked = await Read<AdminUserDto>(await admin.PostAsJsonAsync($"/api/v1/admin/users/{victimId}/block", new BlockUserRequest("Abuso del servicio"), Json, Ct));
        Assert.True(blocked.Blocked);

        // El refresh deja de funcionar y el inicio de sesión responde como si la contraseña fuese incorrecta.
        Assert.Equal(HttpStatusCode.Unauthorized, (await victimClient.PostEmptyAsync("/api/v1/auth/refresh")).StatusCode);
        var login = await factory.CreateHttpsClient().PostJsonAsync("/api/v1/auth/login", new LoginRequest(victimEmail, StrongPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        await factory.WithDbAsync(async db => Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == victimId && t.RevokedAt == null)));

        var unblocked = await Read<AdminUserDto>(await admin.PostAsync($"/api/v1/admin/users/{victimId}/unblock", null, Ct));
        Assert.False(unblocked.Blocked);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateHttpsClient().PostJsonAsync("/api/v1/auth/login", new LoginRequest(victimEmail, StrongPassword))).StatusCode);
        await factory.WithDbAsync(async db =>
            Assert.Equal(["user.blocked", "user.unblocked"], await db.AuditLogs.Where(a => a.EntityId == victimId.ToString()).OrderBy(a => a.Id).Select(a => a.Action).ToListAsync()));
    }

    [Fact]
    public async Task An_admin_cannot_demote_or_block_themself()
    {
        var (admin, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);

        var demote = await admin.PutAsJsonAsync($"/api/v1/admin/users/{adminId}/role", new SetRoleRequest(SystemRoles.Reader), Json, Ct);
        var block = await admin.PostAsJsonAsync($"/api/v1/admin/users/{adminId}/block", new BlockUserRequest("Prueba"), Json, Ct);

        Assert.Equal("cannot-modify-self", await ProblemCode(demote, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("cannot-modify-self", await ProblemCode(block, HttpStatusCode.UnprocessableEntity));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/v1/admin/users/{Guid.CreateVersion7()}/role", new SetRoleRequest("Root"), Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"/api/v1/admin/users/{Guid.CreateVersion7()}/role", new SetRoleRequest(SystemRoles.Editor), Json, Ct)).StatusCode);
    }
}
