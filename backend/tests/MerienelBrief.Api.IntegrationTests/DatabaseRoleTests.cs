using MerienelBrief.Api.IntegrationTests.Infrastructure;
using MerienelBrief.Infrastructure.Persistence;
using Npgsql;
using static MerienelBrief.Api.IntegrationTests.Infrastructure.AuthHelpers;

namespace MerienelBrief.Api.IntegrationTests;

/// <summary>
/// Rol de ejecución (M9, ADR-031): la API y el Worker conectan con un rol que solo maneja datos.
/// Aquí se prueba contra PostgreSQL real lo que puede y lo que no; que la aplicación entera funcione
/// con él lo prueba la E2E del stack completo, que ya conecta así.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DatabaseRoleTests(PostgresApiFactory factory)
{
    private const string InsufficientPrivilege = "42501";

    private static string NewRole() => $"merienel_app_{Guid.NewGuid():N}"[..30];

    private static string NewPassword() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));

    private Task EnsureAsync(string role, string password) =>
        factory.WithDbAsync(db => DatabaseRoles.EnsureRuntimeRoleAsync(db, role, password, CancellationToken.None));

    private async Task<NpgsqlConnection> OpenAsAsync(string role, string password)
    {
        var builder = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Username = role, Password = password, Pooling = false };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task The_runtime_role_reads_and_writes_data_in_every_schema()
    {
        var (role, password) = (NewRole(), NewPassword());
        await EnsureAsync(role, password);
        await using var connection = await OpenAsAsync(role, password);

        await using (var count = new NpgsqlCommand("SELECT count(*) FROM app.categories", connection))
        {
            Assert.True((long)(await count.ExecuteScalarAsync(Ct))! > 0);
        }

        // Permisos comprobados aunque no toquen filas: datos de la aplicación, identidad y Quartz.
        await ExecuteAsync(connection, "UPDATE app.categories SET name = name WHERE false");
        await ExecuteAsync(connection, "DELETE FROM identity.users WHERE false");
        await ExecuteAsync(connection, "DELETE FROM quartz.qrtz_locks WHERE false");
        // La auditoría admite inserciones (y su secuencia).
        Assert.Equal(1, await ExecuteAsync(connection,
            "INSERT INTO app.audit_logs (occurred_at, actor_role, action, entity_type, entity_id) VALUES (now(), 'System', 'role.test', 'test', 'runtime-role')"));
    }

    [Fact]
    public async Task The_runtime_role_anonymizes_audit_only_through_the_dedicated_function()
    {
        var (role, password) = (NewRole(), NewPassword());
        await EnsureAsync(role, password);
        await using var connection = await OpenAsAsync(role, password);

        await using (var call = new NpgsqlCommand("SELECT app.anonymize_audit_subject(gen_random_uuid())", connection))
        {
            Assert.Equal(0, (int)(await call.ExecuteScalarAsync(Ct))!);
        }

        // El interruptor que usa la función no le sirve de nada fuera de ella: sigue sin permiso de UPDATE.
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection,
            "SELECT set_config('merienel.audit_anonymize', 'on', false); UPDATE app.audit_logs SET ip = NULL"));
        Assert.Equal(InsufficientPrivilege, error.SqlState);
    }

    [Theory]
    [InlineData("CREATE TABLE app.intrusa (id int)")]
    [InlineData("DROP TABLE app.categories")]
    [InlineData("ALTER TABLE app.categories ADD COLUMN intrusa int")]
    [InlineData("TRUNCATE app.categories CASCADE")]
    [InlineData("CREATE SCHEMA intrusa")]
    [InlineData("UPDATE app.audit_logs SET action = 'manipulado'")]
    [InlineData("DELETE FROM app.audit_logs")]
    [InlineData("TRUNCATE app.audit_logs")]
    [InlineData("DELETE FROM app.__ef_migrations_history")]
    [InlineData("INSERT INTO app.__ef_migrations_history VALUES ('falsa', '10.0.0')")]
    [InlineData("DROP TRIGGER audit_logs_append_only ON app.audit_logs")]
    public async Task The_runtime_role_cannot_change_the_schema_or_tamper_with_audit_or_migrations(string sql)
    {
        var (role, password) = (NewRole(), NewPassword());
        await EnsureAsync(role, password);
        await using var connection = await OpenAsAsync(role, password);

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql));
        Assert.Equal(InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task Applying_it_again_is_idempotent_and_rotates_the_password()
    {
        var role = NewRole();
        var (first, second) = (NewPassword(), NewPassword());
        await EnsureAsync(role, first);
        await EnsureAsync(role, second);

        await using (var connection = await OpenAsAsync(role, second))
        {
            await ExecuteAsync(connection, "UPDATE app.categories SET name = name WHERE false");
        }

        var error = await Assert.ThrowsAsync<PostgresException>(() => OpenAsAsync(role, first));
        Assert.Equal("28P01", error.SqlState); // invalid_password
    }

    [Fact]
    public async Task It_refuses_the_schema_owner_and_short_passwords()
    {
        var owner = new NpgsqlConnectionStringBuilder(factory.ConnectionString).Username!;
        var error = await Assert.ThrowsAsync<PostgresException>(() => EnsureAsync(owner, NewPassword()));
        Assert.Contains("propietario", error.MessageText, StringComparison.Ordinal);

        await Assert.ThrowsAsync<ArgumentException>(() => EnsureAsync(NewRole(), "corta"));
    }
}
