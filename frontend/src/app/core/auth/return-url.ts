/**
 * Solo se vuelve a rutas internas: evita redirecciones abiertas (`//evil.example`, `/\evil`, `https:`).
 */
export function safeReturnUrl(value: string | null | undefined, fallback = '/perfil'): string {
  if (!value || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return fallback;
  }
  return value;
}
