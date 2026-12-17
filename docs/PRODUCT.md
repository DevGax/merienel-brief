# MERIENEL BRIEF — Producto

> Estado: **propuesta (fase de análisis)**. Nada de lo descrito aquí está implementado todavía.

## 1. Visión

MERIENEL BRIEF es una publicación digital de microaprendizaje: **diez minutos al día de conocimiento cuidado**. No es un agregador, ni una red social, ni un producto diseñado para el consumo infinito. Es una edición diaria, la misma para todos, con un final explícito.

Eslogan: **"Diez minutos al día. Un mundo más por descubrir."**

## 2. Principios de producto

| Principio | Consecuencia de diseño |
|---|---|
| El tiempo del lector es finito y valioso | Límite diario de 600 s, aplicado en servidor. Sin scroll infinito, sin autoplay, sin notificaciones de reenganche. |
| Una edición, no un feed | Selección editorial diaria idéntica para todos. Las preferencias filtran la navegación, nunca cambian la edición. |
| Rigor antes que volumen | Ningún artículo se publica sin fuentes trazables y sin superar los controles de calidad. Mejor una edición reducida que una edición mala. |
| La IA es herramienta, no fuente | Claude redacta y evalúa; los hechos provienen de fuentes identificables y registradas. |
| Cierre digno | Al agotarse el tiempo, pantalla de cierre editorial: resumen, lo aprendido, hora de la próxima edición. Sin presión para volver. |

## 3. Público

Público general adulto hispanohablante. Lenguaje claro, sin tecnicismos innecesarios, sin perder precisión. Idioma inicial: **español** (la arquitectura deja preparado i18n, pero no se traduce en el MVP).

## 4. Modelo de negocio inicial

Gratuito, sin publicidad, sin suscripciones, sin funcionalidades premium. La arquitectura no lo impide en el futuro (p. ej. el modelo de usuario admite "planes" como concepto futuro), pero **no se implementa nada de facturación**.

## 5. Reglas de dominio

### 5.1 Límite diario (resumen; detalle técnico en `ARCHITECTURE.md` §6)

- 600 s/día por usuario de **tiempo de lectura activo**, acumulables, multi-dispositivo.
- El servidor es la autoridad: el cliente solo emite "latidos" de actividad; el servidor calcula el crédito con su propio reloj.
- Pestaña oculta, ventana sin foco o inactividad > 60 s ⇒ no se consume tiempo.
- Varias pestañas/dispositivos no suman tiempo: se contabiliza una única línea temporal por usuario.
- Reinicio diario a medianoche de la zona horaria del usuario (por defecto la de la aplicación, `Europe/Madrid`, configurable).

### 5.2 Agotamiento

Al llegar a 600 s: bloqueo de lectura de la edición, pantalla de cierre con artículos consultados, "lo que hoy has aprendido" (datos clave ya presentes en los artículos leídos, no generados en el momento), y hora de la siguiente edición local del usuario.

### 5.3 Archivo e historial

Siempre consultables: historial de lectura, guardados, listados de ediciones anteriores, titulares y resúmenes.

**Política aceptada (ADR-005):** la lectura completa de artículos de ediciones anteriores **consume del mismo presupuesto diario de 600 s**. Motivo: la promesa de producto es "diez minutos al día"; un archivo con lectura ilimitada convertiría el producto en un consumo infinito por la puerta de atrás. La edición del día nunca aparece en el archivo hasta que deja de ser la vigente, de modo que el archivo no puede usarse para leer la edición de hoy sin límite. La política se implementa como configuración (`ArchiveReadingPolicy = SharedDailyBudget | Unlimited`) para poder cambiarla sin tocar el dominio. Desde M8 la cambia un Admin en *Ajustes* (versionada y auditada; por defecto `Archive:ReadingPolicy`). Con `Unlimited`, el archivo se lee sin reloj y su cuestionario se puede contestar (ADR-030).

### 5.4 Selección compartida

Una `DailyEdition` publicada por fecha editorial; todos los usuarios ven la misma. Sin personalización algorítmica.

## 6. Categorías iniciales (gestionadas en BD)

1. Actualidad y noticias internacionales
2. Política y economía
3. Historia y civilizaciones
4. Tecnología e inteligencia artificial
5. Ciencia y descubrimientos
6. Psicología y comportamiento humano
7. Geografía y culturas
8. Filosofía y pensamiento crítico
9. Naturaleza y animales
10. Salud y bienestar
11. Arte, literatura y cultura
12. Curiosidades y conocimientos generales

## 6 bis. Línea editorial (ADR-013)

Decisión del propietario (2026-12-15): la edición se centra en **piezas de interés con selección variada**, no en actualidad inmediata. Ejemplos: un invento de hace 20 años, algo interesante que ocurrió en un país hace un año, efemérides, descubrimientos, curiosidades. El detalle (reglas de variedad, papel de la categoría "Actualidad", composición) se discutirá antes del hito M5; la composición de §7 queda pendiente de esa revisión.

Decisión del propietario (2026-12-16): la fuente de verdad de una pieza **no tiene que ser una novedad**; vale un hecho del pasado si enriquece al lector. Por eso las efemérides de Wikidata (hechos y nacimientos de cada día, CC0) son fuente de nivel A desde M5 (ADR-027). Propuesta de mezcla diaria para cerrar en M6: 1–2 piezas de actualidad, 1 efeméride y 1–2 de fondo atemporal sacadas de `topic_backlog`.

## 7. Composición de una edición (propuesta, a revisar antes de M5)

- 6–8 piezas, ~10–12 min de lectura total estimada (para que el usuario elija, no para que lo lea todo).
- 2–3 piezas de actualidad (tipo `News`), 3–4 educativas (`Explainer`), 1 "dato del día" (`Brief`, < 1 min).
- Máx. 2 piezas por categoría. Configurable en administración.

## 8. Funcionalidades MVP

**Pública:** landing, concepto, explicación de los diez minutos, categorías, ejemplos (artículos de muestra marcados como tales), registro, login, recuperación de contraseña, verificación de email, privacidad, términos.

**Usuario:** portada de la edición, detalle de artículo, temporizador, categorías y filtros sobre la edición y el archivo, búsqueda (en contenido disponible), historial, guardados, perfil, preferencias (categorías favoritas, zona horaria, tema), modo oscuro, archivo, pantalla de cierre, preguntas de aprendizaje (sin puntuación competitiva).

**Administración:** usuarios, categorías, fuentes, artículos, revisiones, ediciones, ejecuciones del pipeline, errores, configuración editorial, umbrales de calidad, estado/coste del proveedor de IA, auditoría.

## 9. Fuera del MVP (explícito)

Publicidad, suscripciones, pagos/Stripe, red social, comentarios, rankings, insignias, rachas, gamificación, recomendaciones individuales, apps nativas, personalización editorial por usuario, notificaciones push.

## 10. Métricas de salud del producto (no de engagement)

- % de ediciones publicadas a tiempo y con mínimos de calidad.
- % de artículos con todas las afirmaciones clave enlazadas a fuente.
- Tasa de artículos enviados a revisión / rechazados.
- Coste de IA por edición.
- Usuarios que completan su lectura (llegan a cierre) — como indicador de valor, **no** como objetivo a maximizar.
