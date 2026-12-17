# UX / UI

> Estado: **propuesta**. Tokens y marca en `BRAND_IDENTITY.md`.

## 1. Principios de experiencia

1. **Leer, no navegar.** La portada se lee de un vistazo; cada pieza muestra su tiempo estimado para que el lector decida cómo gastar sus diez minutos.
2. **El tiempo es visible pero calmado.** El temporizador informa, no presiona: sin rojos parpadeantes ni cuentas atrás dramáticas.
3. **Final claro.** La edición termina; el cierre es una recompensa editorial, no un muro.
4. **Accesible por defecto.** WCAG 2.2 AA, teclado completo, lector de pantalla, ajuste de tamaño de letra.

## 2. Mapa de pantallas

```
Público                          Privado (Reader)                         Admin (Editor/Admin)
/                 landing        /hoy              portada de la edición   /admin             resumen
/concepto         los 10 min     /hoy/:slug        artículo                /admin/articulos   cola de revisión
/entrar           login          /cierre           pantalla de cierre      /admin/articulos/:id
/registro         alta           /archivo          ediciones anteriores    /admin/ediciones
/verificar        email          /archivo/:fecha   edición archivada       /admin/fuentes
/recuperar        reset          /archivo/:fecha/:slug  artículo archivado /admin/categorias
/privacidad                      /buscar           búsqueda (?q=&categoria=) /admin/ejecuciones
/terminos                        /biblioteca       historial + guardados   /admin/ia
                                 /perfil           cuenta + preferencias
                                                                           /admin/ajustes
                                                                           /admin/usuarios
                                                                           /admin/auditoria
```

## 3. Flujos principales

**Primer uso:** landing → registro → email de verificación → login → bienvenida breve (3 frases: qué es, los 10 min, cómo se pausa) → portada.

**Lectura diaria:** portada → artículo (se abre sesión de lectura) → el reloj avanza solo mientras lees → fin del artículo: "Para saber más" (fuentes), preguntas opcionales, siguiente pieza → … → al agotar: transición suave a cierre.

**Otra pestaña/dispositivo:** la pestaña inactiva muestra una banda: «Estás leyendo en otro lugar. [Leer aquí]».

**Vuelta tras agotar:** cualquier ruta de la edición redirige a `/cierre` hasta el reinicio; biblioteca, archivo (listados) y perfil siguen accesibles.

## 4. Pantallas clave

### 4.1 Landing
Mancheta grande, eslogan, explicación visual del "sexto de hora" (esfera con sector de 60°), tres bloques: *Una edición al día* · *Diez minutos* · *Fuentes a la vista*. Muestra de 2–3 piezas de ejemplo (marcadas como muestra). Rejilla de las 12 categorías. CTA único: «Empieza a leer». Prerenderizada.

### 4.2 Portada de la edición (`/hoy`)
- Cabecera: mancheta compacta, fecha larga («Martes, 15 de diciembre de 2026»), «Edición nº 128», temporizador.
- Pieza principal (titular display, subtítulo, imagen o portada tipográfica, cintillo de categoría, «4 min»).
- Columna lateral con piezas breves; debajo, el resto en rejilla de 2–3 columnas con filetes.
- Filtro discreto por categoría (chips de texto) que **solo filtra la vista**.
- Indicador de piezas leídas (marca de lectura sutil, no porcentaje).

### 4.3 Artículo
Columna de lectura de 62–70 caracteres, cintillo, titular, subtítulo, firma «Redacción MERIENEL BRIEF · Elaborado con IA a partir de fuentes verificadas» (transparencia), fecha, tiempo estimado, capitular, secciones, cuadros de "Contexto" y "Datos interesantes", bloque **Fuentes** (lista numerada con medio, título, fecha y enlace; las afirmaciones del texto pueden llevar superíndices enlazados a su fuente), preguntas de aprendizaje plegables, relacionados (de la misma edición o archivo). Acciones: guardar, tamaño de letra, tema.

### 4.4 Temporizador
- Escritorio: en la cabecera, esfera mini (sector que se vacía) + «7 min» (Inter tabular). Al pasar el ratón o con foco: «7 min 12 s restantes hoy».
- Móvil: barra fina de 2 px bajo la cabecera + texto en el menú.
- Estados: *Leyendo* (sector avanza), *En pausa* (icono pausa, texto «En pausa»), *En otro lugar*, *Agotado*.
- Accesibilidad: `role="timer"` con `aria-live="off"`; anuncios `polite` solo a los 5 min, 1 min y al agotar.

### 4.5 Pantalla de cierre
Composición de "contraportada": el sector de 60° completado, «Has completado tu edición de hoy», lista de lo leído con su categoría, «Lo que hoy has aprendido» (3–5 datos clave de los artículos leídos), respuestas de preguntas si las hubo (sin puntuación), y «La próxima edición estará disponible a las 00:00 (en 6 h 20 min)». Enlaces secundarios a biblioteca y archivo. Sin "lee más", sin botón de compartir agresivo.

### 4.6 Archivo / Biblioteca / Búsqueda
Lista cronológica de ediciones (fecha + titular principal); dentro, las tarjetas. Biblioteca con pestañas *Historial* y *Guardados*. Búsqueda que muestra titulares y resúmenes; abrir un artículo de archivo sigue la política de archivo.

Implementado en M8:
- **Archivo** (`/archivo`):
  - Ediciones pasadas paginadas («Ediciones anteriores»), con una frase que dice la política vigente.
  - La edición archivada reutiliza la portada (`/archivo/:fecha`), con «← Archivo» y la política en la línea de metadatos.
  - El artículo archivado reutiliza la página de lectura, con la nota «Del archivo…». Solo abre sesión y reloj si la política lo pide (`metered`).
  - «Siguiente» se queda dentro de esa edición.
- **Búsqueda** (`/buscar`):
  - Formulario `role="search"` con caja y sección. La consulta vive en la URL: se comparte y «Atrás» la recupera.
  - Los resultados se anuncian con `aria-live`.
  - Cada resultado enlaza a `/hoy/…` o a su edición del archivo y dice cuál es.
- **Biblioteca:** cada pieza enlaza a su edición (hoy o archivo), o indica que ya no está publicada.
- **Cabecera:** enlaces *Archivo* y *Buscar*. Hasta 64 rem la navegación baja a su propia fila.
- **Cierre:** enlace al archivo.

### 4.7 Perfil y preferencias
Nombre, email, zona horaria (con aviso de que el cambio aplica mañana), categorías favoritas (para filtros), tema (sistema/claro/oscuro), tamaño de letra, movimiento reducido, exportar datos, borrar cuenta.

### 4.8 Administración
Misma identidad pero en modo "mesa de redacción": densidad mayor, tipografía Inter dominante, tablas con filetes. Vista de artículo en revisión a dos columnas: texto ↔ fuentes y afirmaciones con su evidencia y la evaluación (puntuaciones, puertas fallidas, motivos). Acciones con confirmación y nota obligatoria en rechazos.

**Implementado en M7** (`features/admin`, carga diferida, estilos propios bajo `.desk`): Resumen (avisos, edición vigente, reserva, gasto de IA) · Artículos (cola por estado) y revisión a dos columnas con diálogo de confirmación, edición y verificación de afirmaciones · Ediciones y detalle del día (preparar, componer a mano con subir/bajar/quitar/añadir, publicar con confirmación de reducida, motivos de selección) · Ejecuciones · IA · Auditoría · Fuentes (solo lectura) · Ajustes (versión; ante un 409 ofrece «Recargar») · Usuarios (rol, bloqueo con motivo). Enlace «Redacción» en la cabecera para `Editor`/`Admin`. En móvil estrecho la navegación de la cabecera se parte en dos filas.

## 5. Componentes editoriales (`shared/ui`)

`masthead`, `edition-date`, `category-kicker` (cintillo), `headline`, `deck` (subtítulo), `byline`, `reading-time`, `story-card` (variantes lead/side/grid/brief), `rule` (filete), `drop-cap`, `pull-quote`, `context-box`, `facts-box`, `source-list`, `footnote-ref`, `question-card`, `reading-timer`, `closing-dial`, `typographic-cover`, `empty-state`, `button` (primario/texto), `field`, `toggle`, `tabs`, `toast` (discreto), `dialog`.

**Implementados en M2:** `wordmark` (completo/compacto), `monogram`, `sector-dial` (esfera con sector de N minutos; base del temporizador y la pantalla de cierre), `category-kicker` (usa `accentToken`), `story-card` (lead/side/grid, etiqueta opcional «Muestra», fuente enlazada), `theme-toggle` (automático → claro → oscuro), `site-header` (con enlace «Saltar al contenido»), `site-footer` y estilos de prosa compartidos (`shared/ui/prose.css`). El resto llega con las pantallas que los usan.

## 6. Responsive

Puntos de corte: 360 (mínimo), 600, 900, 1200, 1600. Móvil primero; la portada pasa de rejilla asimétrica a una columna con jerarquía mantenida. Objetivos táctiles ≥ 44 px.

Desde M8, `e2e/matrix.spec.ts` comprueba cada pantalla del lector y de la mesa a 360/768/1280/1920 px, en claro y oscuro, sin scroll horizontal y sin violaciones graves de axe. La matriz encontró y corrigió tres fallos:
- La cabecera desbordaba a 768 px.
- La rejilla de la mesa en móvil se ensanchaba con la tabla más ancha; ahora es `minmax(0, 1fr)`.
- Las tablas desplazables no se alcanzaban con el teclado; ahora son regiones con nombre y `tabindex="0"`.

## 7. Rendimiento

Presupuesto inicial: JS inicial ≤ 200 kB gzip en la zona privada, LCP < 2,5 s en 4G, fuentes con `font-display: swap` y preload de la variable principal, imágenes responsive (AVIF/WebP) con dimensiones fijas.

Medido en M8 con `e2e/performance.spec.ts`, en «Slow 4G» con CPU 4×:

| Medida | Resultado | Presupuesto |
|---|---|---|
| LCP de `/` | ~0,9 s | < 2,5 s |
| LCP de `/hoy` | 2,3–2,4 s | < 2,5 s |
| LCP de un artículo | 2,3–2,4 s | < 2,5 s |
| JS que carga `/hoy` | 114 kB gzip | ≤ 200 kB |

Lo que se cambió para cumplirlo:
- **Fuentes:** solo se precarga Newsreader (la principal). Inter competía con el JS inicial.
- **Ruta de lectura:** al entrar, el guard empieza a bajar el código de la ruta mientras se restaura la sesión y, si queda tiempo, pide los datos a la vez que el código.

Siguiente palanca si hiciera falta: subconjuntos de las fuentes. La itálica de Newsreader (147 kB) se descarga en todas las páginas porque la usa el pie.
