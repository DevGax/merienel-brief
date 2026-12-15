import { HttpErrorResponse } from '@angular/common/http';

/** RFC 9457 tal como lo devuelve la API (docs/API.md, Convenciones). */
export interface Problem {
  type?: string;
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

export function problemOf(error: unknown): Problem | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const body = error.error as unknown;
  if (body && typeof body === 'object') return { status: error.status, ...(body as Problem) };
  return { status: error.status };
}

/** Código estable del problema: último segmento de `type` (p. ej. `email-not-verified`). */
export function problemCode(problem: Problem | null): string | undefined {
  return problem?.type?.split('/').pop();
}

/** Mensaje para el usuario: el detalle del servidor o uno genérico si no hay conexión. */
export function problemMessage(problem: Problem | null, fallback: string): string {
  if (!problem || problem.status === 0)
    return 'No hay conexión con el servidor. Inténtalo de nuevo.';
  if (problem.status === 429) return 'Demasiados intentos. Espera un minuto y vuelve a probar.';
  return problem.detail ?? problem.title ?? fallback;
}
