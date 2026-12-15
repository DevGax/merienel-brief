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

content_sources ─< source_items ─< story_cluster_items >─ story_clusters
articles ─< article_sources >─ source_items
articles ─< article_claims ─< claim_evidence >─ source_items
articles ─< article_sections, article_questions, editorial_reviews, quality_evaluations
categories ─< articles
daily_editions ─< daily_edition_articles >─ articles

content_generation_runs ─< ai_usage_records
scheduled_job_executions
audit_logs
editorial_settings (clave/valor versionado)
```

## Tablas

### Identidad (`identity`)

ASP.NET Core Identity con `Guid` como clave. Se usan sus tablas (`users`, `roles`, `user_roles`, `user_claims`, `user_tokens`…) renombradas a snake_case. Campos añadidos a `users`: `display_name`, `time_zone` (IANA, default config), `time_zone_changed_at`, `pending_time_zone`, `pending_time_zone_effective_at` (cambio programado para la medianoche siguiente, M3), `created_at`, `last_login_at`, `deleted_at`. Esquema de Identity fijado en `Version1` (sin tablas de passkeys, ADR-021).

Roles iniciales: `Reader`, `Editor` (revisión editorial), `Admin` (todo, incl. usuarios y configuración).

| Tabla | Claves / restricciones | Índices |
|---|---|---|
| `identity.refresh_tokens` | `id` PK; `user_id` FK→users ON DELETE CASCADE; `token_hash` (SHA-256, hex), `family_id`, `created_at`, `expires_at`, `revoked_at`, `replaced_by_id`, `created_ip`, `user_agent` | UNIQUE(`token_hash`); (`user_id`, `revoked_at`); (`family_id`) |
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
| `content_sources` | `id`, `name`, `kind` (`Rss/Api/Manual`), `endpoint_url`, `homepage_url`, `language`, `country`, `license_type` (`CcBy40/PublicDomain/OpenGovernment/Contracted/MetadataOnly/Unverified`), `license_url`, `license_verified_at`, `license_verified_by`, `usage_mode` (`FullTextAllowed/SummaryOnly/MetadataOnly`), `reliability_tier` (1–3), `default_category_id`, `fetch_interval_minutes`, `is_enabled`, `last_fetched_at`, `etag`, `last_modified`, `consecutive_failures`, `deleted_at` | UNIQUE(`endpoint_url`); CHECK: `is_enabled ⇒ license_type <> 'Unverified'` |
| `source_items` | `id`, `source_id` FK, `external_id`, `canonical_url`, `title`, `excerpt`, `author`, `published_at`, `fetched_at`, `language`, `content_hash` (normalizado), `raw_payload jsonb`, `status` (`New/Clustered/Used/Discarded`), `discard_reason` | UNIQUE(`source_id`, `external_id`); UNIQUE(`canonical_url`); índice (`status`, `published_at`); índice (`content_hash`) |
| `story_clusters` | `id`, `topic_label`, `first_seen_at`, `last_seen_at`, `category_id`, `relevance_score`, `status` | agrupa source_items de una misma noticia |
| `story_cluster_items` | (`cluster_id`, `source_item_id`) PK | |

`raw_payload` guarda solo lo que la licencia permite (`usage_mode`). Política de retención: `source_items` no usados se purgan a los 30 días (job de limpieza).

### Artículos

| Tabla | Columnas clave | Restricciones / índices |
|---|---|---|
| `articles` | `id`, `slug`, `kind` (`News/Explainer/Brief`), `category_id` FK, `status` (`Discovered/Processing/PendingReview/Approved/Published/Rejected/Archived`), `headline`, `subheadline`, `summary`, `body_markdown` (sanitizado), `context`, `key_facts text[]` (máx. 5), `reading_time_seconds`, `hero_image_id`, `language`, `story_cluster_id`, `topic_fingerprint`, `generation_run_id`, `ai_provider`, `ai_model`, `prompt_version`, `quality_score`, `is_sample` (contenido de muestra para la landing, nunca entra en ediciones), `published_at`, `deleted_at`, auditoría, `xmin` | UNIQUE(`slug`); índice (`status`, `category_id`); índice GIN `to_tsvector('spanish', headline ‖ summary ‖ body)` para búsqueda; índice (`topic_fingerprint`) |
| `article_sections` | `id`, `article_id` FK CASCADE, `position`, `heading`, `body_markdown` | UNIQUE(`article_id`, `position`) |
| `article_sources` | `id`, `article_id`, `position`, `role` (`Primary/Corroborating/Background`), `publisher`, `cited_title`, `cited_url` (https), `accessed_at`; `source_item_id` llega en M5 | UNIQUE(`article_id`, `position`); URL repetida rechazada en dominio; una fuente `Primary` mínima por artículo `News` (validado en dominio). Hasta M5 guarda la cita completa (ADR-024) |
| `article_claims` | `id`, `article_id`, `position`, `claim_text`, `importance` (`Key/Supporting`), `support_status` (`Supported/Partial/Unsupported/Contradicted`) | |
| `claim_evidence` | (`claim_id`, `source_item_id`) PK, `quote_snippet` (≤ 300 car., solo si licencia lo permite), `locator` | Trazabilidad afirmación→fuente |
| `article_questions` | `id`, `article_id`, `position`, `prompt`, `options text[]` (2–5), `correct_option`, `explanation` | CHECK `correct_option < cardinality(options)` |
| `topic_backlog` | `id`, `title`, `angle`, `category_id`, `origin` (`AiProposal/Editor/Ephemeris/NewsContext`), `status` (`Proposed/Accepted/InProgress/Used/Discarded`), `topic_fingerprint`, `last_used_at`, `reference_urls jsonb` | índice (`status`, `category_id`); índice GIN trigram sobre `title` (`pg_trgm`) para anti-repetición |
| `media_assets` | `id`, `storage_path`, `mime`, `width`, `height`, `alt_text`, `credit`, `license_type`, `license_url`, `source_url` | Imágenes solo con licencia registrada |

### Revisión y calidad

| Tabla | Columnas clave |
|---|---|
| `quality_evaluations` | `id`, `article_id`, `run_id`, `evaluator` (`Rules/Ai/Human`), `scores jsonb` (por criterio), `overall_score`, `decision` (`AutoPublishable/NeedsReview/Reject`), `reasons jsonb`, `created_at` |
| `editorial_reviews` | `id`, `article_id`, `reviewer_id` (nullable: procesos automáticos; `SET NULL` al borrar el usuario), `action` (`Process/SubmitForReview/Approve/Edit/Reject/RequestRegeneration/Publish/Archive`), `from_status`, `to_status`, `notes`, `diff jsonb`, `created_at` |

`articles.status` solo cambia mediante el servicio de dominio `ArticleWorkflow`, que valida transiciones y escribe `editorial_reviews` o `quality_evaluations`: siempre se puede responder "¿por qué se publicó/rechazó?".

### Ediciones

| Tabla | Columnas clave | Restricciones |
|---|---|---|
| `daily_editions` | `id`, `edition_date` (date, zona editorial), `number` (correlativo, UNIQUE), `status` (`Draft/Ready/Published/Archived`), `kind` (`Full/Reduced/Fallback`), `title`, `editor_note`, `prepared_at`, `published_at`, `archived_at`, `selection_rationale jsonb` | UNIQUE(`edition_date`); índice parcial UNIQUE (`status`) WHERE `status = 'Published'` → **solo una edición vigente** |
| `daily_edition_articles` | (`edition_id`, `article_id`) PK, `position`, `slot` (`Lead/News/Explainer/Brief`) | UNIQUE(`edition_id`, `position`); un artículo puede reaparecer en otra edición solo si `kind = Explainer` y la regla de repetición lo permite (dominio) |

### Lectura y biblioteca

| Tabla | Columnas clave | Restricciones / índices |
|---|---|---|
| `daily_usage` | (`user_id`, `usage_date`) PK, `consumed_seconds` CHECK 0..600, `last_credited_at`, `active_session_id`, `exhausted_at` | Sin `xmin`: se bloquea con `FOR UPDATE` (ADR-023) |
| `reading_sessions` | `id`, `user_id`, `article_id`, `edition_id`, `kind` (`DailyEdition/Archive`), `client_instance_id`, `usage_date`, `started_at`, `last_heartbeat_at`, `last_sequence`, `credited_seconds` | índice (`user_id`, `started_at` DESC); purga a 90 días (pendiente, M9) |
| `reading_history` | (`user_id`, `article_id`) PK, `first_read_at`, `last_read_at`, `total_seconds`, `completed` | índice (`user_id`, `last_read_at` DESC) |
| `saved_articles` | (`user_id`, `article_id`) PK, `saved_at` | |
| `user_question_answers` | `id`, `user_id`, `question_id`, `selected_option`, `is_correct`, `answered_at` | UNIQUE(`user_id`, `question_id`) — sin rankings |

### Procesos e IA

| Tabla | Columnas clave |
|---|---|
| `content_generation_runs` | `id`, `kind` (`Ingest/Cluster/Generate/Evaluate/PrepareEdition/Publish/Archive/Cleanup`), `trigger` (`Schedule/Manual/Retry`), `triggered_by`, `idempotency_key`, `status` (`Running/Succeeded/PartiallySucceeded/Failed/Skipped`), `started_at`, `finished_at`, `items_in`, `items_out`, `error_summary`, `details jsonb` — UNIQUE(`kind`, `idempotency_key`) |
| `ai_usage_records` | `id`, `run_id`, `article_id`, `provider`, `model`, `operation`, `input_tokens`, `output_tokens`, `cache_read_tokens`, `estimated_cost_usd numeric(12,6)`, `latency_ms`, `status`, `error_code`, `stop_reason`, `created_at` — índice (`created_at`) para presupuesto diario/mensual |
| `scheduled_job_executions` | `id`, `job_key`, `fire_instance_id`, `scheduled_fire_at`, `started_at`, `finished_at`, `status`, `attempt`, `error`, `run_id` — UNIQUE(`fire_instance_id`) |
| `editorial_settings` | `key` PK, `value jsonb`, `version`, `updated_at`, `updated_by` — umbrales, composición de edición, presupuestos IA; cada cambio genera `audit_logs` |
| `audit_logs` | `id` (bigint identity), `occurred_at`, `actor_id` (nullable tras anonimizar), `actor_role`, `action`, `entity_type`, `entity_id`, `before jsonb`, `after jsonb`, `ip`, `correlation_id` — **append-only** (sin UPDATE/DELETE por permisos de rol de BD) |

## Cambios respecto a la lista del brief

- **Añadidas:** `refresh_tokens`, `story_clusters`/`story_cluster_items` (dedupe y contraste), `article_sections`, `article_claims`/`claim_evidence` (trazabilidad por afirmación), `quality_evaluations` (separada de la revisión humana), `media_assets` (licencias de imágenes), `ai_usage_records` (coste por llamada), `editorial_settings`.
- **Users/Roles** se implementan con ASP.NET Core Identity en lugar de tablas propias (hash de contraseñas, bloqueo y tokens ya resueltos y auditados).

## Migraciones

- EF Core migrations en `MerienelBrief.Infrastructure`, aplicadas por un **contenedor/comando de migración explícito** (`dotnet MerienelBrief.Api.dll --migrate` o bundle de migraciones), nunca automáticamente al arrancar la API en producción.
- Esquema `quartz`: script SQL oficial de Quartz.NET para PostgreSQL versionado como migración.
- Datos semilla: roles y 12 categorías (migración de datos). Sin contenido inventado en producción; los artículos de ejemplo de la landing se marcan `is_sample`.
