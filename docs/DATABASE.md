# Modelo de datos (PostgreSQL)

> Estado: **propuesta**. Se materializará con migraciones de EF Core 10 a partir del hito M1.

## Convenciones

- Nombres en `snake_case` (EFCore.NamingConventions). Esquemas: `app` (dominio), `identity` (ASP.NET Core Identity), `quartz` (JobStore).
- PK `uuid` generadas en aplicación con **UUID v7** (`Guid.CreateVersion7()`, ordenables por tiempo → buenos índices B-tree). Excepciones con PK natural compuesta (`daily_usage`, tablas puente).
- Fechas: `timestamptz` siempre en UTC; fechas editoriales/de uso como `date`.
- Campos de auditoría en entidades mutables: `created_at`, `created_by`, `updated_at`, `updated_by`. Concurrencia optimista con la columna de sistema `xmin`.
- Enums persistidos como `text` con `CHECK` (legibles en SQL y en backups; evitan migraciones por renumeración).
- Borrado: **lógico** (`deleted_at`) solo donde hay trazabilidad editorial (artículos, fuentes, categorías). Datos de usuario: borrado **físico** en cascada al eliminar cuenta (RGPD), salvo `audit_logs` (se anonimiza el actor).
- JSON (`jsonb`) solo para cargas no consultadas relacionalmente: salidas de IA validadas, payload bruto de fuente, desglose de puntuaciones.

## Diagrama (simplificado)

```
users ─┬─< user_roles >─ roles
       ├── user_preferences ─< user_preferred_categories >─ categories
       ├─< refresh_tokens
       ├─< daily_usage
       ├─< reading_sessions >── articles
       ├─< reading_history  >── articles
       ├─< saved_articles   >── articles
       └─< user_question_answers >── article_questions >── articles

content_sources ─< source_items >─ story_clusters        (cluster_id en source_items, ADR-025)
content_sources ─< source_items ─< topic_backlog          (efemérides)
articles ─< article_sources >─ source_items
articles ─< article_claims ─< claim_evidence >─ source_items
articles ─< article_sections, article_questions, editorial_reviews, quality_evaluations
categories ─< articles
daily_editions ─< daily_edition_articles >─ articles

content_generation_runs ─< ai_usage_records
audit_logs                                               (append-only por trigger)
quartz.qrtz_*                                            (JobStore de Quartz en clúster)
editorial_settings (clave/valor versionado)
```

## Tablas

### Identidad (`identity`)

ASP.NET Core Identity con `Guid` como clave. Se usan sus tablas (`users`, `roles`, `user_roles`, `user_claims`, `user_tokens`…) renombradas a snake_case. Campos añadidos a `users`: `display_name`, `time_zone` (IANA, default config), `time_zone_changed_at`, `pending_time_zone`, `pending_time_zone_effective_at` (cambio programado para la medianoche siguiente, M3), `created_at`, `last_login_at`, `deleted_at`, `blocked_at` y `blocked_reason` (≤ 500; bloqueo administrativo, M7). Esquema de Identity fijado en `Version1` (sin tablas de passkeys, ADR-021).

Roles iniciales: `Reader`, `Editor` (revisión editorial), `Admin` (todo, incl. usuarios y configuración).

| Tabla | Claves / restricciones | Índices |
|---|---|---|
| `identity.refresh_tokens` | `id` PK; `user_id` FK→users ON DELETE CASCADE; `token_hash` (SHA-256, hex), `family_id`, `created_at`, `expires_at`, `revoked_at`, `replaced_by_id`, `created_ip`, `user_agent`, `mfa_verified_at` (la sesión superó la verificación en dos pasos; se hereda al rotar, M10) | UNIQUE(`token_hash`); (`user_id`, `revoked_at`); (`family_id`) |
| `app.data_protection_keys` | `id` PK, `friendly_name`, `xml` | Claves de Data Protection (firman los enlaces de correo; ADR-022) |

### Preferencias

| Tabla | Columnas clave | Notas |
|---|---|---|
| `user_preferences` | `user_id` PK/FK→users ON DELETE CASCADE, `theme` (`System/Light/Dark`, texto), `font_scale_percent` (CHECK 90–150), `reduced_motion` | 1:1; se crea al registrarse |
| `user_preferred_categories` | (`user_id`, `category_id`) PK; FK→user_preferences y →categories, ambas en cascada | Solo filtran navegación |

Migración de M3: `AccountsAndSessions` (solo añade estas tablas y las dos columnas de `users`).

### Catálogo

| Tabla | Columnas clave | Restricciones / índices |
|---|---|---|
| `categories` | `id`, `slug`, `name`, `description`, `sort_order`, `is_enabled`, `accent_token`, `deleted_at` | UNIQUE(`slug`); índice (`is_enabled`, `sort_order`) |
| `content_sources` | `id`, `name`, `connector` (`Feed/WikimediaOnThisDay/WikidataOnThisDay`), `endpoint_url` (https; `{MM}`/`{DD}` en las efemérides de Wikimedia; endpoint SPARQL sin consulta en Wikidata), `homepage_url`, `language`, `license_type` (`Unverified/CcBy40/CcBySa40/Cc0/PublicDomain/OpenGovernment/Contracted/MetadataOnly`), `license_url`, `license_note`, `license_verified_at`, `license_verified_by`, `usage_mode` (`FullTextAllowed/SummaryOnly/MetadataOnly`), `reliability_tier` (1–3), `default_category_id`, `fetch_interval_minutes` (15–1440), `is_enabled`, `disabled_reason`, `last_fetched_at`, `last_succeeded_at`, `next_fetch_at`, `e_tag`, `last_modified`, `consecutive_failures`, `last_error`, auditoría, `xmin` | UNIQUE(`endpoint_url`); CHECK `ck_content_sources_enabled_requires_license`: `NOT is_enabled OR (license_type <> 'Unverified' AND license_verified_at IS NOT NULL)` |
| `source_items` | `id`, `source_id` FK (Restrict), `external_id`, `canonical_url`, `title`, `excerpt` (texto plano, nulo si `MetadataOnly`), `author`, `published_at`, `fetched_at`, `language`, `content_hash` (SHA-256 del texto normalizado), `metadata jsonb` (solo datos, p. ej. páginas de referencia de una efeméride), `status` (`New/Clustered/Used/Discarded`), `discard_reason`, `cluster_id` FK (SetNull) | UNIQUE(`source_id`, `external_id`); índice **no único** (`canonical_url`) (ADR-025); índices (`status`, `published_at`), (`content_hash`), (`fetched_at`) |
| `story_clusters` | `id`, `topic_label`, `category_id`, `first_seen_at`, `last_seen_at`, `item_count`, `status` (`Open/Closed`); triaje (M6): `triage_status` (`Pending/Selected/Discarded/Used`), `relevance numeric(4,3)`, `sensitive`, `triage_reason` (≤ 500), `triage_prompt_version`, `triaged_at` | Agrupa items de una misma historia; se cierra tras 72 h sin items nuevos. CHECK de `triage_status` y `relevance` 0–1; índice (`triage_status`, `relevance`). Una historia `Used` ya no se vuelve a triar |

Un item pertenece como mucho a un cluster, así que la relación es la columna `source_items.cluster_id` y no una tabla intermedia (ADR-025). La deduplicación por URL de los feeds se hace en la aplicación: dos efemérides distintas pueden citar la misma página de Wikipedia. Política de retención: `source_items` que no estén `Used` se purgan a los 30 días, y los clusters cerrados que se quedan vacíos también (`CleanupJob`).

### Artículos

| Tabla | Columnas clave | Restricciones / índices |
|---|---|---|
| `articles` | `id`, `slug`, `kind` (`News/Explainer/Brief`), `category_id` FK, `status` (`Discovered/Processing/PendingReview/Approved/Published/Rejected/Archived`), `headline`, `subheadline`, `summary`, `body_markdown` (sanitizado), `context`, `key_facts text[]` (máx. 5), `reading_time_seconds`, `hero_image_id`, `language`, `cluster_id` FK `story_clusters` (SetNull), `topic_id` FK `topic_backlog` (SetNull), `prompt_version` (≤ 200, versión compuesta de los prompts), `is_sensitive`, `quality_score numeric(5,4)`, `is_sample` (contenido de muestra para la landing, nunca entra en ediciones), `published_at`, `deleted_at`, auditoría, `xmin` | UNIQUE(`slug`); índice (`status`, `category_id`); `search_vector tsvector` **generada** (`STORED`, M8) con la configuración `app.es_unaccent` y pesos A titular · B subtítulo+resumen · C contexto+cuerpo, con índice GIN `ix_articles_search_vector` (no mapeada en EF; ADR-030); UNIQUE parciales (`cluster_id`) y (`topic_id`) `WHERE … IS NOT NULL`: un artículo por historia y por tema. Pendientes sin hito asignado (no entraron en M8): `topic_fingerprint`, `generation_run_id`, `ai_provider`/`ai_model` (el modelo de cada llamada ya está en `ai_usage_records`) |
| `article_sections` | `id`, `article_id` FK CASCADE, `position`, `heading`, `body_markdown` | UNIQUE(`article_id`, `position`) |
| `article_sources` | `id`, `article_id`, `position`, `role` (`Primary/Corroborating/Background`), `publisher`, `cited_title`, `cited_url` (https), `accessed_at`, `source_item_id` FK (SetNull, M6) | UNIQUE(`article_id`, `position`); URL repetida rechazada en dominio; una fuente `Primary` mínima por artículo `News` (validado en dominio). La cita completa se copia (ADR-024), así que sobrevive a la purga del item |
| `article_claims` | `id`, `article_id` FK CASCADE, `position`, `claim_text` (≤ 600), `importance` (`Key/Supporting`), `support_status` (`Pending/Supported/Partial/Unsupported/Contradicted`) | UNIQUE(`article_id`, `position`); CHECK de enums. `ArticleWorkflow` no deja aprobar ni publicar con una afirmación `Key` que no sea `Supported`/`Partial` con evidencia |
| `claim_evidence` | (`claim_id`, `source_item_id`) PK, `quote_snippet` (≤ 300 car., solo si la licencia permite extractos), `locator` (≤ 100, p. ej. `chars 120-188`) | FK a `article_claims` y `source_items` CASCADE (los items usados no se purgan). Trazabilidad afirmación→pasaje; como máximo 5 por afirmación |
| `article_questions` | `id`, `article_id`, `position`, `prompt`, `options text[]` (2–5), `correct_option`, `explanation` | CHECK `correct_option < cardinality(options)` |
| `topic_backlog` | `id`, `origin` (`AiProposal/Editor/Ephemeris/NewsContext`), `status` (`Proposed/Accepted/InProgress/Used/Discarded`), `title`, `summary`, `category_id`, `anniversary_month`, `anniversary_day`, `event_year`, `topic_fingerprint`, `reference_urls text[]` (1–10, https), `source_item_id` FK (SetNull), `last_used_at`; triaje (M6): `relevance numeric(4,3)`, `sensitive`, `triage_reason`, `triage_prompt_version`; auditoría, `xmin` | UNIQUE(`topic_fingerprint`); CHECK de fecha, de `relevance` 0–1 y `cardinality(reference_urls) >= 1`; índice GIN `gin_trgm_ops` sobre `title` (`pg_trgm`) para anti-repetición |
| `media_assets` | `id`, `storage_path`, `mime`, `width`, `height`, `alt_text`, `credit`, `license_type`, `license_url`, `source_url` | Imágenes solo con licencia registrada |

### Revisión y calidad

| Tabla | Columnas clave |
|---|---|
| `quality_evaluations` | `id`, `article_id` FK CASCADE, `run_id` FK `content_generation_runs` (SetNull), `evaluator` (`Rules/Ai/Human`), `scores jsonb` (por criterio y medidas), `overall_score numeric(5,4)`, `decision` (`AutoPublishable/NeedsReview/Reject`), `reasons text[]`, `prompt_version`, `created_at` — índices (`article_id`, `created_at`) y (`run_id`). Append-only en la aplicación: cada evaluación es una fila nueva |
| `editorial_reviews` | `id`, `article_id`, `reviewer_id` (nullable: procesos automáticos; `SET NULL` al borrar el usuario), `action` (`Process/SubmitForReview/Approve/Edit/Reject/RequestRegeneration/Publish/Archive`), `from_status`, `to_status`, `notes`, `diff jsonb`, `created_at` |

`articles.status` solo cambia mediante el servicio de dominio `ArticleWorkflow`, que valida transiciones y escribe `editorial_reviews` o `quality_evaluations`: siempre se puede responder "¿por qué se publicó/rechazó?".

### Ediciones

| Tabla | Columnas clave | Restricciones |
|---|---|---|
| `daily_editions` | `id`, `edition_date` (date, zona editorial), `number` (correlativo, UNIQUE), `status` (`Draft/Ready/Published/Archived`), `kind` (`Full/Reduced/Fallback`), `title`, `editor_note`, `prepared_at`, `published_at`, `archived_at`, `selection_rationale jsonb` (motivos de selección y exclusión, M7) | UNIQUE(`edition_date`); índice parcial UNIQUE (`status`) WHERE `status = 'Published'` → **solo una edición vigente** |
| `daily_edition_articles` | (`edition_id`, `article_id`) PK, `position`, `slot` (`Lead/News/Explainer/Brief`) | UNIQUE(`edition_id`, `position`); un artículo puede reaparecer en otra edición solo si `kind = Explainer` y la regla de repetición lo permite (dominio) |

### Lectura y biblioteca

| Tabla | Columnas clave | Restricciones / índices |
|---|---|---|
| `daily_usage` | (`user_id`, `usage_date`) PK, `consumed_seconds` CHECK 0..600, `last_credited_at`, `active_session_id`, `exhausted_at` | Sin `xmin`: se bloquea con `FOR UPDATE` (ADR-023). Purga a 13 meses (`Pipeline:DailyUsageRetentionMonths`, `CleanupJob`, M10) |
| `reading_sessions` | `id`, `user_id`, `article_id`, `edition_id`, `kind` (`DailyEdition/Archive`), `client_instance_id`, `usage_date`, `started_at`, `last_heartbeat_at`, `last_sequence`, `credited_seconds` | índice (`user_id`, `started_at` DESC); purga a 90 días (`CleanupJob`, M5) |
| `reading_history` | (`user_id`, `article_id`) PK, `first_read_at`, `last_read_at`, `total_seconds`, `completed` | índice (`user_id`, `last_read_at` DESC) |
| `saved_articles` | (`user_id`, `article_id`) PK, `saved_at` | |
| `user_question_answers` | `id`, `user_id`, `question_id`, `selected_option`, `is_correct`, `answered_at` | UNIQUE(`user_id`, `question_id`) — sin rankings |

### Procesos e IA

| Tabla | Columnas clave |
|---|---|
| `content_generation_runs` | `id`, `kind` (`Ingest/Cluster/Cleanup/Triage/Generate/Evaluate/PrepareEdition/PublishEdition`, CHECK), `trigger` (`Schedule/Manual/Retry`), `triggered_by`, `idempotency_key`, `status` (`Running/Succeeded/PartiallySucceeded/Failed/Skipped`), `started_at`, `finished_at`, `items_in`, `items_out`, `error_summary` (≤ 2000 car.), `details jsonb` — UNIQUE(`kind`, `idempotency_key`). Es el registro de ejecución y a la vez el cerrojo de idempotencia: un job solo trabaja si su `INSERT … ON CONFLICT DO NOTHING` inserta la fila (ADR-025). Claves: `schedule:{trigger}:{disparo UTC}` y `manual:{Idempotency-Key}`. Una fila `Running` de más de 120 min se marca `Failed` («Abandonada») antes de cada arranque |
| `ai_usage_records` | `id`, `run_id` FK (SetNull), `article_id` FK (SetNull), `provider`, `model`, `operation` (`Triage/ExtractFacts/Draft/VerifyClaims/Evaluate`), `input_tokens`, `output_tokens`, `cache_read_tokens`, `cache_write_tokens`, `estimated_cost_usd numeric(12,6)`, `latency_ms`, `status` (`Succeeded/Refused/InvalidOutput/Truncated/RateLimited/Transient/BudgetExceeded/Fatal`), `error_code`, `stop_reason`, `prompt_version`, `created_at` — índices (`created_at`) para el presupuesto diario/mensual, (`run_id`) para el tope por ejecución y (`article_id`). Una fila por llamada, también las fallidas y las que el presupuesto no dejó hacer (coste 0). Lo escribe el `IAiUsageLedger` en su propio contexto, para que el registro no dependa de que el pipeline guarde |
| `editorial_settings` | `key` PK, `value jsonb`, `version` (concurrencia optimista), `updated_at`, `updated_by` — una fila `editorial` con composición, calidad, presupuesto y generación; sin fila rigen los valores por defecto. Cada cambio genera `audit_logs` (M7) |
| `audit_logs` | `id` (bigint identity), `occurred_at`, `actor_id` (nullable tras anonimizar), `actor_role`, `action`, `entity_type`, `entity_id`, `before jsonb`, `after jsonb`, `ip`, `correlation_id` — **append-only**: el trigger `audit_logs_append_only` rechaza `UPDATE`, `DELETE` y `TRUNCATE` con `insufficient_privilege` (ADR-025). La única excepción es la anonimización al borrar una cuenta (M10, ADR-034): `app.anonymize_audit_subject(uuid)` activa la variable de sesión `merienel.audit_anonymize` y el trigger de fila `audit_logs_anonymize_only` solo deja poner a NULL `actor_id`, `ip`, `before` y `after` y cambiar `entity_id` por `anonimizado`. Actor `System` para acciones de los jobs y `Cli` para comandos de consola |

## Cambios respecto a la lista del brief

- **Añadidas:** `refresh_tokens`, `story_clusters` (dedupe y contraste), `article_sections`, `article_claims`/`claim_evidence` (trazabilidad por afirmación), `quality_evaluations` (separada de la revisión humana), `media_assets` (licencias de imágenes), `ai_usage_records` (coste por llamada), `editorial_settings`.
- **Descartadas en M5 (ADR-025):** `story_cluster_items` (basta `source_items.cluster_id`) y `scheduled_job_executions` (la idempotencia y el historial viven en `content_generation_runs`; Quartz ya registra los disparos en curso en `quartz.qrtz_fired_triggers`).
- **Users/Roles** se implementan con ASP.NET Core Identity en lugar de tablas propias (hash de contraseñas, bloqueo y tokens ya resueltos y auditados).

## Migraciones

- EF Core migrations en `MerienelBrief.Infrastructure`, aplicadas por un **contenedor/comando de migración explícito** (`dotnet MerienelBrief.Api.dll --migrate` o bundle de migraciones), nunca automáticamente al arrancar la API en producción.
- Esquema `quartz`: las tablas de Quartz.NET se generan con `Quartz.EntityFrameworkCore` (`AddQuartzTables`) en la migración `IngestionAndScheduling`. Se comprobó que columnas e índices (16) coinciden con el `tables_postgres.sql` oficial. Los schedulers arrancan con `SchemaProvisioning.Validate`: comprueban el esquema y no lo crean.
- `AiGenerationPipeline` (M6): tablas `article_claims`, `claim_evidence`, `quality_evaluations` y `ai_usage_records`, columnas de triaje en `story_clusters` y `topic_backlog`, y origen y calidad en `articles`. El valor por defecto de `story_clusters.triage_status` se corrigió a mano a `'Pending'`, porque EF generaba `''` y violaba su CHECK.
- `ArchiveAndSearch` (M8): extensión `unaccent` en el esquema `app`, configuración de búsqueda `app.es_unaccent` (copia de `spanish` con `unaccent` antes de `spanish_stem`), columna generada `articles.search_vector` e índice GIN. Es SQL a mano en la migración: el modelo de EF no cambia.
- **Roles de conexión (M9, ADR-031):**
  - El migrador conecta con el propietario (`POSTGRES_USER`) y, tras migrar, crea o actualiza el rol de ejecución `merienel_app` (`POSTGRES_APP_USER` y `POSTGRES_APP_PASSWORD`).
  - API y Worker usan ese rol: DML en `app`, `identity` y `quartz`, sin DDL. En `audit_logs` solo `SELECT` e `INSERT`; el historial de migraciones es de solo lectura.
  - `DatabaseRoleTests` lo comprueba.
- `AuditAnonymization` (M10, ADR-034): sustituye `app.audit_logs_append_only()` y crea `app.audit_logs_anonymize_only()` y `app.anonymize_audit_subject(uuid)` (`SECURITY DEFINER`, `search_path` fijo, sin `EXECUTE` para `PUBLIC`). El migrador concede `EXECUTE` al rol de ejecución; activar la variable a mano no basta, porque el trigger de fila sigue limitando qué columnas cambian.
- `SessionMfa` (M10, ADR-035): columna `identity.refresh_tokens.mfa_verified_at`. El secreto TOTP y los códigos de recuperación van en `identity.user_tokens`, cifrados con Data Protection (prefijo `dp1:`).
- **Copias (M9):** `pg_dump` diario en formato custom con `--no-owner --no-acl`, verificado con una restauración en una base temporal; restauración con `deploy/scripts/restore.sh` (`OPERATIONS.md` §5).
- Datos semilla: roles, 12 categorías y las fuentes iniciales de `SourceSeed` (migraciones `IngestionAndScheduling` y `WikidataEphemerides`; ver `CONTENT_PIPELINE.md` §2.2). Extensiones `pg_trgm` y `unaccent` (esta, de confianza: la crea el propietario de la base sin superusuario). Solo desarrollo y E2E: `--seed-dev-edition` y `--seed-dev-pipeline` (rechazados en Production; ADR-030). Sin contenido inventado en producción; los artículos de ejemplo de la landing se marcan `is_sample`.
