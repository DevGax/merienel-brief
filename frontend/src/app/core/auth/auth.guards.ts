import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from './auth.service';

/** Páginas que exigen sesión: sin ella, a /entrar con la ruta de vuelta. */
export const authGuard: CanActivateFn = async (_route, state) => {
  const router = inject(Router);
  const status = await inject(AuthService).whenReady();
  return status === 'authenticated'
    ? true
    : router.createUrlTree(['/entrar'], { queryParams: { volver: state.url } });
};

/** Registro y acceso no tienen sentido con sesión abierta. */
export const guestGuard: CanActivateFn = async () => {
  const router = inject(Router);
  const status = await inject(AuthService).whenReady();
  return status === 'authenticated' ? router.createUrlTree(['/perfil']) : true;
};
