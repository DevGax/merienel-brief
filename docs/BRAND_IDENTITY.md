# Identidad de marca — MERIENEL BRIEF

> Estado: **propuesta para aprobación**. Contrastes calculados con la fórmula WCAG 2.x (2026-12-15).

## 1. Concepto

**"El sexto de hora."** Diez minutos son la sexta parte de una hora: un sector de 60° en la esfera de un reloj. Toda la identidad gira en torno a esa idea —un tiempo acotado, generoso y suficiente— expresada con la sobriedad de un periódico clásico y la calidez de una revista cultural.

Atributos: cultura · rigor · elegancia · curiosidad · confianza · calma.
Lo que **no** es: dashboard, SaaS, app de productividad, red social, gamificación.

## 2. Logotipo tipográfico

```
 ─────────────────────────────────────────
   M E R I E N E L          ← Newsreader Display, versalitas, tracking +8 %
 ───────────── B R I E F ─────────────     ← Inter 600, 0.32 em de tracking, entre filetes finos
```

- Cabecera tipo "mancheta" de periódico: nombre en serif con versalitas, `BRIEF` en sans espaciada sobre un filete fino de 1 px, con la fecha de edición y "Edición nº" en la línea inferior (como un periódico).
- Versión compacta horizontal para navegación: `MERIENEL` serif + `BRIEF` sans pequeño.
- Dibujado como SVG con el texto convertido a trazos (no depende de la fuente cargada): `frontend/public/brand/wordmark.svg` y `wordmark-compact.svg`, generados por `tools/brand/build_brand.py` a partir de Newsreader (wght 560, opsz 72) e Inter (wght 600). En la interfaz se pintan con máscara CSS y `currentColor`, así sirven para ambos temas.

## 3. Símbolo / monograma

Una **"M" serif** dentro de un círculo fino, con un **sector de 60°** (las 12 → las 2 en la esfera) relleno en el color de acento. Lecturas: reloj, porción, página que se abre.

- Usos: favicon, icono de app (PWA futura), pantalla de cierre (el sector se "completa"), marca de agua discreta en compartidos.
- Favicon: SVG + PNG 32/180/192/512; a 16 px se simplifica a círculo + sector (sin "M").
- **Archivos (M2):** `brand/monogram.svg` (completo, acento por `--c-accent`), `brand/monogram-mark.svg` (sin sector, para máscara), `favicon.svg` (con `prefers-color-scheme`), `favicon.ico` (16/32/48), `apple-touch-icon.png` (180), `icon-192.png`, `icon-512.png` y `manifest.webmanifest`. Se regeneran con `tools/brand/build_brand.py` (ver su cabecera).

## 4. Paleta

### Tema claro ("Papel")

| Token | Hex | Uso | Contraste sobre `paper` |
|---|---|---|---|
| `--c-paper` | `#F6F1E7` | Fondo principal (marfil) | — |
| `--c-paper-raised` | `#FBF8F2` | Tarjetas, superficies | — |
| `--c-ink` | `#1C1B19` | Texto principal, titulares (carbón) | 15.3:1 |
| `--c-ink-2` | `#4A4740` | Texto secundario | 8.2:1 |
| `--c-ink-3` | `#6B675E` | Metadatos, pies | 5.0:1 |
| `--c-rule` | `#D9D2C3` | Filetes y divisores | decorativo |
| `--c-accent` | `#A8341C` | Bermellón: acento de marca, sector del reloj, enlaces activos | 5.9:1 |
| `--c-ink-blue` | `#1F3A5F` | Azul tinta: enlaces, foco | 10.2:1 |
| `--c-moss` | `#4F6B4A` | Estados positivos discretos | 5.3:1 |
| `--c-ochre` | `#7A5C17` | Avisos, "dato del día" | 5.5:1 |

### Tema oscuro ("Noche de imprenta")

| Token | Hex | Contraste sobre `#14130F` |
|---|---|---|
| `--c-paper` | `#14130F` | — |
| `--c-paper-raised` | `#1E1C18` | — |
| `--c-ink` | `#ECE6D8` | 14.9:1 |
| `--c-ink-2` | `#B8B1A2` | 8.7:1 |
| `--c-ink-3` | `#9A9384` | 6.1:1 |
| `--c-rule` | `#34312A` | decorativo |
| `--c-accent` | `#E2735A` | 6.1:1 |
| `--c-ink-blue` | `#8FB0D6` | 8.3:1 |
| `--c-moss` | `#9DB894` | 8.6:1 |
| `--c-ochre` | `#D4B062` | 9.0:1 |

El oscuro no es negro puro ni invertido: tinta cálida sobre papel nocturno, con menor peso de acento.

### Categorías

Cada categoría tiene un color de acento **muy desaturado** usado solo en el "cintillo" de categoría (etiqueta + filete), nunca en grandes superficies. Se definen 12 tokens `--cat-*` (uno por slug de categoría; la API los expone como `accentToken`) en ambos temas, en `frontend/src/styles/tokens.css`. `npm run check:contrast` (`frontend/scripts/check-contrast.mjs`, también en CI) verifica que los 12 acentos y los 7 colores de texto cumplen ≥ 4.5:1 sobre `--c-paper` y `--c-paper-raised` en los dos temas (76 combinaciones) y que los dos bloques del tema oscuro son idénticos.

## 5. Tipografía

Todas con **SIL Open Font License 1.1** (uso comercial permitido, autoalojables y embebibles). Se autoalojan en `/assets/fonts` (WOFF2, subconjunto latín + latín extendido), sin Google Fonts CDN (privacidad).

| Rol | Familia | Por qué |
|---|---|---|
| Titulares y cuerpo de lectura | **Newsreader** (Production Type, variable, ejes `opsz` 6–72 y `wght`) | Diseñada para lectura de noticias en pantalla; los tamaños ópticos permiten titulares con contraste alto y cuerpo robusto con la misma familia |
| Navegación, UI, metadatos, cifras | **Inter** (variable, `tnum` para el temporizador) | Neutral, excelente en tamaños pequeños, cifras tabulares |
| (Opcional) Datos/código | **IBM Plex Mono** | Solo si aparecen tablas de datos; no en MVP |

Se verificará el archivo de licencia OFL de cada familia al incorporarlas (hito M2) y se incluirá en `frontend/src/assets/fonts/LICENSES/`.

### Escala (ratio 1.25, base 18 px en lectura)

| Token | Tamaño | Uso |
|---|---|---|
| `--fs-display` | clamp(2.75rem, 5vw, 4.5rem) | Titular principal de portada |
| `--fs-h1` | clamp(2.1rem, 3.6vw, 3rem) | Titular de artículo |
| `--fs-h2` | 1.75rem | Secciones |
| `--fs-h3` | 1.375rem | Subsecciones, titulares de tarjeta |
| `--fs-body` | 1.125rem (18 px), `line-height: 1.6`, medida 62–70 ch | Lectura |
| `--fs-ui` | 0.9375rem | Navegación |
| `--fs-meta` | 0.8125rem, versalitas Inter tracking +4 % | Cintillos, fechas |

Detalles editoriales: capitular (drop cap) en la primera letra del artículo, comillas españolas « », guion largo para incisos, `hyphens: auto` con `lang="es"`, `font-variant-numeric: oldstyle-nums` en el cuerpo y `tabular-nums` en el temporizador.

## 6. Espaciado y retícula

- Unidad base 4 px; escala `--sp-1…--sp-12` = 4, 8, 12, 16, 24, 32, 48, 64, 96, 128 px.
- Retícula de 12 columnas en escritorio (≥1200 px), 8 en tableta, 4 en móvil; márgenes generosos (≥ 24 px móvil, ≥ 64 px escritorio).
- Composición de portada asimétrica: pieza principal en 7–8 columnas + columna lateral de 4 con piezas breves, separadas por filetes verticales finos (como un periódico).

## 7. Iconografía

- Conjunto mínimo propio en SVG de **trazo 1.5 px, terminaciones redondeadas, cuadrícula 24 px**, coherente con el filete tipográfico. ~20 iconos (guardar, historial, archivo, búsqueda, ajustes, tema, reloj, cerrar, flechas, fuente externa, pregunta).
- Alternativa si se prefiere no dibujarlos: **Lucide** (licencia ISC) importando solo los SVG necesarios, sin dependencia de componentes. Decisión en hito M2.

## 8. Imágenes

- Fotografía editorial con licencia registrada; tratamiento consistente: ligera desaturación y grano sutil vía CSS (`filter`) para unificar procedencias diversas.
- Sin imagen válida: **"portada tipográfica"** generada en CSS/SVG — titular corto en Newsreader grande sobre el color de la categoría con el sector de 60° como motivo. Nunca imágenes aleatorias ni de stock genérico.
- Pies de foto con crédito y licencia siempre visibles.

## 9. Movimiento

Mínimo y con propósito: transición de 200–300 ms en cambios de vista, el sector del reloj que avanza suavemente, aparición de la pantalla de cierre. Todo desactivado con `prefers-reduced-motion`.

## 10. Tono de voz

Cercano, culto, sereno. Tuteo. Sin exclamaciones de marketing ni urgencias.
- Bienvenida: «Buenos días. Esta es la edición de hoy.»
- Tiempo: «Te quedan 7 minutos de lectura hoy.»
- Cierre: «Has completado tu edición. Mañana, a las 00:00, habrá más mundo por descubrir.»
- Error: «No hemos podido cargar este artículo. Inténtalo de nuevo en un momento.»

## 11. Originalidad

La identidad no reproduce la mancheta, tipografía de marca ni paleta de ninguna publicación existente; usa familias tipográficas libres de uso general y un símbolo propio (M + sector de 60°).
