import { RenderMode, ServerRoute } from '@angular/ssr';

/**
 * Prerender solo de las rutas públicas (ADR-007): indexables y con primer pintado rápido.
 * Todo lo demás se renderiza en el cliente; ningún contenido privado se genera en el build.
 */
export const serverRoutes: ServerRoute[] = [
  { path: '', renderMode: RenderMode.Prerender },
  { path: 'concepto', renderMode: RenderMode.Prerender },
  { path: 'privacidad', renderMode: RenderMode.Prerender },
  { path: 'terminos', renderMode: RenderMode.Prerender },
  { path: '**', renderMode: RenderMode.Client },
];
