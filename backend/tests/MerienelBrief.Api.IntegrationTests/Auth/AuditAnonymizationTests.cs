using System.Net;
using System.Net.Http.Json;
using MerienelBrief.Api.Contracts;
using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests.Auth;

/// <summary>
/// Al borrar una cuenta, la auditoría pierde sus datos personales sin dejar de ser solo de inserción
/// (M10, hallazgo A2 de SECURITY_REVIEW.md, ADR-034).
/// </summary>
[Collection(PipelineCollection.Name)]
public sealed class AuditAnonymizationTests(PipelineApiFactory factory)
{
    [Fact]
    public async Task Deleting_an_account_anonymizes_its_actor_rows_and_the_rows_about_it_and_nothing_else()
    {
        var (admin, adminId) = await factory.ClientWithRoleAsync(SystemRoles.Admin);
        var (reader, readerId) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        using var _a = admin;
        using var _r = reader;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/admin/users/{readerId}/block", new BlockUserRequest("Abuso del servicio por Ana"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/admin/users/{readerId}/unblock", null, Ct)).StatusCode);
        var aboutReader = await factory.WithDbAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "user" && a.EntityId == readerId.ToString()).ToListAsync(Ct));
        Assert.Equal(["user.blocked", "user.unblocked"], aboutReader.Select(a => a.Action).Order(StringComparer.Ordinal));
        Assert.All(aboutReader, a => Assert.Equal(adminId, a.ActorId));

        var ids = aboutReader.Select(r => r.Id).ToArray();

        // El lector se da de baja: las filas sobre su cuenta pierden el objeto y los datos (el motivo era texto libre).
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(reader)).StatusCode);
        await factory.WithDbAsync(async db =>
        {
            var rows = await db.AuditLogs.AsNoTracking().Where(a => ids.Contains(a.Id)).OrderBy(a => a.Id).ToListAsync(Ct);
            Assert.All(rows, a =>
            {
                Assert.Equal(AccountService.AnonymizedSubject, a.EntityId);
                Assert.Null(a.Before);
                Assert.Null(a.After);
                Assert.Equal(adminId, a.ActorId);
                Assert.Equal("Admin", a.ActorRole);
            });
            Assert.Equal(aboutReader.Select(a => (a.Id, a.Action, a.OccurredAt)), rows.Select(a => (a.Id, a.Action, a.OccurredAt)));
            Assert.False(await db.AuditLogs.AnyAsync(a => a.EntityId == readerId.ToString() || a.ActorId == readerId, Ct));
            var deletion = await db.AuditLogs.AsNoTracking().Where(a => a.Action == "account.deleted").OrderByDescending(a => a.Id).FirstAsync(Ct);
            Assert.Equal((null, "System", AccountService.AnonymizedSubject), (deletion.ActorId, deletion.ActorRole, deletion.EntityId));
            Assert.Contains("\"auditRowsAnonymized\": 2", deletion.After, StringComparison.Ordinal);
        });

        // El Admin se da de baja: sus acciones siguen registradas, sin quién ni desde dónde.
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAccountAsync(admin)).StatusCode);
        await factory.WithDbAsync(async db =>
        {
            var rows = await db.AuditLogs.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(Ct);
            Assert.All(rows, a => Assert.Equal((null, null, "Admin"), (a.ActorId, a.Ip, a.ActorRole)));
            Assert.False(await db.AuditLogs.AnyAsync(a => a.ActorId == adminId, Ct));
        });
    }

    [Theory]
    [InlineData("UPDATE app.audit_logs SET action = 'manipulado' WHERE actor_id = {0}")]
    [InlineData("UPDATE app.audit_logs SET actor_id = gen_random_uuid() WHERE actor_id = {0}")]
    [InlineData("UPDATE app.audit_logs SET entity_id = 'otro' WHERE actor_id = {0}")]
    [InlineData("UPDATE app.audit_logs SET after = '[]'::jsonb WHERE actor_id = {0}")]
    [InlineData("DELETE FROM app.audit_logs WHERE actor_id = {0}")]
    public async Task Even_with_the_anonymization_switch_on_only_anonymizing_is_allowed(string sql)
    {
        var (_, userId) = await factory.ClientWithRoleAsync(SystemRoles.Reader);
        await factory.WithDbAsync(async db => await db.Database.ExecuteSqlAsync(
            $"INSERT INTO app.audit_logs (occurred_at, actor_id, actor_role, action, entity_type, entity_id, after) VALUES (now(), {userId}, 'Admin', 'prueba', 'test', 'x', '{{\"a\":1}}'::jsonb)", Ct));

        var error = await Assert.ThrowsAsync<PostgresException>(() => factory.WithDbAsync(async db =>
        {
            // Como propietario (el rol de ejecución ni siquiera tiene UPDATE) y con el interruptor de la función.
            await using var tx = await db.Database.BeginTransactionAsync(Ct);
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('merienel.audit_anonymize', 'on', true)", Ct);
            await db.Database.ExecuteSqlRawAsync(sql, [userId], Ct);
        }));
        Assert.Equal("42501", error.SqlState);
    }

    private static Task<HttpResponseMessage> DeleteAccountAsync(HttpClient client) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new DeleteAccountRequest(StrongPassword)) }, Ct);
}
