import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';

import { AuthService } from './auth.service';

/**
 * Endpoints de sesión que no llevan Bearer (se autentican con la cookie o son públicos). Cambiar la contraseña
 * y gestionar la verificación en dos pasos van bajo /auth por la cookie, pero exigen además el Bearer.
 */
function isSessionEndpoint(url: string): boolean {
  return (
    url.startsWith('/api/v1/auth/') &&
    !url.startsWith('/api/v1/auth/change-password') &&
    !url.startsWith('/api/v1/auth/mfa')
  );
}

/**
 * Añade el access token a las llamadas a la API y, ante un 401, renueva la sesión una vez
 * y repite la petición.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/') || isSessionEndpoint(request.url)) return next(request);

  const auth = inject(AuthService);
  const withToken = (r: HttpRequest<unknown>) => {
    const token = auth.accessToken();
    return token ? r.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : r;
  };

  return next(withToken(request)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || !auth.accessToken()) {
        return throwError(() => error);
      }
      return from(auth.refresh()).pipe(
        switchMap((renewed) => (renewed ? next(withToken(request)) : throwError(() => error))),
      );
    }),
  );
};
