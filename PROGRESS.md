# Estado del proyecto

_Última actualización: 2026-12-15_

| Hito | Estado |
|---|---|
| M0 — Análisis y planificación | **Aprobado** por el propietario (2026-12-15) |
| M1 — Cimientos técnicos | **Completado** y fusionado en `main` (PR #1, CI en verde) |
| M2 — Identidad visual y sistema de diseño | **Completado en local** (rama `feature/m2-identidad-visual`), pendiente de revisión y commit del propietario |
| M3 — Autenticación y perfil | Pendiente de aprobación para empezar |

## M2 — Identidad visual y sistema de diseño (rama `feature/m2-identidad-visual`)

### Implementado y verificado
- **Marca:** `tools/brand/build_brand.py` (fontTools + Pillow) genera desde las fuentes OFL del proyecto el logotipo completo y compacto, el monograma (M serif + sector de 60°), `favicon.svg` (claro/oscuro), `favicon.ico` 16/32/48 (a 16 px sin «M»), `apple-touch-icon.png`, `icon-192/512.png`. `manifest.webmanifest`, `theme-color` por tema.
- **Tipografía:** Newsreader (normal e itálica) e Inter variables, autoalojadas desde `@fontsource-variable` (versiones exactas), subconjuntos latin/latin-ext, `font-display: swap`, preload de los dos archivos latinos; licencias OFL publicadas en `/fonts/licenses/`.
- **Tokens:** 12 acentos `--cat-*` por tema; script `check:contrast` (76 combinaciones ≥ 4.5:1, y coherencia de los dos bloques del tema oscuro), añadido al CI.
- **Componentes (`shared/ui`):** `wordmark`, `monogram`, `sector-dial`, `category-kicker`, `story-card`, `theme-toggle`, `site-header` (con salto al contenido), `site-footer`, `prose.css`. `ThemeService` (automático/claro/oscuro) y `theme-init.js` externo para aplicar el tema antes del primer pintado sin romper la CSP.
- **Páginas:** landing (portada, «El sexto de hora», principios, tres piezas marcadas «Muestra» con fuente enlazada y comprobada, categorías desde la API con `@defer`, cierre), «El concepto», borradores de privacidad y términos (marcados como borrador; faltan titular y contacto), 404. Títulos y meta descripción por ruta (`PageMetaStrategy`).
- **Prerender (ADR-007):** salida estática, 4 rutas prerenderizadas, resto CSR con `index.csr.html`; sin servidor Node. Hidratación sin scripts en línea (ADR-020).
- **Caddy:** `try_files {path} {path}/index.html /index.csr.html`; corregida la caché de ficheros con hash; caché para fuentes y marca; `no-cache` para HTML y `theme-init.js`. `robots.txt`.
- **CI:** contraste + E2E (Playwright, Chromium) en el job de frontend, con informe como artefacto si falla.

### Resultados reales de pruebas (2026-12-15)
- `npm test`: **19/19 correctas** (8 archivos).
- `npm run e2e`: **37/37 correctas**: 4 páginas × 4 anchos (360/768/1280/1920) × 2 temas sin violaciones axe `serious`/`critical` (WCAG 2.2 AA) ni desbordamiento horizontal ni errores de consola bajo la CSP de producción; prerender verificado sin JavaScript; títulos, tema persistente, salto al contenido y 404.
- `npm run check:contrast`: 76/76 combinaciones ≥ 4.5:1.
- `ng build` producción: 319 kB brutos / **87 kB transferidos** iniciales; 4 rutas prerenderizadas; ningún `<script>` en línea en el HTML generado.
- Stack Docker (`localhost:8080`, Caddy real): las 4 rutas públicas devuelven el HTML prerenderizado; `/no-existe` sirve el shell de cliente y muestra la 404; cabeceras de caché comprobadas con `curl`.
- **Lighthouse 13.8.0** (Chrome, sobre Docker), las 4 páginas en móvil y escritorio: **Rendimiento 100 · Accesibilidad 100 · Buenas prácticas 100 · SEO 100**.
- Revisión visual de las capturas a 360 y 1280 px en ambos temas; corregidos el salto de línea del menú a 360 px y el ancho de los filetes de cabecera y pie.

### Problemas encontrados y resueltos
- La réplica de eventos y la hidratación incremental (activas por defecto en Angular 22) inyectaban `<script>` en línea bloqueados por la CSP. No lo detectaban los E2E porque el servidor de pruebas no enviaba CSP; ahora la envía y las pruebas fallan ante errores de consola (ADR-020).
- El patrón de caché de M1 para ficheros con hash nunca coincidía (`.HASH.js` frente a `-HASH.js`).

### Pendiente / no verificado
- El job de E2E del CI no se ha ejecutado aún en GitHub (requiere el push del propietario).
- Privacidad y términos son **borradores**: falta el titular del servicio y el contacto, y la revisión legal.
- Lighthouse no está en el CI (ejecución manual documentada en `docs/TESTING.md`).

### Riesgos
- `npm` avisa de 4 dependencias con scripts de instalación sin aprobar (`esbuild`, `lmdb`, `msgpackr-extract`, `@parcel/watcher`), todas de la cadena de build de Angular; el build funciona. Conviene decidir la política `allowScripts` del proyecto.
- Las piezas de muestra de la landing son texto fijo comprobado a mano; se sustituirán por contenido real cuando exista la primera edición.

## M1 — Cimientos técnicos (rama `feature/m1-cimientos`)

### Implementado y verificado
- Solución .NET 10 (`backend/MerienelBrief.slnx`): Domain, Application, Infrastructure, Api, Worker + Domain.Tests y Api.IntegrationTests. Versiones de paquetes centralizadas (`Directory.Packages.props`), analizadores con avisos como errores.
- Dominio: `Category` (reglas de nombre, orden, habilitar/deshabilitar, borrado lógico) y `Slug`.
- Persistencia: EF Core 10 + Npgsql + snake_case, esquemas `app` e `identity`, ASP.NET Core Identity (usuario con zona horaria), auditoría `created_at/updated_at` por interceptor con `TimeProvider`, concurrencia `xmin`.
- Migración `InitialCatalogAndIdentity`: 12 categorías y 3 roles (`Reader`, `Editor`, `Admin`) sembrados.
- API: Serilog (JSON compacto en producción), ProblemDetails (incl. 404 y reglas de dominio → 422), Options validadas al arranque (`Database`, `Editorial:TimeZone` IANA), `/health/live` y `/health/ready` (BD), OpenAPI + Swagger UI solo en Development, `CategoriesController` (`GET /api/v1/categories`, ADR-017: controladores), modo `--migrate`.
- Worker: host con Serilog e infraestructura compartida (Quartz llega en M5; no se despliega todavía).
- Frontend Angular 22.3 (zoneless, standalone, signals, Vitest): tokens de diseño claro/oscuro, estilos base, mancheta provisional, portada provisional que lista categorías desde la API, proxy de desarrollo.
- Docker: imagen backend multi-etapa (targets `api`/`worker`, Debian con ICU/tzdata, usuario no root, healthcheck), imagen web (build Node 26 → Caddy 2.11) con cabeceras de seguridad y CSP, Compose del stack (postgres → migrator → api → web) y Compose de desarrollo (PostgreSQL + Mailpit). Logs con rotación.
- CI (`.github/workflows/ci.yml`): build y tests .NET, paquetes vulnerables, formato/tests/build/audit del frontend, build de las 3 imágenes, gitleaks sobre el historial.

### Resultados reales de pruebas (2026-12-15)
- Backend `dotnet test --solution MerienelBrief.slnx` (Debug y Release): **30/30 correctas** (Domain 18, integración 12 con PostgreSQL 17 en Testcontainers), ~34 s.
- Frontend `npm test`: **4/4 correctas** (3 archivos). `ng build` producción sin avisos; 227 kB brutos / 63 kB transferidos.
- Stack Docker desde BD vacía: migrator aplica migraciones y termina; `api` healthy; vía Caddy (`localhost:8080`): `/health/live` 200, `/api/v1/categories` 200 con 12 categorías, `/` 200, fallback SPA 200, cabeceras CSP/nosniff/referrer presentes; consola del navegador sin errores.
- `dotnet list package --vulnerable`: ninguno. `npm audit --omit=dev`: 0 vulnerabilidades.
- gitleaks sobre el árbol de trabajo: solo detecta `deploy/.env` (local, ignorado por git; es lo esperado).

### Pendiente / no verificado
- El workflow de CI no se ha ejecutado en GitHub (requiere el push del propietario).
- `docker-compose.dev.yml` se ha escrito pero solo se ha validado su sintaxis indirectamente; se usará en M3 (Mailpit).

### Riesgos y notas para M3
- **Passkeys de Identity (.NET 10):** el modelo depende de `IdentityOptions.Stores.SchemaVersion`. Al configurar Identity en M3 hay que fijar la versión de esquema explícitamente y comprobar con el test `Model_has_no_changes_missing_from_migrations` que la migración coincide.
- EF Core registra como `Error` la consulta del historial de migraciones en una BD nueva (comportamiento estándar de EF, no es un fallo).
- `GET /api/v1/categories` es anónimo; en M3 se aplicará deny-by-default con lista explícita de endpoints públicos.

## Decisiones abiertas
- ADR-013: detalle de la línea editorial retrospectiva/curiosidades — **discutir antes de M5**.
