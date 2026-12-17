import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../../core/auth/auth.service';

/**
 * Exige uno de los roles (la sesión ya la ha exigido authGuard) y una sesión con verificación en dos pasos,
 * que la mesa requiere (ADR-035): sin ella, lleva al perfil para configurarla o para volver a entrar con código.
 * Vive en el chunk perezoso de la mesa para no engordar la carga inicial de los lectores. La autorización
 * real la aplica la API.
 */
export function roleGuard(...roles: string[]): CanActivateFn {
  return async () => {
    const router = inject(Router);
    const auth = inject(AuthService);
    await auth.whenReady();
    const userRoles = auth.user()?.roles ?? [];
    if (!roles.some((r) => userRoles.includes(r))) return router.createUrlTree(['/hoy']);
    return auth.mfaVerified()
      ? true
      : router.createUrlTree(['/perfil'], {
          queryParams: { verificacion: 'requerida' },
          fragment: 'verificacion',
        });
  };
}
