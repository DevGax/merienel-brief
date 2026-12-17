# Manual: ejecutar MERIENEL BRIEF y probarlo

Guía práctica para levantar la aplicación en un equipo propio y comprobar que funciona, sin gastar nada en IA. Para un servidor con dominio y TLS, ver [OPERATIONS.md](OPERATIONS.md). Para el detalle de cada prueba automática, [TESTING.md](TESTING.md).

## 1. Requisitos

| Para | Necesitas |
|---|---|
| Ejecutar la aplicación en Docker | Docker con Compose ≥ 2.24.4 y `bash` con `openssl` (en Windows, Git Bash) |
| Pruebas del backend | SDK de .NET 10.0.405 o posterior en la banda 10.0, y Docker en marcha (Testcontainers) |
| Pruebas del frontend | Node.js ^22.22.3, ^24.15.0 o ≥ 26; la primera vez, `npx playwright install chromium` |

La primera construcción de las imágenes descarga las imágenes base (.NET, Node, Go, Caddy, PostgreSQL) y tarda varios minutos.

## 2. Qué modo elegir

| Modo | Para qué | Contenido | IA |
|---|---|---|---|
| **A. Demo completa** (recomendado) | Probar todo: lectura, límite de diez minutos, archivo, mesa de redacción y pipeline | Edición de ayer sembrada + cuatro efemérides que el pipeline convierte en la edición de hoy | Proveedor guionizado: sin red y sin coste |
| B. Demo de lectura | Ver la experiencia del lector rápido | Edición de demostración de hoy | Desactivada |
| C. Desarrollo | Cambiar código con recarga en caliente | Lo que siembres | Desactivada o guionizada |
| D. Producción | Servidor real | El que genere el pipeline | Anthropic, de pago — [OPERATIONS.md](OPERATIONS.md) |

El proveedor guionizado (`Scripted`) redacta a partir del propio dossier: sirve para recorrer el flujo, no para juzgar la calidad. En `Production` está prohibido y el Worker no arranca con él.

## 3. Modo A: demo completa

Usa su propio fichero de entorno y su propio nombre de proyecto, así que no toca otro stack que tengas levantado.

### 3.1 Preparar `deploy/.env.demo`

Desde la raíz del repositorio, en Git Bash:

```bash
bash deploy/scripts/init-env.sh deploy/.env.demo     # contraseñas, clave JWT y certificado; no imprime secretos
f=deploy/.env.demo
sed -i -e 's|^COMPOSE_PROJECT_NAME=.*|COMPOSE_PROJECT_NAME=merienel-demo|' \
       -e 's|^WEB_PORT=.*|WEB_PORT=8090|' \
       -e 's|^PUBLIC_BASE_URL=.*|PUBLIC_BASE_URL=http://localhost:8090|' \
       -e 's|^INTERNAL_SUBNET=.*|INTERNAL_SUBNET=172.29.0.0/24|' \
       -e 's|^INGESTION_CONTACT_URL=.*|INGESTION_CONTACT_URL=https://github.com/DevGax/merienel-brief|' "$f"
printf 'MAILPIT_PORT=8026\nE2E_ADMIN_EMAIL=admin.demo@example.com\nE2E_ADMIN_PASSWORD=\n' >> "$f"
```

Abre `deploy/.env.demo` y pon en `E2E_ADMIN_PASSWORD` una contraseña de al menos 12 caracteres: es la del Admin de la demo. El fichero está en `.gitignore`.

Puertos y subred distintos de los de `deploy/.env` (8080, 8025 y 172.28.0.0/24) para que ambos stacks convivan. Si no tienes otro levantado, da igual.

### 3.2 Levantar

En PowerShell, un atajo para no repetir los ficheros:

```powershell
function demo { docker compose --env-file deploy/.env.demo -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml -f deploy/docker-compose.e2e.yml @args }
```

En Git Bash: `demo() { docker compose --env-file deploy/.env.demo -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml -f deploy/docker-compose.e2e.yml "$@"; }`

```powershell
demo up -d --build --wait
demo ps
```

Todos los servicios deben estar `healthy`, salvo `migrator`, que termina con código 0 tras migrar y sembrar.

| Dirección | Qué es |
|---|---|
| http://localhost:8090 | La aplicación |
| http://localhost:8026 | Mailpit: aquí llegan los correos de verificación y de contraseña; nada sale a Internet |

### 3.3 Generar y publicar la edición de hoy

1. Entra en http://localhost:8090/entrar con `admin.demo@example.com` y tu contraseña.
   - Desde M10, la mesa exige verificación en dos pasos. La primera vez, al ir a `/admin` te lleva a *Tu cuenta → Verificación en dos pasos*. Pulsa «Configurar», añade la clave a una app de autenticación del móvil (o a la de tu gestor de contraseñas), escribe el código y guarda los códigos de recuperación.
   - A partir de ahí, cada vez que entres te pedirá el código después de la contraseña.
2. Ve a `/hoy`: verás la edición sembrada con fecha de ayer. Apunta el titular.
3. **Ajustes** (`/admin/ajustes`): marca «Aprobar automáticamente lo que supere el umbral», pon «Efemérides» a 4 y guarda.
4. **Ejecuciones** (`/admin/ejecuciones`): elige cada job y pulsa «Ejecutar ahora», en este orden, esperando a que cada uno termine («Actualizar»): `triage` → `generate` → `evaluate` → `publish-edition`.
   - Si responde que el planificador no está listo, espera unos segundos: el Worker aún está registrando los jobs.
5. Vuelve a `/hoy`: hay una edición nueva con las cuatro efemérides, y la de ayer está en `/archivo`.

Sin aprobación automática, las piezas se quedan en **Artículos** para revisarlas a mano: verificar, aprobar, y después `prepare-edition` y `publish-edition`.

En este modo los disparos programados están desactivados: el pipeline solo avanza cuando lo lanzas tú.

### 3.4 Parar y limpiar

```powershell
demo down        # para y conserva los datos
demo down -v     # borra también la base, para empezar de cero
```

## 4. Modo B: demo de lectura

```bash
bash deploy/scripts/init-env.sh                      # deploy/.env; añade a mano INGESTION_CONTACT_URL (https)
docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml up -d --build --wait
```

http://localhost:8080 con la edición de demostración de hoy y Mailpit en http://localhost:8025. Para usar la mesa de redacción, regístrate, confirma el correo en Mailpit y date el rol:

```powershell
docker compose --env-file deploy/.env -f deploy/docker-compose.yml -f deploy/docker-compose.mailpit.yml run --rm migrator --grant-role tu@correo.com Admin
```

Si tu `deploy/.env` es anterior a M9 y falta `POSTGRES_APP_PASSWORD`, vuelve a ejecutar `init-env.sh`: rellena lo que falta y no cambia lo que ya tiene valor.

## 5. Modo C: desarrollo

Ver [README.md](../README.md#desarrollo-local): PostgreSQL y Mailpit en Docker, la API con `dotnet run` en :5080 (Swagger en `/swagger`) y Angular con `npm start` en :4200. El Worker se arranca igual, con `dotnet run --project src/MerienelBrief.Worker`. Para el pipeline sin coste, `AI__Provider=Scripted` en sus user-secrets o variables de entorno.

## 6. Pruebas automáticas

| Qué | Comando | Tiempo aprox. | Necesita |
|---|---|---|---|
| Backend: unitarias e integración (PostgreSQL real) | `cd backend; dotnet test --solution MerienelBrief.slnx` | 3–5 min | Docker |
| Solo una clase | `cd backend; dotnet test --project tests/MerienelBrief.Api.IntegrationTests -- --filter-class "*SessionTests"` | < 1 min | Docker |
| Frontend: unitarias | `cd frontend; npm test` | < 1 min | — |
| Formato y contraste de colores | `cd frontend; npm run format:check; npm run check:contrast` | segundos | — |
| E2E con API simulada (incluye accesibilidad en 4 anchos y rendimiento) | `cd frontend; npx ng build; npm run e2e` | 5 min | Chromium de Playwright |
| E2E contra el stack real (registro con correo real, pipeline completo) | `cd frontend; npm run e2e:fullstack` | 1–2 min | El modo A levantado: ver abajo |
| Copia y restauración completas | `bash deploy/scripts/test-backup-restore.sh` | 2 min | Stack levantado con `deploy/.env` |

Las pruebas de backend que llaman a la API de Anthropic o a las fuentes reales se **omiten** salvo que actives `MERIENEL_LIVE_AI=1` o `MERIENEL_LIVE_SOURCES=1`; la primera es de pago ([TESTING.md](TESTING.md) §5 bis).

**E2E contra la demo.** La configuración apunta por defecto a :8080 y Mailpit a :8025 (variables `FULLSTACK_URL` y `MAILPIT_URL`); contra el modo A, en PowerShell:

```powershell
$env:FULLSTACK_URL='http://localhost:8090'; $env:MAILPIT_URL='http://localhost:8026'
$env:E2E_ADMIN_EMAIL='admin.demo@example.com'; $env:E2E_ADMIN_PASSWORD='<la de deploy/.env.demo>'
cd frontend; npm run e2e:fullstack
```

La prueba del pipeline necesita una demo recién levantada (`demo down -v` y `demo up`): publica la edición de hoy y, si ya se publicó, no tiene nada que hacer.

Un informe HTML de cada ejecución queda en `frontend/playwright-report*` (`npx playwright show-report`).

## 7. Pruebas manuales recomendadas

Sobre el modo A. Para repetir las de tiempo, usa una cuenta nueva: el presupuesto es de 600 s por usuario y día.

### Cuenta

| # | Haz | Debe pasar |
|---|---|---|
| 1 | Regístrate con una contraseña corta o común | Error en el campo, sin crear la cuenta |
| 2 | Regístrate bien e intenta entrar sin confirmar | Te ofrece reenviar la confirmación |
| 3 | Abre el correo en Mailpit y pulsa el enlace | Cuenta confirmada; ya puedes entrar |
| 4 | Falla la contraseña 5 veces | La cuenta se bloquea; «He olvidado mi contraseña» y el enlace de Mailpit la desbloquean |
| 5 | Registra el mismo correo otra vez | La misma respuesta que la primera vez: no revela que existe |
| 6 | Cambia la contraseña desde el perfil con otra sesión abierta en otro navegador | La otra sesión se cierra; la actual sigue |
| 6a | Activa la verificación en dos pasos en el perfil, sal y vuelve a entrar | Tras la contraseña pide el código; uno erróneo da error y el de la app entra |
| 6b | Entra con un código de recuperación y luego intenta usarlo otra vez | La primera vez entra; la segunda no |

### Lectura y límite de diez minutos

| # | Haz | Debe pasar |
|---|---|---|
| 7 | Abre `/hoy` y una pieza | El reloj empieza a descontar desde 10:00 |
| 8 | Cambia de pestaña o minimiza un rato | El reloj se para y sigue al volver; el tiempo fuera no cuenta |
| 9 | Deja la pieza abierta sin tocar nada más de un minuto | Se pausa por inactividad |
| 10 | Abre otra pieza en una segunda pestaña | Solo una descuenta; la otra ofrece «Leer aquí» |
| 11 | Agota los diez minutos | Te lleva a `/cierre` y ya no puedes abrir piezas hasta mañana |
| 12 | Con el tiempo agotado, borra cookies y almacenamiento del sitio y vuelve a entrar | Sigue agotado: el tiempo lo lleva el servidor |
| 13 | Cambia las preferencias de secciones en el perfil | Cambia lo que ves; la edición es la misma para todos |

### Archivo, guardados, cuestionario y búsqueda

| # | Haz | Debe pasar |
|---|---|---|
| 14 | Abre `/archivo` y la edición de ayer | Se lee; con la política «presupuesto compartido» descuenta de los mismos diez minutos |
| 15 | En **Ajustes**, cambia la política del archivo a «sin límite» y vuelve | El archivo se lee sin reloj |
| 16 | Guarda una pieza y ve a `/biblioteca` | Aparece y lleva de vuelta a la pieza |
| 17 | Responde el cuestionario de una pieza, cambia la respuesta y recarga | Cuenta solo la primera respuesta y se recuerda |
| 18 | Busca «penicilina» (edición de hoy) y «jeroglificos» (archivo) sin tildes | Encuentra las piezas; la consulta queda en la URL |

### Mesa de redacción y permisos

| # | Haz | Debe pasar |
|---|---|---|
| 19 | Rechaza una pieza sin nota | No te deja: la nota es obligatoria |
| 20 | Da a una cuenta el rol `Editor` (`--grant-role … Editor`) y entra con ella | Ve Artículos, Ediciones y Ejecuciones, pero no Ajustes, Usuarios ni Fuentes, y no puede lanzar jobs |
| 21 | Con una cuenta lectora, ve a `/admin` | No entra |
| 21a | Da el rol `Editor` a una cuenta sin verificación en dos pasos y ve a `/admin` | Te lleva al perfil para activarla; después entra |
| 21b | Como Admin, en **Usuarios**, pulsa «Restablecer dos pasos» en otra cuenta | Esa cuenta pierde la verificación y sus sesiones se cierran |
| 21c | Borra una cuenta que un Admin bloqueó antes y mira **Auditoría** | Las filas sobre ella aparecen como «anonimizado» y hay una de `account.deleted` |
| 22 | Abre **Auditoría** tras hacer cambios | Cada acción de administración aparece con actor y fecha |
| 23 | Guarda ajustes en dos pestañas a la vez | La segunda avisa de que otra persona los ha cambiado y ofrece recargar |
| 24 | Bloquea una cuenta desde **Usuarios** | Esa cuenta no puede entrar |

### Interfaz

| # | Haz | Debe pasar |
|---|---|---|
| 25 | Cambia el sistema a modo oscuro y usa el botón de tema de la cabecera | Por defecto sigue al sistema; el botón alterna sistema → claro → oscuro, con contraste suficiente en ambos |
| 26 | Prueba a 360 px (herramientas del navegador, modo móvil) | Sin scroll horizontal |
| 27 | Recorre una pieza y la mesa solo con teclado (Tab, Intro, Esc) | Todo se alcanza y el foco se ve |

### Operación

| # | Haz | Debe pasar |
|---|---|---|
| 28 | `demo exec backup sh /backup/backup.sh` | Crea una copia en `deploy/backups` con su `.sha256` y la verifica restaurándola |
| 29 | `demo stop worker`, espera, `demo start worker` | La lectura sigue funcionando sin el Worker; al volver, retoma los jobs |
| 30 | `demo logs api --tail 50` | Logs estructurados, sin contraseñas ni tokens |

## 8. Problemas frecuentes

| Síntoma | Causa y solución |
|---|---|
| `Falta POSTGRES_APP_PASSWORD` u otra variable | `.env` anterior a M9: ejecuta otra vez `init-env.sh` |
| `Falta INGESTION_CONTACT_URL` | Ponle una URL `https` que identifique el proyecto |
| `Pool overlaps with other one on this address space` | Otro stack usa la misma `INTERNAL_SUBNET`: cambia la subred |
| `port is already allocated` | Cambia `WEB_PORT` o `MAILPIT_PORT` |
| La API o el Worker no arrancan | `demo logs api` o `demo logs worker`: casi siempre es una variable vacía del `.env`; `init-env.sh` genera los secretos y el certificado de Data Protection |
| Las pruebas del backend fallan al empezar | Docker no está en marcha (Testcontainers lo necesita) |
| «Ejecutar ahora» responde 503 | El Worker aún no ha registrado los jobs: espera unos segundos |
| En Windows, `init-env.sh` falla con rutas raras | Ejecútalo con Git Bash (`bash deploy/scripts/init-env.sh`), no con WSL ni PowerShell |
