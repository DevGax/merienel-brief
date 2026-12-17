using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Persistence;

/// <summary>
/// Rol de ejecución de la base de datos (M9, ADR-031). El migrador conecta con el propietario del esquema
/// (DDL) y, tras migrar, deja preparado un rol solo de datos con el que conectan la API y el Worker:
/// sin DDL, sin TRUNCATE y sin poder modificar ni borrar la auditoría ni el historial de migraciones.
/// Es idempotente: se aplica en cada <c>--migrate</c>, así las tablas nuevas reciben sus permisos.
/// </summary>
public static class DatabaseRoles
{
    /// <summary>Esquemas de la aplicación (EF y Quartz). <c>public</c> no se usa.</summary>
    public static readonly IReadOnlyList<string> Schemas = [AppDbContext.AppSchema, "identity", "quartz"];

    /// <summary>
    /// Crea o actualiza <paramref name="role"/> con <paramref name="password"/> y le concede solo DML.
    /// La contraseña viaja como parámetro (<c>set_config</c> local a la transacción) y se cita con
    /// <c>format('%L')</c>: no aparece en el texto de ninguna sentencia que PostgreSQL pueda registrar.
    /// </summary>
    public static async Task EnsureRuntimeRoleAsync(AppDbContext db, string role, string password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        if (password.Length < 16)
        {
            throw new ArgumentException("La contraseña del rol de ejecución debe tener al menos 16 caracteres.", nameof(password));
        }

        var schemas = string.Join(",", Schemas);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('merienel.runtime_role', {role}, true), set_config('merienel.runtime_password', {password}, true), set_config('merienel.runtime_schemas', {schemas}, true)",
            ct);
        await db.Database.ExecuteSqlRawAsync(EnsureRoleSql, ct);
        await tx.CommitAsync(ct);
    }

    private const string EnsureRoleSql = """
        DO $$
        DECLARE
            r text := current_setting('merienel.runtime_role');
            p text := current_setting('merienel.runtime_password');
            s text;
        BEGIN
            IF r = current_user THEN
                RAISE EXCEPTION 'El rol de ejecución no puede ser el propietario del esquema (%)', r;
            END IF;
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = r) THEN
                EXECUTE format('ALTER ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', r, p);
            ELSE
                EXECUTE format('CREATE ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', r, p);
            END IF;
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), r);
            EXECUTE format('REVOKE CREATE, TEMPORARY ON DATABASE %I FROM %I', current_database(), r);
            FOREACH s IN ARRAY string_to_array(current_setting('merienel.runtime_schemas'), ',') LOOP
                EXECUTE format('REVOKE ALL ON SCHEMA %I FROM %I', s, r);
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO %I', s, r);
                EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA %I FROM %I', s, r);
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO %I', s, r);
                EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO %I', s, r);
            END LOOP;
            -- Auditoría: solo leer y añadir (el trigger append-only queda como segunda barrera).
            EXECUTE format('REVOKE UPDATE, DELETE ON app.audit_logs FROM %I', r);
            -- Anonimizar la auditoría al borrar una cuenta solo es posible con esta función (ADR-034).
            IF to_regprocedure('app.anonymize_audit_subject(uuid)') IS NOT NULL THEN
                EXECUTE format('GRANT EXECUTE ON FUNCTION app.anonymize_audit_subject(uuid) TO %I', r);
            END IF;
            -- Historial de migraciones: solo el migrador lo escribe.
            EXECUTE format('REVOKE INSERT, UPDATE, DELETE ON app.__ef_migrations_history FROM %I', r);
        END
        $$;
        """;
}
