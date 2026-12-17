import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../auth/auth.service';
import { ReadingApi } from './reading-api';
import { ReadingTimer } from './reading-timer';

/**
 * Con los diez minutos agotados, la edición del día lleva a la pantalla de cierre hasta el reinicio
 * (docs/UX_UI.md §3). Es solo comodidad: la API ya niega los cuerpos con 403.
 *
 * Los guardas de una ruta se ejecutan a la vez, así que este espera a que la sesión esté restaurada
 * antes de preguntar por el tiempo (sin token, la API respondería 401). Mientras tanto adelanta el
 * código de la ruta y, si queda tiempo, pide ya sus datos: se descargan a la vez que el código, en
 * lugar de esperar a que la página se cree.
 */
export const readingAvailableGuard: CanActivateFn = async (route) => {
  const router = inject(Router);
  const timer = inject(ReadingTimer);
  const api = inject(ReadingApi);
  const auth = inject(AuthService);

  // El router reutiliza la misma importación dinámica: esto solo la empieza antes.
  const code = route.routeConfig?.loadComponent?.();
  if (code instanceof Promise) code.catch(() => undefined);

  if ((await auth.whenReady()) !== 'authenticated') return true;
  try {
    const status = await api.status();
    timer.update(status);
    if (status.state === 'exhausted') return router.createUrlTree(['/cierre']);
  } catch {
    return true;
  }
  api.prefetch(route.paramMap.get('slug'));
  return true;
};
