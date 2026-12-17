using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MerienelBrief.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Anonimización de la auditoría al borrar una cuenta (RGPD, hallazgo A2 de SECURITY_REVIEW.md, ADR-034).
    /// <c>audit_logs</c> sigue siendo solo de inserción para todos, salvo dentro de
    /// <c>app.anonymize_audit_subject</c>: una función <c>SECURITY DEFINER</c> del propietario que solo vacía el
    /// actor y la IP de las filas del usuario, y el objeto y los datos de las filas sobre su cuenta. Un trigger por
    /// fila rechaza cualquier otro cambio, también desde esa función.
    /// </summary>
    public partial class AuditAnonymization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION app.audit_logs_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    -- Única excepción: la anonimización, que activa este ajuste local a su transacción.
                    IF TG_OP = 'UPDATE' AND current_setting('merienel.audit_anonymize', true) = 'on' THEN
                        RETURN NULL;
                    END IF;
                    RAISE EXCEPTION 'audit_logs es solo de inserción (% no permitido)', TG_OP
                        USING ERRCODE = 'insufficient_privilege';
                END;
                $$;

                CREATE FUNCTION app.audit_logs_anonymize_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.id IS DISTINCT FROM OLD.id
                        OR NEW.occurred_at IS DISTINCT FROM OLD.occurred_at
                        OR NEW.actor_role IS DISTINCT FROM OLD.actor_role
                        OR NEW.action IS DISTINCT FROM OLD.action
                        OR NEW.entity_type IS DISTINCT FROM OLD.entity_type
                        OR NEW.correlation_id IS DISTINCT FROM OLD.correlation_id
                        OR (NEW.actor_id IS NOT NULL AND NEW.actor_id IS DISTINCT FROM OLD.actor_id)
                        OR (NEW.ip IS NOT NULL AND NEW.ip IS DISTINCT FROM OLD.ip)
                        OR (NEW.entity_id IS DISTINCT FROM OLD.entity_id AND NEW.entity_id <> 'anonimizado')
                        OR (NEW.before IS NOT NULL AND NEW.before IS DISTINCT FROM OLD.before)
                        OR (NEW.after IS NOT NULL AND NEW.after IS DISTINCT FROM OLD.after)
                    THEN
                        RAISE EXCEPTION 'audit_logs: solo se permite anonimizar'
                            USING ERRCODE = 'insufficient_privilege';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER audit_logs_anonymize_only
                    BEFORE UPDATE ON app.audit_logs
                    FOR EACH ROW EXECUTE FUNCTION app.audit_logs_anonymize_only();

                CREATE FUNCTION app.anonymize_audit_subject(p_user_id uuid) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                    as_actor integer;
                    as_subject integer;
                BEGIN
                    PERFORM set_config('merienel.audit_anonymize', 'on', true);
                    UPDATE app.audit_logs SET actor_id = NULL, ip = NULL
                        WHERE actor_id = p_user_id;
                    GET DIAGNOSTICS as_actor = ROW_COUNT;
                    UPDATE app.audit_logs SET entity_id = 'anonimizado', before = NULL, after = NULL
                        WHERE entity_type = 'user' AND entity_id = p_user_id::text;
                    GET DIAGNOSTICS as_subject = ROW_COUNT;
                    PERFORM set_config('merienel.audit_anonymize', 'off', true);
                    RETURN as_actor + as_subject;
                END;
                $$;

                -- Solo el rol de ejecución (DatabaseRoles) y el propietario pueden llamarla.
                REVOKE ALL ON FUNCTION app.anonymize_audit_subject(uuid) FROM PUBLIC;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS app.anonymize_audit_subject(uuid);
                DROP TRIGGER IF EXISTS audit_logs_anonymize_only ON app.audit_logs;
                DROP FUNCTION IF EXISTS app.audit_logs_anonymize_only();

                CREATE OR REPLACE FUNCTION app.audit_logs_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_logs es solo de inserción (% no permitido)', TG_OP
                        USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                """);
        }
    }
}
