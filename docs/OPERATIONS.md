# Operación en producción

Guía para desplegar y mantener MERIENEL BRIEF en un servidor propio con Docker. Todos los comandos se ejecutan desde la raíz del repositorio en el servidor. Para no repetir la línea de Compose:

```bash
alias mb='docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.prod.yml'
```

## 1. Requisitos del servidor

- Linux x86-64 con 2 vCPU y 4 GB de RAM como mínimo. Los límites de memoria por defecto suman unos 4 GB: PostgreSQL 1 GB, API 768 MB, Worker 768 MB, copia 512 MB y web 256 MB. Se ajustan con `POSTGRES_MEMORY_LIMIT` y `SERVICE_MEMORY_LIMIT`.
- Docker Engine 24 o posterior y Compose v2 **2.24.4 o posterior**. El overlay de producción usa `!override`.
- Un dominio con registro DNS A/AAAA hacia el servidor.
- Cortafuegos: entrada solo en 22 (SSH), 80 y 443 (TCP) y 443/UDP (HTTP/3). PostgreSQL, la API y el Worker no publican puertos.
- `openssl` y `git`.
- Hora sincronizada (NTP). El servidor es la autoridad del tiempo de lectura.
- Un proveedor SMTP real para los correos de verificación y contraseña.

## 2. Servicios

| Servicio | Qué hace | Salud |
|---|---|---|
| `postgres` | PostgreSQL 17 con el volumen `pgdata` | `pg_isready` |
| `migrator` | Aplica migraciones y prepara el rol de ejecución, luego termina. Es el único que usa el propietario de la base | Código de salida 0 |
| `api` | API ASP.NET Core con el rol `merienel_app` | `/health/ready` (interno) |
| `worker` | Jobs de Quartz: ingesta, IA, ediciones y limpieza | Latido en `/tmp/merienel-worker.alive`: scheduler en marcha y base accesible, de hace menos de 120 s |
| `web` | Caddy: TLS automático, cabeceras, SPA y proxy de `/api` | Admin de Caddy en `127.0.0.1:2019` |
| `backup` | Copia diaria verificada de la base | Proceso en marcha; `last-success` en la carpeta de copias |

Todos los contenedores tienen raíz de solo lectura, `cap_drop: ALL` y `no-new-privileges` (ADR-033). Los logs van a `json-file` con rotación de 10 MB × 5 ficheros por contenedor.

## 3. Primer despliegue

```bash
git clone <repo> merienel-brief && cd merienel-brief
git checkout <etiqueta de versión>
bash deploy/scripts/init-env.sh          # crea deploy/.env (600) con contraseñas, clave JWT y certificado de Data Protection
```

Edita `deploy/.env` y rellena lo que no se genera:

| Variable | Valor |
|---|---|
| `SITE_ADDRESS` | El dominio, p. ej. `brief.ejemplo.es`. Caddy pide el certificado a Let's Encrypt |
| `PUBLIC_BASE_URL` | `https://brief.ejemplo.es`. Va en los enlaces de los correos |
| `ACME_EMAIL` | Correo de avisos de Let's Encrypt |
| `INGESTION_CONTACT_URL` | URL https de contacto que se envía en el `User-Agent` de la ingesta |
| `SMTP_*` | Proveedor de correo real (`SMTP_SECURITY=StartTls` o `SslOnConnect`) |
| `AI_PROVIDER`, `ANTHROPIC_API_KEY` | Ver §4. Se puede empezar con `Disabled` |

Prepara la carpeta de copias, que pertenece al usuario 70 (postgres en Alpine), y arranca:

```bash
sudo install -d -o 70 -g 70 -m 700 deploy/backups
mb up -d --build --wait
mb ps
```

Comprueba:

- `curl -I https://brief.ejemplo.es` devuelve 200, con `strict-transport-security`.
- `curl -I http://brief.ejemplo.es` devuelve 308 a https.
- `mb logs migrator` incluye «Rol de ejecución merienel_app preparado».

**Primer administrador.** Regístrate en la web y verifica el correo. Después:

```bash
mb run --rm migrator --grant-role tu@correo.es Admin
```

La concesión queda en `audit_logs` con actor `Cli`. Los demás roles se dan desde *Administración → Usuarios*.

**Verificación en dos pasos (M10).** La mesa la exige a `Editor` y `Admin`. La primera vez que entres en `/admin`, la web te lleva a *Tu cuenta → Verificación en dos pasos*:

1. Pulsa «Configurar» y añade la clave a una app de autenticación (la de tu gestor de contraseñas, por ejemplo). En el móvil, el enlace la abre directamente.
2. Escribe el código de 6 dígitos y guarda los 10 códigos de recuperación fuera del servidor. Cada uno sirve una vez.

Si alguien pierde el móvil y los códigos, otro Admin la restablece en *Administración → Usuarios → Restablecer dos pasos*: se cierran sus sesiones y la vuelve a configurar al entrar. Si es el único Admin, entra con un código de recuperación; si tampoco los tiene, concede `Admin` a otra cuenta con `--grant-role` y restablécela desde ella.

**Fuentes.** En *Administración → Fuentes*: registra la licencia de cada fuente y habilítala (ver `CONTENT_PIPELINE.md`). Sin fuentes habilitadas no se genera nada, y el Worker publica la edición de respaldo.

## 4. Activar la IA

1. Crea una clave en la consola de Anthropic (es una cuenta distinta de una suscripción de claude.ai) y fija los límites de gasto en la consola.
2. En `deploy/.env`: `AI_PROVIDER=Anthropic`, `ANTHROPIC_API_KEY=…`, el modelo (`AI_MODEL`) y los límites de `AI_*`. Para una primera versión barata (M10, ADR-036): `AI_MODEL=claude-haiku-5-5`, `AI_BUDGET_DAILY_USD=0.25` y `AI_BUDGET_MONTHLY_USD=3`. Estimaciones de coste en `AI_INTEGRATION.md` §3.
3. Ejecuta `mb up -d worker`. Solo el Worker recibe la clave.
4. Comprueba el gasto en *Administración → Ejecuciones* y en `ai_usage_records`.

La aprobación automática sigue desactivada hasta calibrar (`AI__Quality__AutoApprove`, ADR-028).

## 5. Copias de seguridad y restauración

**Automáticas.** El servicio `backup` hace cada día a las `BACKUP_TIME_UTC` (02:30 UTC por defecto):

- Un `pg_dump` en formato custom, con su suma SHA-256.
- Una **prueba de restauración** en una base temporal que comprueba migraciones y datos esenciales (`BACKUP_VERIFY=true`).
- Borra las copias de más de `BACKUP_RETENTION_DAYS` días (14 por defecto).

Si falla, se ve en `mb logs backup`. La fecha del último éxito está en `deploy/backups/last-success`.

**Manual** (por ejemplo, antes de actualizar):

```bash
mb exec backup sh /backup/backup.sh
ls -l deploy/backups/
```

**Verificar una copia** sin tocar la base en uso:

```bash
mb exec backup sh /backup/verify-restore.sh /backups/merienel-AAAAMMDDTHHMMSSZ.dump
```

**Restaurar** (sustituye todos los datos):

```bash
bash deploy/scripts/restore.sh merienel-AAAAMMDDTHHMMSSZ.dump
```

El script:

1. Pide escribir `RESTAURAR`.
2. Para web, API y Worker.
3. Comprueba la suma y restaura en una sola transacción.
4. Arranca de nuevo. El migrador vuelve a crear el rol de ejecución y sus permisos, porque las copias no llevan propietarios ni permisos.

La recuperación completa (copia → borrar → stack nuevo → restaurar) la prueba CI en cada cambio con `deploy/scripts/test-backup-restore.sh`. Ese script se niega a correr con el overlay de producción.

**Copias fuera del servidor (obligatorio).** Las copias del disco no sobreviven a la pérdida del servidor y contienen datos personales. Cópialas cada día a otro sitio **cifradas**, por ejemplo:

```bash
# cron diario después de la copia
age -r <clave pública> deploy/backups/merienel-$(date -u +%Y%m%d)*.dump > /ruta/remota/merienel-$(date -u +%F).dump.age
```

o con `restic` o `borg` y repositorio cifrado. Guarda también `deploy/.env` cifrado y aparte: sin el certificado de Data Protection, los tokens de correo pendientes no se pueden validar. Las cuentas y los datos no dependen de él.

**Ensayo trimestral:** restaura la última copia externa en una máquina aparte con el procedimiento anterior.

## 6. Actualizar y volver atrás

```bash
mb exec backup sh /backup/backup.sh               # copia previa
git fetch --tags && git checkout <nueva etiqueta>
mb up -d --build --wait                            # el migrador aplica las migraciones nuevas antes que la API
```

Lee antes el `CHANGELOG.md`: las notas de actualización indican variables nuevas. Ejecuta `bash deploy/scripts/init-env.sh`, que solo rellena las vacías.

**Al pasar a M10 (Caddy sin root, ADR-037).** Caddy corre ahora con el usuario 10001. Los volúmenes `caddy_data` y `caddy_config` creados con una versión anterior son de root: antes de `mb up`, cámbiales el dueño una vez (sustituye `merienel` por tu `COMPOSE_PROJECT_NAME`):

```bash
docker run --rm --user 0 --entrypoint chown -v merienel_caddy_data:/data -v merienel_caddy_config:/config merienel/web:local -R 10001:10001 /data /config
```

Los volúmenes nuevos ya nacen con el dueño correcto.

**Volver atrás:**

- Si la versión nueva **no** tenía migraciones: `git checkout <etiqueta anterior> && mb up -d --build --wait`.
- Si **sí** tenía: vuelve a la etiqueta anterior y restaura la copia previa (§5). Las migraciones no se revierten en producción.

## 7. Logs y monitorización

- Logs: `mb logs -f api worker` (JSON de Serilog). Se rotan solos (10 MB × 5 por contenedor).
- Estado: `mb ps`. Todos los servicios deben estar `healthy`, menos `migrator`, que termina con `Exited (0)`.
- Monitor externo: comprobar `https://<dominio>/` cada minuto con cualquier servicio de *uptime*, y avisar si `deploy/backups/last-success` tiene más de 26 horas.
- En la aplicación: *Administración → Resumen* muestra avisos (edición no preparada, fuentes caídas, presupuesto de IA) y *Ejecuciones* el historial de jobs.

## 8. Rotación de secretos

| Secreto | Cómo rotarlo | Efecto |
|---|---|---|
| `JWT_SIGNING_KEY` | Nuevo valor (`openssl rand -base64 48`) y `mb up -d api` | Los access tokens en curso (≤ 10 min) dejan de valer; las sesiones se renuevan solas con el refresh token |
| Certificado de Data Protection | Mueve los valores actuales a `DATA_PROTECTION_PREVIOUS_CERT_*`, vacía `DATA_PROTECTION_CERT_*`, ejecuta `init-env.sh` y luego `mb up -d api` | Las claves nuevas se cifran con el certificado nuevo; las viejas se siguen leyendo con el anterior. Quita el anterior cuando pasen 90 días (vida de las claves) |
| `POSTGRES_APP_PASSWORD` | Nuevo valor y `mb up -d --wait`: el migrador cambia la contraseña del rol y la API y el Worker se recrean | Corte de segundos |
| `POSTGRES_PASSWORD` (propietario) | `mb exec postgres psql -U merienel -c "ALTER ROLE merienel PASSWORD '…'"`, actualiza `.env` y `mb up -d --wait` | Solo afecta al migrador y a la copia |
| `ANTHROPIC_API_KEY` | Nueva clave en la consola, `.env`, `mb up -d worker`; revoca la vieja | Ninguno |
| `SMTP_PASSWORD` | `.env` y `mb up -d api` | Ninguno |

Si se sospecha que alguien ha robado sesiones, rota `JWT_SIGNING_KEY` y bloquea o cambia la contraseña de las cuentas afectadas: eso revoca sus sesiones.

## 9. Incidencias

| Síntoma | Qué mirar | Acción |
|---|---|---|
| La web no carga | `mb ps`, `mb logs web` | Si es el certificado, revisa DNS y puertos 80/443 (Let's Encrypt necesita el 80). Caddy reintenta solo |
| `api` *unhealthy* | `mb logs api` | Normalmente es la base: revisa `mb logs postgres` y el espacio en disco |
| `worker` *unhealthy* | `mb logs worker` | El latido falla si Quartz está parado o no hay base. `mb restart worker`. Los jobs perdidos se recuperan (*misfire*) |
| La IA falla o se agota el presupuesto | *Administración → Ejecuciones*, `ai_usage_records` | El sistema publica la edición de respaldo; no hace falta intervenir. Ajusta límites o `AI_PROVIDER=Disabled` |
| No hay edición de hoy | *Administración → Ediciones* | «Preparar» y «Publicar» a mano (quedan auditados) |
| Disco lleno | `df -h`, `du -sh deploy/backups /var/lib/docker` | Baja `BACKUP_RETENTION_DAYS` y ejecuta `docker system prune` (solo imágenes sin usar) |
| Copia fallida | `mb logs backup` | Ejecuta la manual y mira el error de `pg_dump` o de la verificación |

## 10. Retención de datos

| Dato | Retención | Dónde |
|---|---|---|
| Sesiones de lectura | 90 días (`Pipeline:ReadingSessionRetentionDays`) | `CleanupJob` (03:30) |
| Entradas de fuentes no usadas | 30 días (`Pipeline:SourceItemRetentionDays`) | `CleanupJob` |
| Refresh tokens | 30 días desde el login (absoluto); se purgan 7 días después de caducar | `CleanupJob` |
| Uso diario agregado (`daily_usage`) | 13 meses (`Pipeline:DailyUsageRetentionMonths`) | `CleanupJob` (M10) |
| Auditoría | Indefinida (append-only). Al borrar una cuenta se anonimizan sus filas (ADR-034) | `audit_logs` |
| Logs de contenedor | 50 MB por contenedor | Docker `json-file` |
| Copias locales | `BACKUP_RETENTION_DAYS` (14) | `deploy/backups` |
| Copias externas | Las decide el propietario (recomendado: 30 diarias y 12 mensuales) | Fuera del servidor |
